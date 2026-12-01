using System.Reflection;
using Fakes;
using UnityEngine;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
using Y4NGZUpgrades.Patches;
using static Checks;

// #1840: BlacksiteCourierDroneLink - the Unity-free half of BlacksiteCourierDroneBridge - on plain .NET.
// The bridge adds only the clock, the frame number, the Y4NGZ Upgrades plugin probe and the log sink,
// and every one of them is an argument here, so these rows drive the production lookup, protocol read,
// binding and neutral calls. FakeAssembly stands in for what is loaded.

var info = new List<string>();
var warnings = new List<string>();
const string Prefix = "[MoonContracts.Blacksite] ";
const string Off = Prefix + "Courier drone targeting stays off: ";
const int Limit = BlacksiteCourierDroneLink.MaximumResolveAttempts;
const float Throttle = BlacksiteCourierDroneLink.ResolveRetryIntervalSeconds;
Func<bool> present = () => true;

BlacksiteCourierDroneLink NewLink()
{
    info.Clear();
    warnings.Clear();
    CourierDroneApi.Reset();
    return new BlacksiteCourierDroneLink(info.Add, warnings.Add);
}

string Lines() => string.Join(" | ", info.Concat(warnings));

void CheckNeutral(BlacksiteCourierDroneLink link, string state)
{
    bool drone = link.TryGetDrone(1, out Vector3 position, out bool inside, out int health, out int maxHealth);
    Check(!drone && position.x == 0f && position.y == 0f && position.z == 0f && !inside && health == 0 && maxHealth == 0,
        $"#1840 ({state}): TryGetDrone answers no drone with zero outs");
    Check(!link.IsTargetable(1) && link.HitboxOrNull(1) == null,
        $"#1840 ({state}): nothing is targetable and there is no hitbox");
    Check(!link.TryDamage(2, new EnemyAI()) && CourierDroneApi.DamageCalls == 0 && CourierDroneApi.Health == CourierDroneApi.MaxHealth,
        $"#1840 ({state}): TryDamage applies nothing and reaches nothing");
    Check(!link.HasRecentlyAttacked(CourierDroneApi.Marked) && !link.HasRecentlyAttacked(null),
        $"#1840 ({state}): no attack mark is reported");
}

// (a) Y4NGZ Upgrades not loaded: the first gameplay call settles it, with one line, and never scans.
{
    var link = NewLink();
    int scans = 0;
    bool bound = link.Resolve(0f, () => false, () => { scans++; return new Assembly[] { typeof(CourierDroneApi).Assembly }; });
    Check(!bound && !link.IsBound && link.IsPermanentlyInert && scans == 0,
        $"#1840 (a): with Y4NGZ Upgrades not loaded the link goes inert at once without scanning; bound={bound}, scans={scans}");
    Check(info.Count == 1 && warnings.Count == 0 && info[0] == Off + "Y4NGZ Upgrades is not loaded.",
        $"#1840 (a): one info line says why; was [{Lines()}]");
    Check(!link.Resolve(100f, present, () => new Assembly[] { typeof(CourierDroneApi).Assembly }) && link.IsPermanentlyInert && info.Count == 1,
        $"#1840 (a): an inert link stays inert even if asked again with the API loaded, and says nothing more; was [{Lines()}]");
    CheckNeutral(link, "a, absent");
}

// (a) A plugin entry with no assembly loaded yet: throttled lookups until the budget runs out.
{
    var link = NewLink();
    Func<Assembly[]> unrelated = () => new Assembly[] { new FakeAssembly("SomeOtherMod", null) };
    float now = 0f;
    for (int attempt = 1; attempt < Limit; attempt++)
    {
        link.Resolve(now, present, unrelated);
        // Inside the throttle window: not an attempt. Counting it would exhaust the budget early.
        link.Resolve(now + Throttle * .5f, present, unrelated);
        now += Throttle;
    }
    Check(!link.IsPermanentlyInert && !link.IsBound && info.Count == 1 && info[0].StartsWith(Prefix + "Courier drone targeting not bound yet:"),
        $"#1840 (a): {Limit - 1} counted lookups (and as many throttled calls) leave the link waiting, with one line; was [{Lines()}]");
    CheckNeutral(link, "a, waiting");
    link.Resolve(now, present, unrelated);
    Check(link.IsPermanentlyInert && info.Count == 2 && info[1] == Off + $"Y4NGZUpgrades did not load within {Limit} throttled lookups.",
        $"#1840 (a): lookup {Limit} exhausts the budget and the link goes inert with one line; was [{Lines()}]");
    CheckNeutral(link, "a, budget spent");
}

