using Microsoft.VisualStudio.TestTools.UnitTesting;
using Tempus.Core;

namespace Fachtests;

[TestClass]
public class LohnBetragTests
{
    [TestMethod]
    public void StundenlohnMitBewilligtenFerien()
    {
        var eingabe = new LohnEingabe(
            "Testbetrieb", "Stundenlohn", 30m, 0m, 20m, 35m, 0m, 0m, 0m, 0m, "", false);

        // 255 Arbeitsminuten und 288 Minuten Feriengutschrift entsprechen 9:03 h.
        var lohn = Lohn.Berechne(eingabe, 255 + 288);

        Assert.AreEqual(new LohnBetrag(543, 271.50m, 291.50m, 35m, 256.50m), lohn);
    }

    [TestMethod]
    public void StundenlohnRundetHalbenRappenAuf()
    {
        var eingabe = new LohnEingabe(
            "Testbetrieb", "Stundenlohn", 30.30m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, "", false);

        // CHF 30.30 pro Stunde entsprechen bei einer Minute CHF 0.505 vor Rundung.
        var lohn = Lohn.Berechne(eingabe, 1);

        Assert.AreEqual(new LohnBetrag(1, 0.51m, 0.51m, 0m, 0.51m), lohn);
    }

    [TestMethod]
    public void MonatslohnMitKorrekturZulageUndAbzuegen()
    {
        var eingabe = new LohnEingabe(
            "Testbetrieb", "Monatslohn", 4200m, -120m, 50m, 180m, 90m, 30m, 0m, 10m, "", false);

        var lohn = Lohn.Berechne(eingabe, 120);

        Assert.AreEqual(new LohnBetrag(120, 4200m, 4130m, 310m, 3820m), lohn);
    }
}

