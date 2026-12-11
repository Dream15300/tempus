using Microsoft.VisualStudio.TestTools.UnitTesting;
using Tempus.Core;

namespace Fachtests;

[TestClass]
public class Produktregeln
{
    [TestMethod]
    [DataRow(480, 750, 30, 240)]
    [DataRow(480, 765, 30, 255)]
    [DataRow(480, 481, 0, 1)]
    [DataRow(1439, 1440, 0, 1)]
    public void F02_NettozeitInMinuten(int beginn, int ende, int pause, int erwartet)
    {
        Assert.AreEqual(erwartet, Arbeitszeit.Netto(beginn, ende, pause));
    }

    [TestMethod]
    [DataRow(480, 480, 0)]
    [DataRow(480, 479, 0)]
    [DataRow(480, 510, -1)]
    [DataRow(480, 510, 30)]
    [DataRow(480, 510, 31)]
    public void F02_UngueltigeBuchung(int beginn, int ende, int pause)
    {
        Assert.ThrowsExactly<Fachfehler>(() => Arbeitszeit.Netto(beginn, ende, pause));
    }

    [TestMethod]
    public void F02_MitternachtAlsTagesende()
    {
        Assert.AreEqual(1440, Arbeitszeit.Minute("24:00", tagesende: true));
        Assert.ThrowsExactly<Fachfehler>(() => Arbeitszeit.Minute("24:00"));
    }

    [TestMethod]
    [DataRow("1999-12-31")]
    [DataRow("2100-01-01")]
    [DataRow("2026-02-29")]
    public void F02_UngueltigesDatum(string eingabe)
    {
        Assert.ThrowsExactly<Fachfehler>(() => Arbeitszeit.Datum(eingabe));
    }

    [TestMethod]
    [DataRow(288, 255, null, 288, 0, -33)]
    [DataRow(288, 0, null, 288, 0, -288)]
    [DataRow(288, 0, "Ferien", 288, 288, 0)]
    [DataRow(480, 0, "Krankheit", 480, 480, 0)]
    [DataRow(480, 0, "Unbezahlter Urlaub", 0, 0, 0)]
    [DataRow(480, 0, "Sabbatical", 0, 0, 0)]
    [DataRow(480, 0, "Gleitzeitabbau", 480, 0, -480)]
    [DataRow(0, 60, null, 0, 0, 60)]
    public void F08_F11_Tagesbilanz(int plan, int arbeit, string? absenz, int soll, int gutschrift, int differenz)
    {
        var tag = Arbeitszeit.Berechne(plan, arbeit, absenz);
        Assert.AreEqual(soll, tag.Soll);
        Assert.AreEqual(gutschrift, tag.Gutschrift);
        Assert.AreEqual(differenz, tag.Differenz);
    }

    [TestMethod]
    public void F19_F20_LohnbeispielAusPflichtenheft()
    {
        var eingabe = new LohnEingabe("Testbetrieb", "Stundenlohn", 30m, 0m, 20m, 35m, 0m, 0m, 0m, 0m, "", false);
        var lohn = Lohn.Berechne(eingabe, 450 + 30);
        Assert.AreEqual(240m, lohn.Basis);
        Assert.AreEqual(260m, lohn.Brutto);
        Assert.AreEqual(225m, lohn.Netto);
    }
}