// (a) The pack's assembly loaded without the API (an older Y4NGZ Upgrades): settled at once.
{
    var link = NewLink();
    link.Resolve(0f, present, () => new Assembly[] { new FakeAssembly("Y4NGZUpgrades", null) });
    Check(link.IsPermanentlyInert && info.Count == 1
            && info[0] == Off + "Y4NGZUpgrades is loaded, but no loaded assembly exposes Y4NGZUpgrades.Patches.CourierDroneApi.",
        $"#1840 (a): an Y4NGZ Upgrades without the drone API settles the answer on the first lookup; was [{Lines()}]");
    CheckNeutral(link, "a, old pack");
}

// (b) A protocol this build does not understand, and a protocol that is not a field.
foreach (var (api, line, why) in new[]
{
    (typeof(ProtocolTwoApi), Off + "CourierDroneApi speaks protocol 2, this build understands only 1.", "protocol 2"),
    (typeof(PropertyProtocolApi), Off + "CourierDroneApi exposes no readable ProtocolVersion.", "a ProtocolVersion property, not a field"),
})
{
    var link = NewLink();
    bool bound = link.Resolve(0f, present, () => new Assembly[] { new FakeAssembly("Y4NGZUpgrades", api) });
    Check(!bound && link.IsPermanentlyInert && info.Count == 1 && info[0] == line,
        $"#1840 (b): {why} leaves the link inert with one line; bound={bound}, was [{Lines()}]");
    CheckNeutral(link, "b, " + why);
}

// (c) Protocol 1, but one of the five members is missing or not the contract's signature.
foreach (var (api, member, why) in new[]
{
    (typeof(MissingHitboxApi), "HitboxOrNull", "no HitboxOrNull"),
    (typeof(WideDamageApi), "TryDamage", "TryDamage(int, object)"),
    (typeof(IntTargetableApi), "IsTargetable", "an int IsTargetable"),
})
{
    var link = NewLink();
    bool bound = link.Resolve(0f, present, () => new Assembly[] { new FakeAssembly("Y4NGZUpgrades", api) });
    Check(!bound && link.IsPermanentlyInert && info.Count == 1
            && info[0] == Off + $"CourierDroneApi has no '{member}' with the expected signature.",
        $"#1840 (c): {why} leaves the link inert and names {member}; bound={bound}, was [{Lines()}]");
    CheckNeutral(link, "c, " + why);
}

