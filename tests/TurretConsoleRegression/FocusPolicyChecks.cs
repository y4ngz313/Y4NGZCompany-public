using System;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.TurretConsoleRegression
{
    // #1560 S7a2 R60-R76: the focus/input policy the console's Unity partials apply each frame
    // (claim timing, aborts, trigger interactability and reset, camera blend and FOV, input gating).
    // #1760 W14-D R2-R3: the arrow keys' gun switch gate.
    internal static class FocusPolicyChecks
    {
        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1560-S7a2-R60", "ClaimWaitsForArrivalOrDeadline", ClaimWaitsForArrivalOrDeadline),
            ("1560-S7a2-R61", "AbortPrecedence", AbortPrecedence),
            ("1560-S7a2-R62", "EveryAbortReleasesAndUnfocusesOnce", EveryAbortReleasesAndUnfocusesOnce),
            ("1560-S7a2-R63", "TriggerInteractableOnlyIdleAndFree", TriggerInteractableOnlyIdleAndFree),
            ("1560-S7a2-R64", "UnavailableWithoutReasonIsOffline", UnavailableWithoutReasonIsOffline),
            ("1560-S7a2-R65", "CameraEasesInAtLockRate", CameraEasesInAtLockRate),
            ("1560-S7a2-R66", "CameraNeverEndsWhileFocused", CameraNeverEndsWhileFocused),
            ("1560-S7a2-R67", "CameraReturnEndsOnceAfterUnfocus", CameraReturnEndsOnceAfterUnfocus),
            ("1560-S7a2-R68", "RefocusDuringReturnContinuesBlend", RefocusDuringReturnContinuesBlend),
            ("1560-S7a2-R69", "ReturnSnapsForDeathAndTeleport", ReturnSnapsForDeathAndTeleport),
            ("1560-S7a2-R70", "FovEasesTowardTerminal", FovEasesTowardTerminal),
            ("1560-S7a2-R71", "AimAndFireOnlyWhileOperating", AimAndFireOnlyWhileOperating),
            ("1760-W14D-R2", "GunSwitchOnlyWhileOperatingWithTheKeysFree", GunSwitchOnlyWhileOperatingWithTheKeysFree),
            ("1760-W14D-R3", "ArrowsCycleTheGunsAndNeverNoOp", ArrowsCycleTheGunsAndNeverNoOp),
            ("1560-S7a2-R72", "QuitOnlyWhileFocused", QuitOnlyWhileFocused),
            ("1560-S7a2-R73", "ChatClosingEscDoesNotQuit", ChatClosingEscDoesNotQuit),
            ("1560-S7a2-R75", "ClaimFlowArrivalOperateAndRefusal", ClaimFlowArrivalOperateAndRefusal),
            ("1560-S7a2-R76", "StaleTriggerResetOnlyWhenNobodyHoldsIt", StaleTriggerResetOnlyWhenNobodyHoldsIt),
            ("1560-U1-R20", "FocusedOperatorSeesNoHoverTip", FocusedOperatorSeesNoHoverTip),
            ("1560-U1-R21", "HoverTipReturnsOnEveryExit", HoverTipReturnsOnEveryExit),
            ("1560-U1-R22", "OperateHintNamesTheBoundKey", OperateHintNamesTheBoundKey),
        };

        private const float Frame = 1f / 60f;

        private static readonly TurretConsoleBlock[] Blocks =
        {
            TurretConsoleBlock.None,
            TurretConsoleBlock.NotInstalled,
            TurretConsoleBlock.InUse,
            TurretConsoleBlock.InOrbit,
            TurretConsoleBlock.NoPower,
            TurretConsoleBlock.Emergency,
            TurretConsoleBlock.Offline,
        };

        private static void ClaimWaitsForArrivalOrDeadline()
        {
            Check.That(!TurretConsoleFocusPolicy.ShouldSendClaim(false, 0.1f, 1f),
                "claim timing: an early focus with the body still 1 m from the stand must wait for the body lock");
            Check.That(TurretConsoleFocusPolicy.ShouldSendClaim(false, 0.1f, 0.25f),
                "claim timing: a body within 0.25 m of the stand has arrived (inclusive)");
            Check.That(!TurretConsoleFocusPolicy.ShouldSendClaim(false, 0.1f, 0.2501f),
                "claim timing: a body just beyond 0.25 m has not arrived");
            Check.That(!TurretConsoleFocusPolicy.ShouldSendClaim(false, 0.59f, 2f),
                "claim timing: before 0.6 s a far body still waits");
            Check.That(TurretConsoleFocusPolicy.ShouldSendClaim(false, 0.6f, 2f),
                "claim timing: at 0.6 s the claim goes out even if the body never arrived (inclusive)");
            Check.That(!TurretConsoleFocusPolicy.ShouldSendClaim(true, 0.1f, 0f),
                "claim timing: a claim already sent is never sent again, arrived or not");
            Check.That(!TurretConsoleFocusPolicy.ShouldSendClaim(true, 10f, 5f),
                "claim timing: a claim already sent is never sent again, however late");
        }

        private static void AbortPrecedence()
        {
            Check.Equal(TurretConsoleExit.Died, TurretConsoleFocusPolicy.ResolveAbort(true, true, true, true, true),
                "abort precedence: death outranks every other reason");
            Check.Equal(TurretConsoleExit.RoundReset, TurretConsoleFocusPolicy.ResolveAbort(false, true, true, true, true),
                "abort precedence: the firing cutscene (round reset) outranks take-off and a trigger cancel");
            Check.Equal(TurretConsoleExit.ShipLeaving, TurretConsoleFocusPolicy.ResolveAbort(false, true, false, false, true),
                "abort precedence: the ship leaving outranks a trigger cancel");
            Check.Equal(TurretConsoleExit.ShipLeaving, TurretConsoleFocusPolicy.ResolveAbort(false, false, true, false, false),
                "abort precedence: the ship in orbit (inShipPhase) ends the focus as ShipLeaving");
            Check.Equal(TurretConsoleExit.Cancelled, TurretConsoleFocusPolicy.ResolveAbort(false, false, false, false, true),
                "abort precedence: a trigger cancel alone (teleport, another user) is Cancelled");
            Check.Equal(TurretConsoleExit.None, TurretConsoleFocusPolicy.ResolveAbort(false, false, false, false, false),
                "abort precedence: nothing wrong keeps the focus");
        }

        private static void EveryAbortReleasesAndUnfocusesOnce()
        {
            var inputs = new (bool Dead, bool Leaving, bool Phase, bool Cutscene, bool Cancel, TurretConsoleExit Exit)[]
            {
                (true, false, false, false, false, TurretConsoleExit.Died),
                (false, false, false, true, false, TurretConsoleExit.RoundReset),
                (false, true, false, false, false, TurretConsoleExit.ShipLeaving),
                (false, false, true, false, false, TurretConsoleExit.ShipLeaving),
                (false, false, false, false, true, TurretConsoleExit.Cancelled),
            };

            foreach (var input in inputs)
            {
                TurretConsoleExit reason = TurretConsoleFocusPolicy.ResolveAbort(
                    input.Dead, input.Leaving, input.Phase, input.Cutscene, input.Cancel);
                Check.Equal(input.Exit, reason, "abort reason resolves for " + input.Exit);

                for (int start = 0; start < 3; start++)
                {
                    TurretConsoleFocusMachine machine = Focused(start, 5f);
                    string label = input.Exit + " from " + StartLabel(start);
                    TurretConsoleStep step = machine.Abort(reason, 6f);
                    Check.That(step.CallRelease, "every abort releases the turret: " + label);
                    Check.That(step.Unfocus, "every abort unfocuses: " + label);
                    Check.Equal(reason, step.Exit, "the abort reports its reason: " + label);
                    Check.Equal(TurretConsoleFocusState.Idle, machine.State, "every abort leaves the machine Idle: " + label);

                    // Our own StopSpecialAnimation fires onCancelAnimation again: it must be a no-op.
                    TurretConsoleStep again = machine.Abort(TurretConsoleExit.Cancelled, 6f);
                    Check.That(!again.CallRelease && !again.Unfocus && again.Exit == TurretConsoleExit.None,
                        "the re-entrant cancel after an abort does nothing: " + label);
                }
            }

            TurretConsoleFocusMachine despawned = Focused(2, 5f);
            TurretConsoleStep shutdown = despawned.Abort(TurretConsoleExit.Despawned, 6f);
            Check.That(shutdown.CallRelease && shutdown.Unfocus && shutdown.Exit == TurretConsoleExit.Despawned,
                "a despawn while operating releases and unfocuses");
            TurretConsoleStep secondShutdown = despawned.Abort(TurretConsoleExit.Despawned, 6f);
            Check.That(!secondShutdown.CallRelease && !secondShutdown.Unfocus,
                "shutdown is idempotent (OnDisable then OnDestroy)");
        }

        private static void TriggerInteractableOnlyIdleAndFree()
        {
            Check.That(TurretConsoleFocusPolicy.TriggerInteractable(TurretConsoleFocusState.Idle, TurretConsoleBlock.None),
                "trigger: an idle console with nothing blocking it is interactable");
            foreach (TurretConsoleBlock block in Blocks)
            {
                if (block == TurretConsoleBlock.None)
                    continue;
                Check.That(!TurretConsoleFocusPolicy.TriggerInteractable(TurretConsoleFocusState.Idle, block),
                    "trigger: a blocked console is not interactable (" + block + ")");
            }

            Check.That(!TurretConsoleFocusPolicy.TriggerInteractable(TurretConsoleFocusState.Claiming, TurretConsoleBlock.None),
                "trigger: never interactable while this peer is claiming");
            Check.That(!TurretConsoleFocusPolicy.TriggerInteractable(TurretConsoleFocusState.Operating, TurretConsoleBlock.None),
                "trigger: never interactable while this peer is operating");

            TurretConsoleFocusMachine machine = Focused(2, 1f);
            machine.Quit(2f);
            Check.That(TurretConsoleFocusPolicy.TriggerInteractable(machine.State, TurretConsoleBlock.None),
                "trigger: interactable again once the focus ended");
        }

        private static void UnavailableWithoutReasonIsOffline()
        {
            Check.Equal(TurretConsoleBlock.Offline, TurretConsoleFocusPolicy.EffectiveBlock(TurretConsoleBlock.None, false),
                "block: an unavailable turret with no named reason shows Offline");
            Check.Equal(TurretConsoleBlock.None, TurretConsoleFocusPolicy.EffectiveBlock(TurretConsoleBlock.None, true),
                "block: an available turret with no reason stays operable");
            Check.Equal(TurretConsoleBlock.InUse, TurretConsoleFocusPolicy.EffectiveBlock(TurretConsoleBlock.InUse, false),
                "block: a named reason is kept when the turret is also unavailable");
            Check.Equal(TurretConsoleBlock.NotInstalled, TurretConsoleFocusPolicy.EffectiveBlock(TurretConsoleBlock.NotInstalled, false),
                "block: not installed is kept when the turret is also unavailable");
            Check.That(!TurretConsoleFocusPolicy.TriggerInteractable(TurretConsoleFocusState.Idle,
                    TurretConsoleFocusPolicy.EffectiveBlock(TurretConsoleBlock.None, false)),
                "block: an unavailable turret is never interactable");
        }

        private static void CameraEasesInAtLockRate()
        {
            var blend = new TurretConsoleCameraBlend();
            Check.That(!blend.Active && blend.Weight == 0f, "camera: a new blend is inactive at weight 0");

            Check.Equal(TurretConsoleCameraAction.Blend, blend.Step(true, Frame), "camera: a focused step blends");
            Check.Near(20f / 60f, blend.Weight, 1e-5f, "camera: the first 60 fps focused step moves 20/s of the way (terminal lock rate)");
            blend.Step(true, Frame);
            Check.Near(1f - (2f / 3f) * (2f / 3f), blend.Weight, 1e-5f, "camera: the second step eases the rest at the same rate");

            for (int i = 2; i < 21; i++)
                blend.Step(true, Frame);
            Check.That(blend.Weight > 0.999f && blend.Weight <= 1f, "camera: about 0.35 s of focus reaches the anchor without overshoot");

            var longFrame = new TurretConsoleCameraBlend();
            longFrame.Step(true, 0.1f);
            Check.Near(1f, longFrame.Weight, 0f, "camera: a long frame clamps at the anchor, never past it");
        }

        private static void CameraNeverEndsWhileFocused()
        {
            var blend = new TurretConsoleCameraBlend();
            Check.Equal(TurretConsoleCameraAction.Blend, blend.Step(true, 0f),
                "camera: a zero-length focused frame still blends (weight 0 is not an end while focused)");
            Check.That(blend.Active, "camera: the blend is active from the first focused step");
            for (int i = 0; i < 600; i++)
            {
                TurretConsoleCameraAction action = blend.Step(true, i % 2 == 0 ? Frame : 0f);
                Check.Equal(TurretConsoleCameraAction.Blend, action, "camera: no restore or release while focused (step " + i + ")");
            }
        }

        private static void CameraReturnEndsOnceAfterUnfocus()
        {
            var blend = new TurretConsoleCameraBlend();
            blend.Step(true, 0.1f);
            Check.Near(1f, blend.Weight, 0f, "setup: focused at the anchor");

            Check.Equal(TurretConsoleCameraAction.Blend, blend.Step(false, Frame), "camera: the first unfocused step blends back");
            Check.Near(2f / 3f, blend.Weight, 1e-5f, "camera: the return eases at the same 20/s rate");

            int blends = 1;
            TurretConsoleCameraAction action;
            while ((action = blend.Step(false, Frame)) == TurretConsoleCameraAction.Blend)
            {
                Check.That(blend.Weight > TurretConsoleCameraBlend.EndWeight, "camera: a return blend step keeps a weight above the end weight");
                blends++;
                Check.That(blends < 100, "camera: the return blend ends");
            }

            // (2/3)^17 = 0.00101 still blends; (2/3)^18 = 0.00068 ends.
            Check.Equal(17, blends, "camera: the return ends on the first step at or below weight 0.001");
            Check.Equal(TurretConsoleCameraAction.Restore, action, "camera: the return ends with exactly one restore");
            Check.That(!blend.Active && blend.Weight == 0f, "camera: after the restore the blend is inactive at weight 0");
            Check.Equal(TurretConsoleCameraAction.None, blend.Step(false, Frame), "camera: nothing is written after the restore");
            Check.Equal(TurretConsoleCameraAction.None, blend.End(), "camera: ending an ended blend restores nothing");
        }

        private static void RefocusDuringReturnContinuesBlend()
        {
            var blend = new TurretConsoleCameraBlend();
            blend.Step(true, 0.1f);
            blend.Step(false, Frame);
            blend.Step(false, Frame);
            blend.Step(false, Frame);
            float returning = blend.Weight;
            Check.Near(8f / 27f, returning, 1e-5f, "setup: three return steps");
            Check.That(blend.Active, "camera: the blend stays active during the return (the saved head pose is kept)");

            Check.Equal(TurretConsoleCameraAction.Blend, blend.Step(true, Frame), "camera: a re-focus blends");
            Check.Near(returning + (1f - returning) / 3f, blend.Weight, 1e-5f,
                "camera: a re-focus continues from the current weight instead of jumping back to the head");
        }

        private static void ReturnSnapsForDeathAndTeleport()
        {
            Check.That(TurretConsoleFocusPolicy.ShouldSnapReturn(true, 0f), "snap: a dead player's camera goes home at once");
            Check.That(!TurretConsoleFocusPolicy.ShouldSnapReturn(false, 0.9f), "snap: a normal quit blends back");
            Check.That(!TurretConsoleFocusPolicy.ShouldSnapReturn(false, TurretConsoleFocusPolicy.ReturnSnapMetres),
                "snap: exactly the snap distance still blends");
            Check.That(TurretConsoleFocusPolicy.ShouldSnapReturn(false, TurretConsoleFocusPolicy.ReturnSnapMetres + 0.01f),
                "snap: a head teleported away from the console snaps instead of sweeping the camera");

            var blend = new TurretConsoleCameraBlend();
            Check.Equal(TurretConsoleCameraAction.None, blend.End(), "snap: ending a blend that never ran restores nothing");
            blend.Step(true, Frame);
            Check.Equal(TurretConsoleCameraAction.Restore, blend.End(), "snap: ending a running blend restores once");
            Check.That(!blend.Active && blend.Weight == 0f, "snap: an ended blend is inactive at weight 0");
            Check.Equal(TurretConsoleCameraAction.None, blend.End(), "snap: a second end restores nothing");
        }

        private static void FovEasesTowardTerminal()
        {
            Check.Near(65.4f, TurretConsoleFocusPolicy.StepFov(66f, Frame), 1e-4f,
                "fov: one 60 fps step from 66 moves 6/s of the way to the terminal's 60");
            Check.Near(47.4f, TurretConsoleFocusPolicy.StepFov(46f, Frame), 1e-4f,
                "fov: from below (inspect FOV) it eases up toward 60 at the same rate");
            Check.Near(TurretConsoleRules.TerminalFov, TurretConsoleFocusPolicy.StepFov(68f, 0.5f), 0f,
                "fov: a long frame lands on 60 without passing it");

            float fov = 66f;
            for (int i = 0; i < 240; i++)
            {
                float next = TurretConsoleFocusPolicy.StepFov(fov, Frame);
                Check.That(next <= fov && next >= TurretConsoleRules.TerminalFov, "fov: easing down never passes 60 (step " + i + ")");
                fov = next;
            }

            Check.Near(TurretConsoleRules.TerminalFov, fov, 0.01f, "fov: four seconds of focus settle on 60");
        }

        private static void AimAndFireOnlyWhileOperating()
        {
            Check.That(TurretConsoleFocusPolicy.AcceptsAimInput(TurretConsoleFocusState.Operating, false, false),
                "aim gate: operating with chat and quick menu closed takes aim and fire");
            Check.That(!TurretConsoleFocusPolicy.AcceptsAimInput(TurretConsoleFocusState.Operating, true, false),
                "aim gate: chat holding the keys blocks aim and fire");
            Check.That(!TurretConsoleFocusPolicy.AcceptsAimInput(TurretConsoleFocusState.Operating, false, true),
                "aim gate: an open quick menu blocks aim and fire");
            Check.That(!TurretConsoleFocusPolicy.AcceptsAimInput(TurretConsoleFocusState.Claiming, false, false),
                "aim gate: no aim or fire before the host granted the turret");
            Check.That(!TurretConsoleFocusPolicy.AcceptsAimInput(TurretConsoleFocusState.Idle, false, false),
                "aim gate: no aim or fire without focus");
        }

        private static readonly TurretSide[] Sides = { TurretSide.Port, TurretSide.Starboard };

        // #1760 W14-D R2: an arrow switches guns only while operating with chat and the quick menu out of the way (the
        // frame chat closed on included), and never to a gun that is not spawned (the focus would lose its view).
        private static void GunSwitchOnlyWhileOperatingWithTheKeysFree()
        {
            foreach (TurretSide selected in Sides)
            {
                TurretSide other = TurretSides.Other(selected);
                string label = selected + " -> " + other;
                Check.That(TurretConsoleFocusPolicy.AcceptsSideSelect(TurretConsoleFocusState.Operating, false, false, true),
                    "gun switch: operating with the keys free switches " + label);
                Check.That(!TurretConsoleFocusPolicy.AcceptsSideSelect(TurretConsoleFocusState.Operating, true, false, true),
                    "gun switch: an arrow typed into chat switches nothing (" + label + ")");
                Check.That(!TurretConsoleFocusPolicy.AcceptsSideSelect(
                        TurretConsoleFocusState.Operating, TurretConsoleFocusPolicy.ChatHoldsInput(false, true), false, true),
                    "gun switch: the frame chat closed on still belongs to chat (" + label + ")");
                Check.That(!TurretConsoleFocusPolicy.AcceptsSideSelect(TurretConsoleFocusState.Operating, false, true, true),
                    "gun switch: an open quick menu switches nothing (" + label + ")");
                Check.That(!TurretConsoleFocusPolicy.AcceptsSideSelect(TurretConsoleFocusState.Claiming, false, false, true),
                    "gun switch: no switch before the host granted the turret (" + label + ")");
                Check.That(!TurretConsoleFocusPolicy.AcceptsSideSelect(TurretConsoleFocusState.Idle, false, false, true),
                    "gun switch: no switch without focus (" + label + ")");
                Check.That(!TurretConsoleFocusPolicy.AcceptsSideSelect(TurretConsoleFocusState.Operating, false, false, false),
                    "gun switch: a gun that is not spawned is never switched to (" + label + ")");
            }
        }

        // #1760 W14-D R3: the gun-select presses cycle through the guns, so every press switches (wrapping at both ends), and a
        // press toward a gun that is not spawned is still refused.
        private static void ArrowsCycleTheGunsAndNeverNoOp()
        {
            var cases = new (TurretSide Selected, bool Left, bool Right, TurretSide After)[]
            {
                (TurretSide.Port, true, false, TurretSide.Starboard),
                (TurretSide.Port, false, true, TurretSide.Starboard),
                (TurretSide.Starboard, true, false, TurretSide.Port),
                (TurretSide.Starboard, false, true, TurretSide.Port),
            };
            foreach (var c in cases)
            {
                string label = c.Selected + (c.Left ? " Left" : " Right");
                Check.That(TurretConsoleRules.SideForSelect(c.Selected, c.Left, c.Right, out TurretSide side), "cycle: names a gun (" + label + ")");
                Check.Equal(c.After, side, "cycle: the gun after " + label);
                Check.That(side != c.Selected, "cycle: never a no-op (" + label + ")");
                Check.That(TurretConsoleFocusPolicy.AcceptsSideSelect(TurretConsoleFocusState.Operating, false, false, true),
                    "cycle: the press switches (" + label + ")");
                Check.That(!TurretConsoleFocusPolicy.AcceptsSideSelect(TurretConsoleFocusState.Operating, false, false, false),
                    "cycle: a press toward an unspawned gun is refused (" + label + ")");
            }

            // Port selected; Left, Left, Right, Right, Right: every press switches.
            TurretSide current = TurretSide.Port;
            var presses = new (bool Left, bool Right, TurretSide After)[]
            {
                (true, false, TurretSide.Starboard), (true, false, TurretSide.Port), (false, true, TurretSide.Starboard),
                (false, true, TurretSide.Port), (false, true, TurretSide.Starboard),
            };
            for (int i = 0; i < presses.Length; i++)
            {
                Check.That(TurretConsoleRules.SideForSelect(current, presses[i].Left, presses[i].Right, out current),
                    "arrow sequence: press " + i + " names a gun");
                Check.Equal(presses[i].After, current, "arrow sequence: the gun after press " + i);
            }
        }

        private static void QuitOnlyWhileFocused()
        {
            Check.That(TurretConsoleFocusPolicy.AcceptsQuitInput(TurretConsoleFocusState.Claiming, false),
                "quit gate: a claiming focus can be quit");
            Check.That(TurretConsoleFocusPolicy.AcceptsQuitInput(TurretConsoleFocusState.Operating, false),
                "quit gate: an operating focus can be quit");
            Check.That(!TurretConsoleFocusPolicy.AcceptsQuitInput(TurretConsoleFocusState.Idle, false),
                "quit gate: nothing to quit without focus");
            Check.That(!TurretConsoleFocusPolicy.AcceptsQuitInput(TurretConsoleFocusState.Operating, true),
                "quit gate: keys typed into chat do not quit");
        }

        private static void ChatClosingEscDoesNotQuit()
        {
            Check.That(TurretConsoleFocusPolicy.ChatHoldsInput(true, false), "chat gate: open chat holds the keys");
            bool escClosingChat = TurretConsoleFocusPolicy.ChatHoldsInput(false, true);
            Check.That(escClosingChat, "chat gate: the frame chat closed on still belongs to chat");
            Check.That(!TurretConsoleFocusPolicy.AcceptsQuitInput(TurretConsoleFocusState.Operating, escClosingChat),
                "chat gate: the ESC that closes chat must not also quit the console");
            Check.That(!TurretConsoleFocusPolicy.ChatHoldsInput(false, false), "chat gate: closed chat releases the keys");
            Check.That(TurretConsoleFocusPolicy.AcceptsQuitInput(TurretConsoleFocusState.Operating,
                    TurretConsoleFocusPolicy.ChatHoldsInput(false, false)),
                "chat gate: the next ESC quits");
        }

        private static void ClaimFlowArrivalOperateAndRefusal()
        {
            var machine = new TurretConsoleFocusMachine();
            Check.That(machine.TryBeginFocus(10f), "flow: the interact begins focus");
            Check.That(!TurretConsoleFocusPolicy.ShouldSendClaim(false, 0.05f, 0.9f), "flow: no claim while the body is still walking in");
            Check.That(TurretConsoleFocusPolicy.ShouldSendClaim(false, 0.12f, 0.2f), "flow: the claim goes out once the body arrived");
            Check.That(!machine.ClaimSent(true, 10.12f).Unfocus, "flow: a sent claim keeps the focus");
            Check.That(!TurretConsoleFocusPolicy.AcceptsAimInput(machine.State, false, false), "flow: no aim while the claim is pending");

            TurretConsoleStep granted = machine.Tick(10.2f, true, true);
            Check.That(granted.StartedOperating, "flow: the view arriving starts operating (seed the aim)");
            Check.That(TurretConsoleFocusPolicy.AcceptsAimInput(machine.State, false, false), "flow: aim and fire are live once operating");

            TurretConsoleStep quit = machine.Quit(11f);
            Check.That(quit.Unfocus && !TurretConsoleFocusPolicy.ShowsRefusalTip(quit.Exit),
                "flow: the player's own quit unfocuses without a refusal tip");

            var refused = new TurretConsoleFocusMachine();
            refused.TryBeginFocus(20f);
            refused.ClaimSent(true, 20.6f);
            TurretConsoleStep refusal = refused.Tick(20.7f, false, false);
            Check.That(refusal.Unfocus && TurretConsoleFocusPolicy.ShowsRefusalTip(refusal.Exit),
                "flow: a refused claim unfocuses and shows the refusal tip");
            Check.That(TurretConsoleFocusPolicy.TriggerInteractable(refused.State, TurretConsoleBlock.None),
                "flow: after a refusal the console can be tried again");
        }

        private static void StaleTriggerResetOnlyWhenNobodyHoldsIt()
        {
            // isLocal, pointsAtTrigger, inSpecialAnimation, controlled, dead
            Check.That(TurretConsoleFocusPolicy.PlayerHoldsTrigger(true, true, true, true, false),
                "holder: the local player in the trigger's animation holds it");
            Check.That(!TurretConsoleFocusPolicy.PlayerHoldsTrigger(true, true, false, true, false),
                "holder: a late UpdateUsedByPlayer echo re-pointing the local player after a quit does not hold it");
            Check.That(TurretConsoleFocusPolicy.PlayerHoldsTrigger(false, true, false, true, false),
                "holder: a remote user holds it before their separate animation RPC lands");
            Check.That(!TurretConsoleFocusPolicy.PlayerHoldsTrigger(false, true, true, false, false),
                "holder: a disconnected remote user (no longer controlled) does not hold it");
            Check.That(!TurretConsoleFocusPolicy.PlayerHoldsTrigger(false, true, true, true, true),
                "holder: a dead remote user does not hold it");
            Check.That(!TurretConsoleFocusPolicy.PlayerHoldsTrigger(false, false, true, true, false)
                    && !TurretConsoleFocusPolicy.PlayerHoldsTrigger(true, false, true, true, false),
                "holder: a player in another trigger's animation does not hold this one");

            Check.That(TurretConsoleFocusPolicy.TriggerLooksStale(TurretConsoleFocusState.Idle, true, false, false),
                "stale: playing with nobody in it and the turret free");
            Check.That(!TurretConsoleFocusPolicy.TriggerLooksStale(TurretConsoleFocusState.Claiming, true, false, false)
                    && !TurretConsoleFocusPolicy.TriggerLooksStale(TurretConsoleFocusState.Operating, true, false, false),
                "stale: never while this peer is focused");
            Check.That(!TurretConsoleFocusPolicy.TriggerLooksStale(TurretConsoleFocusState.Idle, false, false, false),
                "stale: a trigger that is not playing needs no reset");
            Check.That(!TurretConsoleFocusPolicy.TriggerLooksStale(TurretConsoleFocusState.Idle, true, true, false),
                "stale: never while someone holds the trigger");
            Check.That(!TurretConsoleFocusPolicy.TriggerLooksStale(TurretConsoleFocusState.Idle, true, false, true),
                "stale: never while someone holds the turret");

            float since = float.NaN;
            Check.That(!TurretConsoleFocusPolicy.ShouldClearStaleTrigger(true, 10f, ref since), "grace: the first stale sample only starts the timer");
            Check.That(!TurretConsoleFocusPolicy.ShouldClearStaleTrigger(true, 10.5f, ref since), "grace: half the grace is not enough");
            Check.That(!TurretConsoleFocusPolicy.ShouldClearStaleTrigger(false, 10.6f, ref since), "grace: a user turning up stops the timer");
            Check.That(!TurretConsoleFocusPolicy.ShouldClearStaleTrigger(true, 10.7f, ref since), "grace: stale again restarts the timer");
            Check.That(!TurretConsoleFocusPolicy.ShouldClearStaleTrigger(true, 10.7f + TurretConsoleFocusPolicy.StaleTriggerGraceSeconds - 0.01f, ref since),
                "grace: just under the grace from the restart keeps the trigger");
            Check.That(TurretConsoleFocusPolicy.ShouldClearStaleTrigger(true, 10.7f + TurretConsoleFocusPolicy.StaleTriggerGraceSeconds, ref since),
                "grace: stale for the whole grace resets the trigger");
            Check.That(!TurretConsoleFocusPolicy.ShouldClearStaleTrigger(true, 11.8f, ref since),
                "grace: one reset per stale spell; a trigger still stale starts a new grace");
            Check.That(TurretConsoleFocusPolicy.ShouldClearStaleTrigger(true, 11.8f + TurretConsoleFocusPolicy.StaleTriggerGraceSeconds, ref since),
                "grace: and resets again only after another full grace");
        }

        private static void FocusedOperatorSeesNoHoverTip()
        {
            foreach (TurretConsoleFocusState state in new[] { TurretConsoleFocusState.Claiming, TurretConsoleFocusState.Operating })
            {
                Check.That(TurretConsoleFocusPolicy.TriggerHoverHidden(state), "hover: hidden while focused (" + state + ")");
                foreach (TurretConsoleBlock block in Blocks)
                {
                    string tip = TurretConsoleFocusPolicy.DisabledHoverTip(state, block);
                    Check.That(tip != null && tip.Length == 0,
                        "hover: the focused operator's disabled tip is empty, not null, whatever the block (" + state + ", " + block + ")");
                }
            }

            Check.That(!TurretConsoleFocusPolicy.TriggerHoverHidden(TurretConsoleFocusState.Idle), "hover: an idle peer keeps its hover");
            string idleFree = TurretConsoleFocusPolicy.DisabledHoverTip(TurretConsoleFocusState.Idle, TurretConsoleBlock.None);
            Check.That(!string.IsNullOrEmpty(idleFree), "hover: an idle peer with nothing blocking still has a tip");
            Check.Equal("Turret in use", TurretConsoleFocusPolicy.DisabledHoverTip(TurretConsoleFocusState.Idle, TurretConsoleBlock.InUse),
                "hover: every other peer sees 'Turret in use' while someone operates");
            foreach (TurretConsoleBlock block in Blocks)
            {
                Check.Equal(TurretConsoleRules.HoverText(block), TurretConsoleFocusPolicy.DisabledHoverTip(TurretConsoleFocusState.Idle, block),
                    "hover: an idle peer sees the block's own tip (" + block + ")");
            }
        }

        private static void HoverTipReturnsOnEveryExit()
        {
            var exits = new TurretConsoleExit[]
            {
                TurretConsoleExit.Died, TurretConsoleExit.RoundReset, TurretConsoleExit.ShipLeaving,
                TurretConsoleExit.Cancelled, TurretConsoleExit.Despawned,
            };

            for (int start = 0; start < 3; start++)
            {
                TurretConsoleFocusMachine quit = Focused(start, 5f);
                AssertHoverHidden(quit, "focused: " + StartLabel(start));
                quit.Quit(6f);
                AssertHoverRestored(quit, "Quit from " + StartLabel(start));

                foreach (TurretConsoleExit exit in exits)
                {
                    TurretConsoleFocusMachine aborted = Focused(start, 5f);
                    aborted.Abort(exit, 6f);
                    AssertHoverRestored(aborted, exit + " from " + StartLabel(start));
                }
            }

            var unsent = new TurretConsoleFocusMachine();
            unsent.TryBeginFocus(5f);
            AssertHoverHidden(unsent, "focused: before the claim is sent");
            unsent.ClaimSent(false, 5f);
            AssertHoverRestored(unsent, "ClaimFailed");

            TurretConsoleFocusMachine refused = Focused(1, 5f);
            Check.Equal(TurretConsoleExit.Refused, refused.Tick(5.1f, false, false).Exit, "setup: a dropped claim is refused");
            AssertHoverRestored(refused, "Refused");

            TurretConsoleFocusMachine timedOut = Focused(1, 5f);
            Check.Equal(TurretConsoleExit.ClaimTimedOut,
                timedOut.Tick(5f + TurretConsoleRules.ClaimTimeoutSeconds + 0.1f, false, true).Exit,
                "setup: a claim never answered times out");
            AssertHoverRestored(timedOut, "ClaimTimedOut");

            TurretConsoleFocusMachine released = Focused(2, 5f);
            Check.Equal(TurretConsoleExit.HostReleased, released.Tick(6f, false, true).Exit, "setup: a lost view means the host released");
            AssertHoverRestored(released, "HostReleased");
        }

        private static void AssertHoverHidden(TurretConsoleFocusMachine machine, string label)
        {
            Check.That(TurretConsoleFocusPolicy.TriggerHoverHidden(machine.State), "hover hidden " + label);
            Check.Equal(string.Empty, TurretConsoleFocusPolicy.DisabledHoverTip(machine.State, TurretConsoleBlock.None),
                "disabled tip empty " + label);
        }

        private static void AssertHoverRestored(TurretConsoleFocusMachine machine, string label)
        {
            Check.Equal(TurretConsoleFocusState.Idle, machine.State, "the exit leaves the machine idle: " + label);
            Check.That(!TurretConsoleFocusPolicy.TriggerHoverHidden(machine.State), "hover shown again after " + label);
            foreach (TurretConsoleBlock block in Blocks)
            {
                Check.Equal(TurretConsoleRules.HoverText(block), TurretConsoleFocusPolicy.DisabledHoverTip(machine.State, block),
                    "disabled tip is the block's own again after " + label + " (" + block + ")");
            }

            Check.That(TurretConsoleFocusPolicy.TriggerInteractable(machine.State, TurretConsoleBlock.None),
                "free console interactable again after " + label);
        }

        private static void OperateHintNamesTheBoundKey()
        {
            Check.Equal("Operate turret : [F]", TurretConsoleFocusPolicy.OperateHint("[F]"), "hint: the token follows the action");
            Check.Equal("Operate turret : [e]", TurretConsoleFocusPolicy.OperateHint("[e]"), "hint: nothing is upper-cased");
            Check.Equal("Operate turret : [Left Mouse]", TurretConsoleFocusPolicy.OperateHint("[Left Mouse]"), "hint: a named button keeps its label");
            Check.Equal("Operate turret : [unbound]", TurretConsoleFocusPolicy.OperateHint("[unbound]"), "hint: an unbound token is named as it is");
            Check.Equal("Operate turret : [A]", TurretConsoleFocusPolicy.OperateHint("[A]"), "hint: a controller token takes the same composition");
            Check.That(!TurretConsoleFocusPolicy.OperateHint("[F]").Contains("[LMB]"), "hint: vanilla's [LMB] placeholder is never shipped");

            Check.Equal(TurretConsoleRules.OperateLabel, TurretConsoleFocusPolicy.DisabledHoverTip(TurretConsoleFocusState.Idle, TurretConsoleBlock.None),
                "hint: the idle free tip is the key-less label");
        }

        // 0: Claiming before the claim was sent; 1: Claiming after; 2: Operating.
        private static TurretConsoleFocusMachine Focused(int start, float now)
        {
            var machine = new TurretConsoleFocusMachine();
            Check.That(machine.TryBeginFocus(now), "setup: an Idle machine begins focus");
            if (start >= 1)
                Check.That(!machine.ClaimSent(true, now).Unfocus, "setup: a sent claim keeps the focus");
            if (start >= 2)
                Check.That(machine.Tick(now + 0.1f, true, true).StartedOperating, "setup: the view arriving starts operating");
            return machine;
        }

        internal static string StartLabel(int start)
        {
            switch (start)
            {
                case 0: return "Claiming (claim not sent)";
                case 1: return "Claiming (claim sent)";
                default: return "Operating";
            }
        }
    }
}
