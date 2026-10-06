using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;
public static class BlacksiteLandingSearchChecks
{
    // Moon search now yields to actual player-loop updates for asynchronous deck construction.
    public static void Run() => BlacksiteVowTouchdownChecks.Run();
    public static void RegisterLadders(Transform[] transforms)
    {
        BlacksiteWorldLadder.All.Clear();
        foreach (var bottom in transforms.Where(t => t.name.StartsWith("FixtureLadder") && t.name.EndsWith("_bottomOfLadderPosition")))
        {
            string prefix = bottom.name.Split('_')[0];
            var top = transforms.Single(t => t.name == prefix + "_topOfLadderPosition");
            var plane = transforms.Single(t => t.name == prefix + "_ladderPlayerPositionNode");
            var ladder = new BlacksiteWorldLadder(bottom, top, plane); BlacksiteWorldLadder.All.Add(ladder);
            bool valid = ladder.TryPoints(2305, out var points, out var reason);
            Debug.Log("LADDER bottom=" + bottom.position + " valid=" + valid + " reason=" + reason);
        }
    }
    // The entrance route from a placed hull's exit, built the way the deleted
    // BlacksiteLandingApproach.TryBuild built one with no retained route: the door resolved from the
    // exit's own outside navigation, then the sliced approach walked to completion.
    internal static bool BuildRoute(Transform ship, Vector3 outside, Vector3 entrance, int mask, bool hover, out Vector3[] points, out string reason)
    {
        var approach = BlacksiteLandingGeometry.ResolveEntranceApproach(entrance, mask,
            () => BlacksiteLandingGeometry.ReachableFrom(outside, mask, ~BlacksiteShipNavigation.DeckAreaMask));
        if (!approach.Resolved) { points = null; reason = approach.Refusal; return false; }
        var route = new BlacksiteLandingApproach(ship.position, ship.rotation, outside, approach, mask, hover);
        while (!route.Complete) route.Advance();
        points = route.Waypoints; reason = route.Reason; return route.Success;
    }
}
