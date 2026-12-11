using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Tempus.Core;
using Tempus.Web;

[assembly: DoNotParallelize]

namespace Fachtests;

[TestClass]
public class Journalablauf
{
    private const string Monat = "2026-10";
    private SqliteConnection db = null!;
    private Person person = null!;
    private Journal mitarbeit = null!;
    private Journal hr = null!;
    private Journal admin = null!;
    private int projekt;

    [TestInitialize]
    public void Ausgangsstand()
    {
        var datei = Path.Combine(AppContext.BaseDirectory, "Demodaten", "tempus.sqlite3");
        using var quelle = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = datei, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        quelle.Open();
        db = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        db.Open();
        quelle.BackupDatabase(db);
        Person Konto(string login) => db.QuerySingle<Person>("select id,name,login,role,start,opening from people where login=@login", new { login });
        admin = new Journal(db, Konto("admin"));
        admin.CreatePerson(new Konto("M306 Testperson", "test306", Guid.NewGuid().ToString(), "Mitarbeit",
            "2026-10-29", 0, [288, 288, 288, 288, 288, 0, 0]));
        person = Konto("test306");
        mitarbeit = new Journal(db, person);
        hr = new Journal(db, Konto("hr"));
        projekt = db.QuerySingle<int>("select id from projects where name='Kundenportal'");
    }

    [TestCleanup]
    public void Aufräumen() => db.Dispose();

