using System;
using System.Globalization;
using Y4NGZCore.Modules.ShipSystems;
static class Program
{
    static void Equal(string expected, string actual)
    { if (expected != actual) throw new Exception($"Expected '{expected}', got '{actual}'"); }
    static void Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        Equal("17.125", FuelPresentation.Amount(17.125f));
        Equal("0.001", FuelPresentation.Amount(.001f));
        Equal("0", FuelPresentation.Amount(-1));
        Equal("--", FuelPresentation.Amount(float.NaN));
        Equal("--", FuelPresentation.Amount(float.PositiveInfinity));
        Equal("75 / 250", FuelPresentation.Tank(75,250));
        Equal("[|||.......]", FuelPresentation.Gauge(75,250));
        Equal("[||||||||||]", FuelPresentation.Gauge(300,250));
        Equal("[..........]", FuelPresentation.Gauge(-1,250));
        Equal("[..........]", FuelPresentation.Gauge(20,0));
        Equal("[..........]", FuelPresentation.Gauge(float.NaN,100));
        Console.WriteLine("PASS: fuel precision, culture, capacity, gauge bounds and invalid values");
    }
}
