using System;
using UnityEngine;
using Y4NGZCompany.Contracts._Shared;
using Y4NGZCompany.Escalations.Congregation;
using static Checks;

internal static class Program
{
    static void ListMatch(string list, string name, bool expected, string message) =>
        Require(WeatherNameMatch.ListMatches(list, name) == expected, message);

    static void CheckNormaliser()
    {
        ListMatch("Flooded", "Flooded", true, "Exact weather name did not match");
        ListMatch("Flooded", "flooded", true, "Weather name match is case sensitive (actual lower case)");
        ListMatch("flooded", "Flooded", true, "Weather name match is case sensitive (configured lower case)");
        ListMatch("Meteor Shower", "MeteorShower", true, "Spaces in the configured name block the spaceless actual name");
        ListMatch("Meteor Shower", "meteor_shower", true, "Underscores in the actual name block the spaced configured name");
        ListMatch("Meteor-Shower", "Meteor Shower", true, "Hyphens in the configured name block the spaced actual name");
        ListMatch("Flooded, Meteor Shower", "Meteor Shower", true, "Second comma-separated entry did not match");
        ListMatch("Flooded;Eclipsed", "Eclipsed", true, "Semicolon-separated entry did not match");
        ListMatch("Flooded", "Rainy", false, "A different weather matched the ban list");
        ListMatch("Flooded", "None", false, "Clear weather matched the ban list");
        ListMatch("", "Flooded", false, "An empty ban list matched a weather");
        ListMatch(null, "Flooded", false, "A null ban list matched a weather");
        ListMatch("Flooded", null, false, "A null weather name matched the ban list");
        Require(WeatherNameMatch.Matches("Eclipsed", "Eclipse"), "Hazard-pay eclipse/eclipsed rule was lost in the shared matcher");
    }

    static void CheckBan()
    {
        Require(CongregationWeatherBan.IsBanned("Flooded", "None", "Flooded"), "A weather changed in only the time-of-day source did not ban the Congregation");
        Require(CongregationWeatherBan.IsBanned("Flooded", "Flooded", "None"), "A weather changed in only the level source did not ban the Congregation");
        Require(!CongregationWeatherBan.IsBanned("Flooded", "Rainy", "Rainy"), "An unlisted weather banned the Congregation");
    }

    static void CheckWeight()
    {
        Require(CongregationWeatherBan.EffectiveWeight(0.15f, "Flooded", "Flooded", "Flooded") == 0f, "A banned weather kept a non-zero weight");
        Require(CongregationWeatherBan.EffectiveWeight(0.15f, "Flooded", "Rainy", "Rainy") == 0.15f, "An unbanned weather changed the configured weight");
        Require(CongregationWeatherBan.EffectiveWeight(0.15f, "", "Flooded", "Flooded") == 0.15f, "An empty ban list still banned a weather");
        Require(CongregationWeatherBan.EffectiveWeight(0.15f, CongregationWeatherBan.DefaultBannedWeathers, "Flooded", "Flooded") == 0f, "The default ban list does not ban Flooded");
        Require(CongregationWeatherBan.EffectiveWeight(1.5f, "", "Rainy", "Rainy") == 1f, "A weight above 1 was not clamped");
        Require(CongregationWeatherBan.EffectiveWeight(-0.5f, "", "Rainy", "Rainy") == 0f, "A negative weight was not clamped to 0");
    }

    static void Spot(Vector3 snapped, RitualSpotVerdict expected, string message)
    {
        Vector3 ideal = new Vector3(0f, 10f, 0f);
        Require(CongregationPlacementRules.EvaluateSpot(ideal, snapped, 10f) == expected, message);
    }

    static void CheckSpots()
    {
        Spot(new Vector3(0f, 10f, 0f), RitualSpotVerdict.Accepted, "A spot snapped onto the ideal point was rejected");
        Spot(new Vector3(1.5f, 10f, 0f), RitualSpotVerdict.Accepted, "A spot exactly 1.5 m from the ideal point was rejected");
        Spot(new Vector3(1.6f, 10f, 0f), RitualSpotVerdict.TooFarFromIdeal, "A spot 1.6 m from the ideal point was accepted");
        Spot(new Vector3(0f, 11.2f, 0f), RitualSpotVerdict.Accepted, "A spot 1.2 m above the site height was rejected");
        Spot(new Vector3(0f, 11.3f, 0f), RitualSpotVerdict.TooFarFromSiteHeight, "A spot 1.3 m above the site height was accepted");
        Spot(new Vector3(0f, 8.7f, 0f), RitualSpotVerdict.TooFarFromSiteHeight, "A spot 1.3 m below the site height was accepted");
        Spot(new Vector3(1f, 11f, 0f), RitualSpotVerdict.Accepted, "A spot 1.41 m away in 3D (1.0 horizontal, 1.0 up) was rejected");
        Spot(new Vector3(1.2f, 11f, 0f), RitualSpotVerdict.TooFarFromIdeal, "A spot 1.56 m away in 3D (1.2 horizontal, 1.0 up) was accepted");
        Require(CongregationPlacementRules.EvaluateSpot(new Vector3(0f, 10f, 0f), new Vector3(2f, 12f, 0f), 10f) == RitualSpotVerdict.TooFarFromIdeal,
            "The offset from the ideal point was not checked before the site height");
    }

    static void Main()
    {
        CheckNormaliser();
        Console.WriteLine("CongregationPlacementChecks: weather name normaliser, list separators, null and empty inputs and the eclipse rule passed.");
        CheckBan();
        Console.WriteLine("CongregationPlacementChecks: ban over the level and time-of-day weather sources passed.");
        CheckWeight();
        Console.WriteLine("CongregationPlacementChecks: banned weight zero, default list, empty list and weight clamp passed.");
        CheckSpots();
        Console.WriteLine("CongregationPlacementChecks: ritual spot offset and site height limits, 3D distance and check order passed.");
    }
}