    private JsonElement Stand() => JsonSerializer.SerializeToElement(mitarbeit.State(person.Id, Monat));
    private int Saldo() => Stand().GetProperty("summary").GetProperty("Balance").GetInt32();
    private Buchung Buchung(string ende) => new("2026-10-29", "08:00", ende, 30, projekt, "RB-1");
    private int Eintrag() => Stand().GetProperty("entries")[0].GetProperty("Id").GetInt32();
    private int Projektminuten()
    {
        var leitung = db.QuerySingle<Person>("select id,name,login,role from people where login='samira'");
        var bericht = JsonSerializer.SerializeToElement(new Journal(db, leitung).Projektbericht(Monat));
        return bericht.GetProperty("projekte").EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == projekt)
            .GetProperty("minuten").GetInt32();
    }

    [TestMethod]
    public void RB1_KorrekturErhöhtMonatsUndProjektsumme()
    {
        int zuvor = Projektminuten();
        mitarbeit.Save(0, Buchung("12:30"));
        Assert.AreEqual(240, Stand().GetProperty("summary").GetProperty("Actual").GetInt32());
        Assert.AreEqual(zuvor + 240, Projektminuten());
        mitarbeit.Save(Eintrag(), Buchung("12:45"));
        Assert.AreEqual(255, Stand().GetProperty("summary").GetProperty("Actual").GetInt32());
        Assert.AreEqual(zuvor + 255, Projektminuten());
        Assert.AreEqual(1, Stand().GetProperty("entries").GetArrayLength());
    }

    [TestMethod]
    public void RB2_RB3_TeilzeitVorUndNachBewilligtenFerien()
    {
        mitarbeit.Save(0, Buchung("12:45"));
        Assert.AreEqual(576, Stand().GetProperty("summary").GetProperty("Target").GetInt32());
        Assert.AreEqual(-321, Saldo());
        mitarbeit.Request(new Antrag("2026-10-30", "2026-10-30", "Ferien", "RB-3"));
        Assert.AreEqual(-321, Saldo());
        int antrag = Stand().GetProperty("absences")[0].GetProperty("Id").GetInt32();
        hr.Decide(antrag, "Bewilligt");
        Assert.AreEqual(288, Stand().GetProperty("summary").GetProperty("Credit").GetInt32());
        Assert.AreEqual(-33, Saldo());
    }

    [TestMethod]
    public void FE1_ÜberschneidungMeldetUrsacheUndErhältBuchung()
    {
        mitarbeit.Save(0, Buchung("12:45"));
        var zuvor = Stand().GetProperty("entries").GetRawText();
        var summe = Projektminuten();
        var fehler = Assert.ThrowsExactly<Fachfehler>(() =>
            mitarbeit.Save(0, new Buchung("2026-10-29", "12:00", "13:00", 0, projekt, "FE-1")));
        StringAssert.Contains(fehler.Message.ToLowerInvariant(), "überschneid");
        Assert.AreEqual(zuvor, Stand().GetProperty("entries").GetRawText());
        Assert.AreEqual(summe, Projektminuten());
    }

    [TestMethod]
    public void F03_DirektAnschliessendeIntervalleSindZulässig()
    {
        mitarbeit.Save(0, Buchung("12:45"));
        mitarbeit.Save(0, new Buchung("2026-10-29", "12:45", "13:00", 0, projekt, "Anschluss"));
        Assert.AreEqual(270, Stand().GetProperty("summary").GetProperty("Actual").GetInt32());
    }

    [TestMethod]
    public void F13_F14_F21_LohnblattUndMonatsabschlussInRichtigerReihenfolgeÖffnen()
    {
        mitarbeit.Save(0, Buchung("12:45"));
        var eingabe = new LohnEingabe("Testbetrieb", "Stundenlohn", 30m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, "", true);
        Assert.ThrowsExactly<Fachfehler>(() => hr.SaveSlip(person.Id, Monat, eingabe));
        hr.Close(person.Id, new Abschluss(Monat, true));
        hr.SaveSlip(person.Id, Monat, eingabe);
        Assert.AreEqual(127.50m, hr.ReadSlip(person.Id, Monat)!.Betrag.Netto);
        Assert.ThrowsExactly<Fachfehler>(() => hr.Close(person.Id, new Abschluss(Monat, false)));
        Assert.ThrowsExactly<Fachfehler>(() => mitarbeit.Save(Eintrag(), Buchung("12:46")));
        hr.ReopenSlip(person.Id, Monat);
        hr.Close(person.Id, new Abschluss(Monat, false));
        mitarbeit.Save(Eintrag(), Buchung("12:46"));
        Assert.AreEqual(256, Stand().GetProperty("summary").GetProperty("Actual").GetInt32());
    }

    [TestMethod]
    public void F04_StartNurEinmalUndVerwerfenOhneBuchung()
    {
        var start = new UhrStart(projekt, "Stempeluhrtest");
        mitarbeit.Start(start);
        Assert.ThrowsExactly<Fachfehler>(() => mitarbeit.Start(start));
        mitarbeit.CancelTimer();
        var heute = JsonSerializer.SerializeToElement(mitarbeit.State(person.Id, Journal.Today.ToString("yyyy-MM")));
        Assert.AreEqual(JsonValueKind.Null, heute.GetProperty("timer").ValueKind);
        Assert.AreEqual(0, heute.GetProperty("entries").GetArrayLength());
    }

    [TestMethod]
    public void F07_PlanwechselGiltAbStichtag()
    {
        admin.Schedule(person.Id, new Pensum("2026-10-30", [480, 480, 480, 480, 480, 0, 0]));
        Assert.AreEqual(768, Stand().GetProperty("summary").GetProperty("Target").GetInt32());
        Assert.ThrowsExactly<Fachfehler>(() => admin.Schedule(person.Id,
            new Pensum("2026-10-30", [481, 480, 480, 480, 480, 0, 0])));
        Assert.AreEqual(768, Stand().GetProperty("summary").GetProperty("Target").GetInt32());
    }

    [TestMethod]
    public void F09_F13_OffenerAntragSperrtAbschlussBisZumRückzug()
    {
        var antrag = new Antrag("2026-10-30", "2026-10-30", "Ferien", "Abschluss");
        mitarbeit.Request(antrag);
        Assert.ThrowsExactly<Fachfehler>(() => mitarbeit.Request(antrag));
        Assert.ThrowsExactly<Fachfehler>(() => hr.Close(person.Id, new Abschluss(Monat, true)));
        var id = Stand().GetProperty("absences")[0].GetProperty("Id").GetInt32();
        mitarbeit.Decide(id, "Zurückgezogen");
        hr.Close(person.Id, new Abschluss(Monat, true));
        Assert.IsTrue(Stand().GetProperty("closed").GetBoolean());
    }

    [TestMethod]
    public void F10_F11_WiderrufHebtNurDieGutschriftAuf()
    {
        mitarbeit.Request(new Antrag("2026-10-30", "2026-10-30", "Ferien", "Widerruf"));
        var id = Stand().GetProperty("absences")[0].GetProperty("Id").GetInt32();
        hr.Decide(id, "Bewilligt");
        Assert.AreEqual(-288, Saldo());
        hr.Decide(id, "Widerrufen");
        Assert.AreEqual(-576, Saldo());
        Assert.AreEqual("Widerrufen", Stand().GetProperty("absences")[0].GetProperty("Status").GetString());
    }

    [TestMethod]
    [DataRow("nora")]
    [DataRow("samira")]
    [DataRow("jonas")]
    public void Rollen_FremdesJournalUndLohnblattGesperrt(string login)
    {
        var konto = db.QuerySingle<Person>("select id,name,role from people where login=@login", new { login });
        var journal = new Journal(db, konto);
        Assert.ThrowsExactly<Zugriff>(() => journal.State(person.Id, Monat));
        Assert.ThrowsExactly<Zugriff>(() => journal.ReadSlip(person.Id, Monat));
        mitarbeit.Save(0, Buchung("12:45"));
        // Fremde Buchungen sind für die bearbeitende Person nicht auffindbar.
        Assert.ThrowsExactly<Fachfehler>(() => journal.Save(Eintrag(), Buchung("13:00")));
        Assert.AreEqual(255, Stand().GetProperty("summary").GetProperty("Actual").GetInt32());
    }

    [TestMethod]
    public void F18_UnbezahlteAbsenzInHRStundenliste()
    {
        mitarbeit.Request(new Antrag("2026-10-30", "2026-10-30", "Unbezahlter Urlaub", "HR-Liste"));
        hr.Decide(Stand().GetProperty("absences")[0].GetProperty("Id").GetInt32(), "Bewilligt");
        var liste = JsonSerializer.SerializeToElement(hr.Stundenbericht(Monat));
        var zeile = liste.EnumerateArray().Single(p => p.GetProperty("Id").GetInt32() == person.Id);
        Assert.AreEqual(288, zeile.GetProperty("unpaid").GetInt32());
        Assert.AreEqual(288, zeile.GetProperty("sum").GetProperty("Target").GetInt32());
        Assert.AreEqual(0, zeile.GetProperty("sum").GetProperty("Credit").GetInt32());
    }
}