// (d) The matching API, found by its full name among the loaded assemblies.
{
    var link = NewLink();
    bool bound = link.Resolve(0f, present, () => new Assembly[] { new FakeAssembly("SomeOtherMod", null), typeof(CourierDroneApi).Assembly });
    Check(bound && link.IsBound && !link.IsPermanentlyInert && info.Count == 1 && warnings.Count == 0
            && info[0].StartsWith(Prefix + "Y4NGZ Upgrades courier drone bound (BlacksiteCourierDroneBridgeChecks)"),
        $"#1840 (d): the matching API binds with one line naming its assembly; bound={bound}, was [{Lines()}]");
    Check(link.Resolve(0f, () => throw new Exception("a bound link must not ask again"), () => throw new Exception("nor scan")),
        "#1840 (d): a bound link answers at once without asking for the plugin or scanning again");

    var soldier = new EnemyAI();
    Check(link.TryDamage(2, soldier) && CourierDroneApi.DamageCalls == 1 && CourierDroneApi.LastDamage == 2
            && ReferenceEquals(CourierDroneApi.LastSource, soldier) && CourierDroneApi.Health == CourierDroneApi.MaxHealth - 2,
        $"#1840 (d): TryDamage forwards the damage and the soldier as its source and returns the pack's answer; calls={CourierDroneApi.DamageCalls}, "
        + $"damage={CourierDroneApi.LastDamage}, health={CourierDroneApi.Health}");
    Check(!link.TryDamage(0, null) && CourierDroneApi.DamageCalls == 2 && CourierDroneApi.LastSource == null,
        "#1840 (d): a refusal is forwarded too, and a null source is passed through rather than refused");

    // One cross-mod call per member per frame, however many soldiers ask.
    CourierDroneApi.DroneQueries = CourierDroneApi.TargetableQueries = CourierDroneApi.HitboxQueries = 0;
    for (int soldierAsking = 0; soldierAsking < 6; soldierAsking++)
    {
        link.TryGetDrone(10, out _, out _, out _, out _);
        link.IsTargetable(10);
        link.HitboxOrNull(10);
    }
    bool seen = link.TryGetDrone(10, out Vector3 position, out bool inside, out int health, out int maxHealth);
    Check(seen && position.x == 1f && position.y == 2f && position.z == 3f && inside && health == CourierDroneApi.MaxHealth - 2
            && maxHealth == CourierDroneApi.MaxHealth && link.IsTargetable(10) && ReferenceEquals(link.HitboxOrNull(10), CourierDroneApi.Hitbox),
        $"#1840 (d): the snapshot carries the pack's values; seen={seen}, health={health}/{maxHealth}, inside={inside}");
    Check(CourierDroneApi.DroneQueries == 1 && CourierDroneApi.TargetableQueries == 1 && CourierDroneApi.HitboxQueries == 1,
        $"#1840 (d): seven asks in one frame are one call each; drone={CourierDroneApi.DroneQueries}, "
        + $"targetable={CourierDroneApi.TargetableQueries}, hitbox={CourierDroneApi.HitboxQueries}");
    link.TryGetDrone(11, out _, out _, out _, out _);
    Check(CourierDroneApi.DroneQueries == 2, "#1840 (d): the next frame asks again");

    // A hit drops the frame's snapshot, so the same frame sees what the hit left behind.
    Check(link.TryDamage(CourierDroneApi.Health, soldier), "#1840 (d): the killing hit is applied");
    bool alive = link.TryGetDrone(11, out position, out inside, out health, out maxHealth);
    Check(!alive && CourierDroneApi.DroneQueries == 3 && health == 0 && maxHealth == 0 && !inside && position.x == 0f
            && !link.IsTargetable(11) && link.HitboxOrNull(11) == null,
        $"#1840 (d): after the killing hit the same frame reads no drone, nothing targetable and no hitbox; alive={alive}, queries={CourierDroneApi.DroneQueries}");

    Check(link.HasRecentlyAttacked(CourierDroneApi.Marked) && !link.HasRecentlyAttacked(soldier),
        "#1840 (d): the drone's attack mark is forwarded per enemy");

    // A member that throws answers neutrally and is reported once for the session.
    CourierDroneApi.Reset();
    CourierDroneApi.Throw = true;
    bool thrown = link.TryGetDrone(20, out position, out inside, out health, out maxHealth);
    Check(!thrown && health == 0 && maxHealth == 0 && !inside && !link.IsTargetable(20) && warnings.Count == 1
            && warnings[0].StartsWith(Prefix + "CourierDroneApi.TryGetDrone threw: "),
        $"#1840 (d): a throwing member answers neutrally and logs one warning; was [{Lines()}]");
    link.TryGetDrone(21, out _, out _, out _, out _);
    Check(warnings.Count == 1, $"#1840 (d): and only one for the session; was [{Lines()}]");
}

Console.WriteLine($"PASS {Checks.Passed} courier drone bridge checks: absent, budget, old pack, protocol, signature and matching API rows.");
