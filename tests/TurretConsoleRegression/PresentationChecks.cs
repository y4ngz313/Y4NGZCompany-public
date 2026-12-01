using System;
using System.Collections.Generic;
using System.Globalization;
using Y4NGZCompany.ShipSystems.Turret;

namespace Y4NGZCompany.Tests.TurretConsoleRegression
{
    // #1560 U1 R1-R18 (with R5 in RulesChecks): the console sight's pure layer (state slot, caption,
    // yaw tape, pitch ladder, strokes, text rows, writers). S7a2 R89 and F9 R101: the screen picture's fit and binding.
    // #1760 S10 R1: how the screen reaches the colour buffer.
    // #1760 W13 S7 R1: the extended pitch ladder stays inside the corner brackets.
    // #1760 W14-D R5, R6, R8: the selected gun's tag, the idle card naming both guns, and the tape's yaw stops; U1 R3 (the
    // single turret's caption) retired by W14-D R6, U1 R8 (the tape's wrap at +-180) by W14-D R8: no gun turns that far.
    internal static class PresentationChecks
    {
        internal static readonly (string Id, string Name, Action Body)[] Rows =
        {
            ("1560-U1-R1", "StateSlotTextPerModeAndKey", StateSlotTextPerModeAndKey),
            ("1560-U1-R2", "StateSlotAndLineInk", StateSlotAndLineInk),
            ("1560-U1-R4", "CursorBlinksAtOneHertz", CursorBlinksAtOneHertz),
            ("1560-U1-R6", "YawTapeAtZero", YawTapeAtZero),
            ("1560-U1-R7", "YawTapeSlidesUnderTheCaret", YawTapeSlidesUnderTheCaret),
            ("1560-U1-R9", "YawTapeStaysInItsWindowAndBuffers", YawTapeStaysInItsWindowAndBuffers),
            ("1560-U1-R10", "PitchPointerFollowsAndClamps", PitchPointerFollowsAndClamps),
            ("1560-U1-R11", "ScaleLabelsAreSignedAndWrapped", ScaleLabelsAreSignedAndWrapped),
            ("1560-U1-R12", "SightStrokesStayOnTheGlassWithAnOpenCentre", SightStrokesStayOnTheGlassWithAnOpenCentre),
            ("1560-U1-R13", "TextRowsClearTheStrokes", TextRowsClearTheStrokes),
            ("1560-U1-R14", "FontSizeGivesTheCapHeight", FontSizeGivesTheCapHeight),
            ("1560-U1-R15", "EveryWrittenCharacterIsPrintableAscii", EveryWrittenCharacterIsPrintableAscii),
            ("1560-U1-R16", "WritersAllocateNothing", WritersAllocateNothing),
            ("1560-U1-R17", "BuffersHoldTheLongestOutputs", BuffersHoldTheLongestOutputs),
            ("1560-U1-R18", "AimKeyTracksTenthsOfADegree", AimKeyTracksTenthsOfADegree),
            ("1560-S7a2-R89", "FillScaleCropsWithoutStretching", FillScaleCropsWithoutStretching),
            ("1560-F9-R101", "ScreenBindingShowsViewNotWhiteEmission", ScreenBindingShowsViewNotWhiteEmission),
            ("1760-S10-R1", "ScreenDrawsWithoutDepthEqualOrSceneLighting", ScreenDrawsWithoutDepthEqualOrSceneLighting),
            ("1760-W14D-R9", "ScreenDrawPathSurvivesEveryBindingPath", ScreenDrawPathSurvivesEveryBindingPath),
            ("1760-W13-S7-R1", "PitchLadderClearsCornerBrackets", PitchLadderClearsCornerBrackets),
            ("1760-W14D-R5", "SightTagNamesTheGunPerSide", SightTagNamesTheGunPerSide),
            ("1760-W14D-R6", "IdleCardNamesBothGuns", IdleCardNamesBothGuns),
            ("1760-W14D-R8", "YawTapeEndsAtTheGunsYawStops", YawTapeEndsAtTheGunsYawStops),
        };

        private static readonly TurretConsoleSightMode[] Modes =
        {
            TurretConsoleSightMode.Idle, TurretConsoleSightMode.Operating, TurretConsoleSightMode.InUse, TurretConsoleSightMode.Offline,
        };

        /// <summary>A yaw stop at 180 degrees draws the whole circle: the tape writer's geometry without a gun's stops.</summary>
        private const float NoYawStop = 180f;

        // The vanilla 3270-Regular SDF the sight draws with (TMP point size 90): every glyph advances 48.59375 of its
        // 54 cap line, so one character is 0.9 cap heights wide.
        private const float AdvancePerCap3270 = 48.59375f / 54f;

        /// <summary>Reference pixels a top-row text (the tag, the slot, the caption) of <paramref name="characters"/> spans.</summary>
        private static float TopRowWidth(int characters)
        {
            return characters * TurretConsoleSightLayout.TopCapPixels * AdvancePerCap3270;
        }

        private static string Slot(TurretConsoleSightMode mode, int statusKey)
        {
            var buffer = new char[TurretConsoleScreenText.SlotBufferLength];
            return new string(buffer, 0, TurretConsoleScreenText.WriteSlot(buffer, mode, statusKey));
        }

        private static string Label(int degrees)
        {
            var buffer = new char[TurretConsoleScreenText.LabelBufferLength];
            return new string(buffer, 0, TurretConsoleScreenText.WriteScaleLabel(buffer, degrees));
        }

        private static string Caption(bool cursorVisible)
        {
            var buffer = new char[TurretConsoleScreenText.CaptionBufferLength];
            return new string(buffer, 0, TurretConsoleScreenText.WriteIdleCaption(buffer, cursorVisible));
        }

        private static int Key(TurretConsoleBlock block, float cooldown)
        {
            return TurretConsoleRules.StatusKey(block, cooldown);
        }

        /// <summary>The tape for <paramref name="yaw"/> as (x, major, degrees) triples, left to right, with no yaw stop.</summary>
        private static List<(float X, bool Major, int Degrees)> Tape(float yaw)
        {
            return Tape(yaw, NoYawStop);
        }

        /// <summary>The tape for <paramref name="yaw"/> of a gun whose yaw stops at +-<paramref name="yawLimit"/>.</summary>
        private static List<(float X, bool Major, int Degrees)> Tape(float yaw, float yawLimit)
        {
            var x = new float[TurretConsoleSightLayout.MaxTapeTicks];
            var major = new bool[TurretConsoleSightLayout.MaxTapeTicks];
            var degrees = new int[TurretConsoleSightLayout.MaxTapeTicks];
            int count = TurretConsoleSightLayout.WriteTapeTicks(yaw, yawLimit, x, major, degrees);
            var ticks = new List<(float, bool, int)>();
            for (int i = 0; i < count; i++)
                ticks.Add((x[i], major[i], degrees[i]));
            return ticks;
        }

        private static void CheckMajors(float yaw, (float X, int Degrees, string Label)[] expected)
        {
            var majors = new List<(float X, int Degrees)>();
            foreach ((float x, bool major, int degrees) in Tape(yaw))
            {
                if (major)
                    majors.Add((x, degrees));
            }

            Check.Equal(expected.Length, majors.Count, "yaw tape at " + yaw + ": labelled ticks in the window");
            for (int i = 0; i < expected.Length; i++)
            {
                Check.Near(expected[i].X, majors[i].X, 1e-3f, "yaw tape at " + yaw + ": x of the tick labelled " + expected[i].Label);
                Check.Equal(expected[i].Degrees, majors[i].Degrees, "yaw tape at " + yaw + ": degrees of the tick at x " + expected[i].X);
                Check.Equal(expected[i].Label, Label(majors[i].Degrees), "yaw tape at " + yaw + ": label of the tick at x " + expected[i].X);
            }
        }

        private static void StateSlotTextPerModeAndKey()
        {
            TurretConsoleSightMode operating = TurretConsoleSightMode.Operating;
            Check.Equal("READY", Slot(operating, Key(TurretConsoleBlock.None, 0f)), "slot: ready");
            Check.Equal("COOL 3.1", Slot(operating, Key(TurretConsoleBlock.None, 3.1f)), "slot: 3.1 s of cooldown");
            Check.Equal("COOL 0.1", Slot(operating, Key(TurretConsoleBlock.None, 0.01f)), "slot: a sliver of cooldown shows the first tenth");
            Check.Equal("COOL 99.9", Slot(operating, Key(TurretConsoleBlock.None, 5000f)), "slot: a huge cooldown shows the clamped 99.9");

            // A block seen while operating names the reasons a locally refused shot cannot; the rest are FAULT.
            Check.Equal("NO POWER", Slot(operating, Key(TurretConsoleBlock.NoPower, 0f)), "slot: no power");
            Check.Equal("EMERGENCY", Slot(operating, Key(TurretConsoleBlock.Emergency, 0f)), "slot: emergency protocol");
            Check.Equal("IN ORBIT", Slot(operating, Key(TurretConsoleBlock.InOrbit, 0f)), "slot: ship in orbit");
            Check.Equal("FAULT", Slot(operating, Key(TurretConsoleBlock.Offline, 0f)), "slot: turret offline is FAULT");
            Check.Equal("FAULT", Slot(operating, Key(TurretConsoleBlock.NotInstalled, 0f)), "slot: not installed is FAULT");
            Check.Equal("FAULT", Slot(operating, Key(TurretConsoleBlock.InUse, 0f)), "slot: another operator seen while operating is FAULT");
            Check.Equal("FAULT", Slot(operating, 1000 + 99), "slot: an unclassified block is FAULT");
            Check.Equal("NO POWER", Slot(operating, Key(TurretConsoleBlock.NoPower, 4f)), "slot: a block outranks the cooldown");

            foreach (int key in new[] { 0, 31, 999, 1004 })
            {
                Check.Equal("IN USE", Slot(TurretConsoleSightMode.InUse, key), "slot: another operator shows IN USE whatever the key (" + key + ")");
                Check.Equal("OFFLINE", Slot(TurretConsoleSightMode.Offline, key), "slot: an unavailable free turret shows OFFLINE (" + key + ")");
                Check.Equal(string.Empty, Slot(TurretConsoleSightMode.Idle, key), "slot: the idle card leaves the slot empty (" + key + ")");
            }

            // The writer against straightforward formatting, over every key and every cooldown the console computes.
            foreach (TurretConsoleSightMode mode in Modes)
            {
                for (int key = -3; key <= 1010; key++)
                    Check.Equal(TextOracles.SlotText(mode, key), Slot(mode, key), "slot writer: " + mode + " key " + key);
            }

            for (float cooldown = 0f; cooldown <= 6f; cooldown += 0.013f)
            {
                int key = Key(TurretConsoleBlock.None, cooldown);
                Check.Equal(TextOracles.SlotText(operating, key), Slot(operating, key), "slot writer: cooldown " + cooldown);
            }
        }

        private static void StateSlotAndLineInk()
        {
            TurretConsoleSightMode operating = TurretConsoleSightMode.Operating;
            Check.Equal(TurretConsoleSightInk.Green, TurretConsoleSightLayout.SlotInk(operating, 0), "slot ink: READY is green");
            foreach (int key in new[] { 1, 31, 999 })
                Check.Equal(TurretConsoleSightInk.Amber, TurretConsoleSightLayout.SlotInk(operating, key), "slot ink: a cooldown is amber (" + key + ")");
            foreach (TurretConsoleBlock block in Enum.GetValues(typeof(TurretConsoleBlock)))
            {
                if (block == TurretConsoleBlock.None)
                    continue;
                Check.Equal(TurretConsoleSightInk.Red, TurretConsoleSightLayout.SlotInk(operating, Key(block, 2f)), "slot ink: every block reason is red (" + block + ")");
            }

            foreach (int key in new[] { 0, 31, 1004 })
            {
                Check.Equal(TurretConsoleSightInk.Amber, TurretConsoleSightLayout.SlotInk(TurretConsoleSightMode.InUse, key), "slot ink: IN USE is amber");
                Check.Equal(TurretConsoleSightInk.Red, TurretConsoleSightLayout.SlotInk(TurretConsoleSightMode.Offline, key), "slot ink: OFFLINE is red");
            }

            Check.Equal(TurretConsoleSightInk.Green, TurretConsoleSightLayout.LineInk(operating), "line ink: the live sight is green");
            Check.Equal(TurretConsoleSightInk.Dim, TurretConsoleSightLayout.LineInk(TurretConsoleSightMode.Idle), "line ink: the idle card is dim");
            Check.Equal(TurretConsoleSightInk.Dim, TurretConsoleSightLayout.LineInk(TurretConsoleSightMode.InUse), "line ink: the IN USE card is dim");
            Check.Equal(TurretConsoleSightInk.Dim, TurretConsoleSightLayout.LineInk(TurretConsoleSightMode.Offline), "line ink: the OFFLINE card is dim");

            // D39's palette.
            Check.Equal(0x8CFF9E, TurretConsoleSightLayout.InkRgb(TurretConsoleSightInk.Green), "ink: green phosphor #8CFF9E");
            Check.Equal(0xFFB833, TurretConsoleSightLayout.InkRgb(TurretConsoleSightInk.Amber), "ink: amber #FFB833");
            Check.Equal(0xFF5950, TurretConsoleSightLayout.InkRgb(TurretConsoleSightInk.Red), "ink: red #FF5950");
            Check.Equal(0x050E09, TurretConsoleSightLayout.BackgroundRgb, "ink: near-black ground #050E09");
            int green = TurretConsoleSightLayout.InkRgb(TurretConsoleSightInk.Green);
            int dim = TurretConsoleSightLayout.InkRgb(TurretConsoleSightInk.Dim);
            for (int shift = 0; shift <= 16; shift += 8)
            {
                float ratio = ((dim >> shift) & 0xFF) / (float)((green >> shift) & 0xFF);
                Check.That(ratio >= 0.4f && ratio <= 0.6f, "ink: the card's dim green is about half the green in every channel (" + ratio + ")");
            }
        }

        private static void CursorBlinksAtOneHertz()
        {
            Check.That(TurretConsoleScreenText.CursorVisible(0f), "cursor: shown at 0 s");
            Check.That(TurretConsoleScreenText.CursorVisible(0.49f), "cursor: shown at 0.49 s");
            Check.That(!TurretConsoleScreenText.CursorVisible(0.5f), "cursor: hidden at 0.5 s");
            Check.That(!TurretConsoleScreenText.CursorVisible(0.99f), "cursor: hidden at 0.99 s");
            Check.That(TurretConsoleScreenText.CursorVisible(1f), "cursor: shown again at 1 s");
            Check.That(TurretConsoleScreenText.CursorVisible(1234.25f), "cursor: shown at 1234.25 s");
            Check.That(!TurretConsoleScreenText.CursorVisible(1234.75f), "cursor: hidden at 1234.75 s");

            int shown = 0;
            for (int i = 0; i < 1000; i++)
            {
                float t = i * 0.01f + 0.005f;
                if (TurretConsoleScreenText.CursorVisible(t))
                    shown++;
                Check.Equal(TurretConsoleScreenText.CursorVisible(t), TurretConsoleScreenText.CursorVisible(t + 1f), "cursor: one second period at " + t);
            }

            Check.Equal(500, shown, "cursor: shown for half of every second");
        }

        private static void YawTapeAtZero()
        {
            List<(float X, bool Major, int Degrees)> ticks = Tape(0f);
            Check.Equal(13, ticks.Count, "yaw tape at 0: a tick every 5 degrees across +/-30");
            for (int i = 0; i < ticks.Count; i++)
            {
                Check.Near(-150f + 25f * i, ticks[i].X, 1e-3f, "yaw tape at 0: tick " + i + " x");
                Check.Equal(ticks[i].Degrees % 15 == 0, ticks[i].Major, "yaw tape at 0: every 15 degrees is major (tick " + ticks[i].Degrees + ")");
            }

            CheckMajors(0f, new[]
            {
                (-150f, -30, "-30"), (-75f, -15, "-15"), (0f, 0, "0"), (75f, 15, "+15"), (150f, 30, "+30"),
            });
        }

        private static void YawTapeSlidesUnderTheCaret()
        {
            // Aiming right moves the scale left under the fixed caret: 0 sits 12 degrees (60 px) left.
            CheckMajors(12f, new[]
            {
                (-135f, -15, "-15"), (-60f, 0, "0"), (15f, 15, "+15"), (90f, 30, "+30"),
            });
            List<(float X, bool Major, int Degrees)> ticks = Tape(12f);
            Check.Equal(12, ticks.Count, "yaw tape at +12: ticks from -15 to +40");
            Check.Near(-135f, ticks[0].X, 1e-3f, "yaw tape at +12: first tick is -15");
            Check.Near(140f, ticks[ticks.Count - 1].X, 1e-3f, "yaw tape at +12: last tick is +40");

            CheckMajors(-12f, new[]
            {
                (-90f, -30, "-30"), (-15f, -15, "-15"), (60f, 0, "0"), (135f, 15, "+15"),
            });
        }

        // Every yaw each gun can hold, up to and onto its stops: the window, the spacing, the labels and both pools.
        private static void YawTapeStaysInItsWindowAndBuffers()
        {
            int mostTicks = 0;
            int mostMajors = 0;
            foreach (TurretSide side in new[] { TurretSide.Port, TurretSide.Starboard })
            {
                float limit = TurretWallMount.YawLimitDeg(side);
                int reach = (int)(limit * 10f);
                for (int tenths = -reach; tenths <= reach; tenths++)
                {
                    float yaw = tenths / 10f;
                    string at = "yaw tape " + side + " at " + yaw;
                    List<(float X, bool Major, int Degrees)> ticks = Tape(yaw, limit);
                    bool clearOfTheStops = Math.Abs(yaw) <= limit - TurretConsoleSightLayout.TapeHalfWidth / TurretConsoleSightLayout.TapePixelsPerDegree;
                    if (clearOfTheStops)
                        Check.That(ticks.Count >= 12 && ticks.Count <= TurretConsoleSightLayout.MaxTapeTicks, at + ": 12 or 13 ticks, got " + ticks.Count);
                    else
                        Check.That(ticks.Count >= 7 && ticks.Count <= TurretConsoleSightLayout.MaxTapeTicks, at + ": at least the 30 degrees before the stop, got " + ticks.Count);
                    int majors = 0;
                    for (int i = 0; i < ticks.Count; i++)
                    {
                        (float x, bool major, int degrees) = ticks[i];
                        Check.That(Math.Abs(x) <= TurretConsoleSightLayout.TapeHalfWidth, at + ": tick inside the window (x " + x + ")");
                        if (i > 0)
                            Check.Near(25f, x - ticks[i - 1].X, 1e-3f, at + ": ticks 5 degrees (25 px) apart, left to right");
                        Check.Equal(degrees % 15 == 0, major, at + ": majors are the 15 degree ticks");

                        // The tick really is (degrees - yaw) of the scale from the caret.
                        Check.Near((degrees - yaw) * TurretConsoleSightLayout.TapePixelsPerDegree, x, 0.01f, at + ": the tick for " + degrees + " sits at its offset from the aim");
                        if (major)
                            majors++;
                    }

                    Check.That(majors <= TurretConsoleSightLayout.MaxTapeLabels, at + ": labels fit the label pool");
                    mostTicks = Math.Max(mostTicks, ticks.Count);
                    mostMajors = Math.Max(mostMajors, majors);
                }

                List<(float X, bool Major, int Degrees)> zero = Tape(0f, limit);
                foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    List<(float X, bool Major, int Degrees)> ticks = Tape(bad, limit);
                    Check.Equal(zero.Count, ticks.Count, "yaw tape " + side + ": a non-finite yaw draws the tape at 0 (" + bad + ")");
                    for (int i = 0; i < zero.Count; i++)
                        Check.That(zero[i] == ticks[i], "yaw tape " + side + ": a non-finite yaw draws the tape at 0 (" + bad + ", tick " + i + ")");
                }
            }

            Check.Equal(TurretConsoleSightLayout.MaxTapeTicks, mostTicks, "yaw tape: the tick buffer is exactly the most the window holds");
            Check.Equal(TurretConsoleSightLayout.MaxTapeLabels, mostMajors, "yaw tape: the label pool is exactly the most the window holds");

            // A short buffer is filled, never overrun.
            int written = TurretConsoleSightLayout.WriteTapeTicks(0f, NoYawStop, new float[3], new bool[3], new int[2]);
            Check.Equal(2, written, "yaw tape: writes at most the shortest buffer");
        }

        private static void PitchPointerFollowsAndClamps()
        {
            Check.Near(-73.6f, TurretConsoleSightLayout.LadderY(-46f), 1e-3f, "ladder: the lower stop at -73.6 px");
            Check.Near(0f, TurretConsoleSightLayout.LadderY(0f), 1e-3f, "ladder: level on the reticle row");
            Check.Near(40f, TurretConsoleSightLayout.LadderY(25f), 1e-3f, "ladder: the upper stop at +40 px");
            Check.Near(16f, TurretConsoleSightLayout.LadderY(10f), 1e-3f, "ladder: 1.6 px per degree");
            Check.Near(-56f, TurretConsoleSightLayout.LadderY(-35f), 1e-3f, "ladder: the old lower stop is now inside the range");
            Check.Near(-73.6f, TurretConsoleSightLayout.LadderY(-60f), 1e-3f, "ladder: below the stop clamps to it");
            Check.Near(40f, TurretConsoleSightLayout.LadderY(30f), 1e-3f, "ladder: above the stop clamps to it");
            Check.Near(0f, TurretConsoleSightLayout.LadderY(float.NaN), 0f, "ladder: not-a-number is level");

            var strokes = new TurretConsoleSightRect[TurretConsoleSightLayout.PointerStrokeCount];
            foreach ((float pitch, float y) in new[]
            {
                (-60f, -73.6f), (-46f, -73.6f), (-35f, -56f), (-12.3f, -19.68f),
                (0f, 0f), (25f, 40f), (30f, 40f), (60f, 40f),
            })
            {
                int count = TurretConsoleSightLayout.WritePointerStrokes(strokes, pitch);
                Check.Equal(2, count, "pointers: caret and pitch pointer");
                TurretConsoleSightRect caret = strokes[0];
                Check.Near(0f, (caret.MinX + caret.MaxX) * 0.5f, 1e-4f, "caret: fixed on the centre line");
                Check.Near(2f, caret.MaxX - caret.MinX, 1e-4f, "caret: a 2 px stroke");
                Check.Near(100f, caret.MaxY, 1e-4f, "caret: hangs from the tape baseline");
                Check.Near(90f, caret.MinY, 1e-4f, "caret: 10 px long");

                TurretConsoleSightRect pointer = strokes[1];
                Check.Near(y, (pointer.MinY + pointer.MaxY) * 0.5f, 1e-4f, "pitch pointer: at the ladder y of " + pitch);
                Check.Near(2f, pointer.MaxY - pointer.MinY, 1e-4f, "pitch pointer: a 2 px stroke");
                Check.Near(182f, pointer.MinX, 1e-4f, "pitch pointer: starts at x 182");
                Check.Near(192f, pointer.MaxX, 1e-4f, "pitch pointer: ends at x 192, left of the spine");
            }
        }

        private static void ScaleLabelsAreSignedAndWrapped()
        {
            (int Degrees, string Text)[] cases =
            {
                (0, "0"), (15, "+15"), (-30, "-30"), (20, "+20"), (-10, "-10"), (180, "180"), (-180, "180"),
                (195, "-165"), (-195, "+165"), (345, "-15"), (360, "0"), (-360, "0"), (540, "180"), (-175, "-175"),
            };
            foreach ((int degrees, string text) in cases)
                Check.Equal(text, Label(degrees), "scale label for " + degrees);
            for (int degrees = -1000; degrees <= 1000; degrees++)
                Check.Equal(TextOracles.ScaleLabel(degrees), Label(degrees), "scale label writer for " + degrees);
        }

        private static List<TurretConsoleSightRect> CardStrokes()
        {
            var buffer = new TurretConsoleSightRect[TurretConsoleSightLayout.CardStrokeCount];
            int count = TurretConsoleSightLayout.WriteCardStrokes(buffer);
            Check.Equal(23, count, "card: every stroke written");
            return new List<TurretConsoleSightRect>(buffer);
        }

        private static bool Contains(TurretConsoleSightRect r, float x, float y)
        {
            return x >= r.MinX - 1e-4f && x <= r.MaxX + 1e-4f && y >= r.MinY - 1e-4f && y <= r.MaxY + 1e-4f;
        }

        private static void CheckOnGlass(TurretConsoleSightRect r, string what)
        {
            Check.That(r.MaxX > r.MinX && r.MaxY > r.MinY, what + ": has area");
            Check.That(r.MinX >= -TurretConsoleSightLayout.VisibleHalfWidth && r.MaxX <= TurretConsoleSightLayout.VisibleHalfWidth
                && r.MinY >= -TurretConsoleSightLayout.VisibleHalfHeight && r.MaxY <= TurretConsoleSightLayout.VisibleHalfHeight,
                what + ": inside the visible glass (" + r.MinX + ".." + r.MaxX + ", " + r.MinY + ".." + r.MaxY + ")");
        }

        private static void SightStrokesStayOnTheGlassWithAnOpenCentre()
        {
            Check.Near(256f, TurretConsoleSightLayout.VisibleHalfWidth, 1e-3f, "glass: 512 px across");
            Check.Near(174.08f, TurretConsoleSightLayout.VisibleHalfHeight, 1e-2f, "glass: 0.34 m is 348 px of the width-filled feed");

            List<TurretConsoleSightRect> card = CardStrokes();
            float gap = TurretConsoleSightLayout.ReticleGap;
            foreach (TurretConsoleSightRect r in card)
            {
                CheckOnGlass(r, "card stroke");
                bool coversCentre = r.MaxX > -gap && r.MinX < gap && r.MaxY > -gap && r.MinY < gap;
                Check.That(!coversCentre, "card: the reticle's centre stays open (stroke " + r.MinX + ".." + r.MaxX + ", " + r.MinY + ".." + r.MaxY + ")");
            }

            // The four reticle arms reach the gap's edge from each side, 2 px thick.
            foreach ((float x, float y) in new[] { (-gap, 0f), (gap, 0f), (0f, gap), (0f, -gap) })
            {
                bool found = false;
                foreach (TurretConsoleSightRect r in card)
                {
                    if (Contains(r, x, y) && Math.Min(r.MaxX - r.MinX, r.MaxY - r.MinY) == TurretConsoleSightLayout.AimStrokePixels)
                        found = true;
                }

                Check.That(found, "reticle: a 2 px arm starts at the open centre's edge (" + x + ", " + y + ")");
            }

            // Each corner has a horizontal and a vertical hairline from the corner point inward.
            foreach ((float sx, float sy) in new[] { (-1f, -1f), (1f, -1f), (-1f, 1f), (1f, 1f) })
            {
                float cx = sx * TurretConsoleSightLayout.CornerX;
                float cy = sy * TurretConsoleSightLayout.CornerY;
                bool horizontal = false;
                bool vertical = false;
                foreach (TurretConsoleSightRect r in card)
                {
                    if (!Contains(r, cx, cy))
                        continue;
                    if (Contains(r, cx - sx * TurretConsoleSightLayout.CornerArmX, cy) && r.MaxY - r.MinY == 1f)
                        horizontal = true;
                    if (Contains(r, cx, cy - sy * TurretConsoleSightLayout.CornerArmY) && r.MaxX - r.MinX == 1f)
                        vertical = true;
                    Check.That(!Contains(r, cx + sx * 2f, cy) && !Contains(r, cx, cy + sy * 2f), "corner (" + cx + ", " + cy + "): arms point inward only");
                }

                Check.That(horizontal && vertical, "corner (" + cx + ", " + cy + "): a horizontal and a vertical arm");
            }

            // Ladder marks every 10 degrees from -40 to +20 on the spine's left; the zero mark is longer.
            (int Degrees, float Y)[] ladderMarks =
            {
                (-40, -64f), (-30, -48f), (-20, -32f),
                (-10, -16f), (0, 0f), (10, 16f), (20, 32f),
            };
            for (int i = 0; i < ladderMarks.Length; i++)
            {
                (int degrees, float y) = ladderMarks[i];
                Check.Equal(degrees, TurretConsoleSightLayout.LadderMarkDegrees(i), "ladder: degrees for mark " + i);
                float length = degrees == 0 ? 10f : 6f;
                bool found = false;
                foreach (TurretConsoleSightRect r in card)
                {
                    if (Contains(r, TurretConsoleSightLayout.LadderX - length, y) && Contains(r, TurretConsoleSightLayout.LadderX, y)
                        && !Contains(r, TurretConsoleSightLayout.LadderX - length - 1f, y))
                        found = true;
                }

                Check.That(found, "ladder: a " + length + " px mark at " + degrees + " degrees");
            }

            // The tape and the pointers stay on the glass at every aim, the limits included.
            foreach (float yaw in new[] { -180f, -12f, 0f, 37.5f, 180f })
            {
                foreach ((float x, bool major, int _) in Tape(yaw))
                    CheckOnGlass(TurretConsoleSightLayout.TapeTickStroke(x, major), "tape tick at yaw " + yaw);
            }

            var pointers = new TurretConsoleSightRect[TurretConsoleSightLayout.PointerStrokeCount];
            foreach (float pitch in new[] { -90f, -46f, -35f, 0f, 25f, 90f })
            {
                int count = TurretConsoleSightLayout.WritePointerStrokes(pointers, pitch);
                for (int i = 0; i < count; i++)
                    CheckOnGlass(pointers[i], "pointer at pitch " + pitch);
            }

            TurretConsoleSightRect minor = TurretConsoleSightLayout.TapeTickStroke(10f, false);
            TurretConsoleSightRect majorTick = TurretConsoleSightLayout.TapeTickStroke(10f, true);
            Check.Near(4f, minor.MaxY - minor.MinY, 1e-4f, "tape: a minor tick rises 4 px");
            Check.Near(8f, majorTick.MaxY - majorTick.MinY, 1e-4f, "tape: a major tick rises 8 px");
            Check.Near(TurretConsoleSightLayout.TapeY, minor.MinY, 1e-4f, "tape: ticks stand on the baseline");
        }

        private static void PitchLadderClearsCornerBrackets()
        {
            int spines = 0;
            int marks = 0;
            foreach (TurretConsoleSightRect r in CardStrokes())
            {
                float width = r.MaxX - r.MinX;
                bool spine = width == 1f && (r.MinX + r.MaxX) * 0.5f == 200f;
                bool mark = r.MaxX == 200f && (width == 6f || width == 10f);
                if (!spine && !mark)
                    continue;

                Check.That(r.MinY > -88f && r.MaxY < 88f,
                    "ladder: the spine and every mark stay strictly inside the corner arms at +/-88 px");
                if (spine)
                {
                    Check.Near(-73.6f, r.MinY, 1e-3f, "ladder: the spine starts at the -46 degree floor");
                    Check.Near(40f, r.MaxY, 1e-3f, "ladder: the spine ends at the +25 degree ceiling");
                    spines++;
                }
                else
                {
                    marks++;
                }
            }

            Check.Equal(1, spines, "ladder: one spine clears the corner brackets");
            Check.Equal(7, marks, "ladder: all seven marks clear the corner brackets");
        }

        private static void TextRowsClearTheStrokes()
        {
            float topCapHalf = TurretConsoleSightLayout.TopCapPixels * 0.5f;
            float labelCapHalf = TurretConsoleSightLayout.LabelCapPixels * 0.5f;
            float highest = float.MinValue;
            float lowest = float.MaxValue;
            foreach (TurretConsoleSightRect r in CardStrokes())
            {
                highest = Math.Max(highest, r.MaxY);
                lowest = Math.Min(lowest, r.MinY);
            }

            float tickTop = TurretConsoleSightLayout.TapeTickStroke(0f, true).MaxY;
            highest = Math.Max(highest, tickTop);
            float labelBottom = TurretConsoleSightLayout.TapeLabelY - labelCapHalf;
            float labelTop = TurretConsoleSightLayout.TapeLabelY + labelCapHalf;
            float topRowBottom = TurretConsoleSightLayout.TopRowY - topCapHalf;
            Check.That(labelBottom > tickTop, "text rows: tape labels clear the major ticks (" + labelBottom + " over " + tickTop + ")");
            Check.That(topRowBottom > labelTop, "text rows: the gun tag and the slot clear the tape labels (" + topRowBottom + " over " + labelTop + ")");
            Check.That(topRowBottom > highest, "text rows: the top row clears every stroke");
            Check.That(TurretConsoleSightLayout.TopRowY + topCapHalf < TurretConsoleSightLayout.VisibleHalfHeight, "text rows: the top row is on the glass");
            float captionTop = TurretConsoleSightLayout.CaptionRowY + topCapHalf;
            Check.That(captionTop < lowest, "text rows: the idle caption clears every stroke (" + captionTop + " under " + lowest + ")");
            Check.That(TurretConsoleSightLayout.CaptionRowY - topCapHalf > -TurretConsoleSightLayout.VisibleHalfHeight, "text rows: the caption is on the glass");
            Check.That(TurretConsoleSightLayout.LadderLabelRightX < TurretConsoleSightLayout.PointerLeftX, "text rows: ladder labels end left of the pitch pointer");
            Check.That(TurretConsoleSightLayout.TextEdgeX < TurretConsoleSightLayout.VisibleHalfWidth, "text rows: text edges are on the glass");
        }

        private static void FontSizeGivesTheCapHeight()
        {
            // A 3270-like face: caps 0.6 em; TMP draws capLine * fontSize / pointSize * faceScale * 0.1.
            foreach ((float capLine, float pointSize, float faceScale) in new[] { (54f, 90f, 1f), (54f, 90f, 1.25f), (35f, 50f, 1f) })
            {
                foreach (float cap in new[] { TurretConsoleSightLayout.TopCapPixels, TurretConsoleSightLayout.LabelCapPixels })
                {
                    float size = TurretConsoleSightLayout.FontSizeForCap(cap, capLine, pointSize, faceScale);
                    float drawn = capLine * size / pointSize * faceScale * TurretConsoleSightLayout.TmpWorldEmPerFontSize;
                    Check.Near(cap, drawn, 1e-3f, "font size: caps " + cap + " px tall for cap line " + capLine + "/" + pointSize + " x " + faceScale);
                }
            }

            float fallback = TurretConsoleSightLayout.FontSizeForCap(11f, 0f, 90f, 1f);
            Check.Near(11f, fallback * TurretConsoleSightLayout.CapRatio3270 * TurretConsoleSightLayout.TmpWorldEmPerFontSize, 1e-3f,
                "font size: a face with no cap line uses the 3270 ratio");
            Check.Near(fallback, TurretConsoleSightLayout.FontSizeForCap(11f, 54f, 0f, 1f), 1e-3f, "font size: a bad point size uses the 3270 ratio");
        }

        private static void CheckPrintable(string text, string what)
        {
            for (int i = 0; i < text.Length; i++)
                Check.That(text[i] >= ' ' && text[i] <= '~', what + ": '" + text + "' has a character outside printable ASCII (0x" + ((int)text[i]).ToString("X", CultureInfo.InvariantCulture) + ")");
        }

        private static void EveryWrittenCharacterIsPrintableAscii()
        {
            // The 3270 face covers printable ASCII; nothing the sight writes may need another glyph.
            foreach (TurretConsoleSightMode mode in Modes)
            {
                for (int key = -3; key <= 1300; key++)
                    CheckPrintable(Slot(mode, key), "slot " + mode + " " + key);
                CheckPrintable(Slot(mode, int.MaxValue), "slot " + mode + " max key");
                CheckPrintable(Slot(mode, int.MinValue), "slot " + mode + " min key");
            }

            foreach (TurretConsoleBlock block in Enum.GetValues(typeof(TurretConsoleBlock)))
                CheckPrintable(TurretConsoleScreenText.SlotBlockText(block), "block word " + block);
            for (int degrees = -400; degrees <= 400; degrees++)
                CheckPrintable(Label(degrees), "label " + degrees);
            CheckPrintable(Label(int.MaxValue), "label max");
            CheckPrintable(Label(int.MinValue), "label min");
            for (int tenths = -1800; tenths <= 1800; tenths += 7)
            {
                foreach ((float _, bool _, int degrees) in Tape(tenths / 10f))
                    CheckPrintable(Label(degrees), "tape label at yaw " + tenths / 10f);
            }

            CheckPrintable(Caption(true), "idle caption");
            CheckPrintable(Caption(false), "idle caption without the cursor");
            foreach (TurretSide side in new[] { TurretSide.Port, TurretSide.Starboard })
                CheckPrintable(TurretSides.Tag(side), "gun tag " + side);
        }

        private static void WritersAllocateNothing()
        {
            var slot = new char[TurretConsoleScreenText.SlotBufferLength];
            var label = new char[TurretConsoleScreenText.LabelBufferLength];
            var caption = new char[TurretConsoleScreenText.CaptionBufferLength];
            var x = new float[TurretConsoleSightLayout.MaxTapeTicks];
            var major = new bool[TurretConsoleSightLayout.MaxTapeTicks];
            var degrees = new int[TurretConsoleSightLayout.MaxTapeTicks];
            var card = new TurretConsoleSightRect[TurretConsoleSightLayout.CardStrokeCount];
            var pointers = new TurretConsoleSightRect[TurretConsoleSightLayout.PointerStrokeCount];
            long sink = 0;

            // Warm up so JIT and static initialisation do not count.
            for (int i = 0; i < 50; i++)
                sink += RunWriters(i, slot, label, caption, x, major, degrees, card, pointers);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 4000; i++)
                sink += RunWriters(i, slot, label, caption, x, major, degrees, card, pointers);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Check.That(sink > 0, "writers must produce output");
            Check.Equal(0L, allocated, "the sight writers must allocate nothing per call (they run on the console's per-frame path)");
        }

        private static long RunWriters(
            int i, char[] slot, char[] label, char[] caption, float[] x, bool[] major, int[] degrees,
            TurretConsoleSightRect[] card, TurretConsoleSightRect[] pointers)
        {
            TurretConsoleSightMode mode = (TurretConsoleSightMode)(i % 4);
            int key = i % 1007;
            float yaw = i % 3601 / 10f - 180f;
            float pitch = i % 701 / 10f - 40f;
            long sum = TurretConsoleScreenText.WriteSlot(slot, mode, key);
            sum += TurretConsoleScreenText.WriteScaleLabel(label, i - 2000);
            sum += TurretConsoleScreenText.WriteIdleCaption(caption, TurretConsoleScreenText.CursorVisible(i * 0.013f));
            sum += TurretConsoleSightLayout.WriteTapeTicks(yaw, TurretWallMount.YawLimitDeg((TurretSide)(i % 2)), x, major, degrees);
            sum += TurretConsoleSightLayout.WritePointerStrokes(pointers, pitch);
            sum += TurretConsoleSightLayout.WriteCardStrokes(card);
            sum += TurretConsoleSightLayout.AimTenths(yaw) + (int)TurretConsoleSightLayout.LadderY(pitch);
            sum += (int)TurretConsoleSightLayout.SlotInk(mode, key) + (int)TurretConsoleSightLayout.LineInk(mode);
            sum += (int)TurretConsoleSightLayout.FontSizeForCap(11f, 54f, 90f, 1f);
            return sum;
        }

        private static void BuffersHoldTheLongestOutputs()
        {
            int longestSlot = 0;
            foreach (TurretConsoleSightMode mode in Modes)
            {
                for (int key = -3; key <= 1300; key++)
                    longestSlot = Math.Max(longestSlot, TextOracles.SlotText(mode, key).Length);
            }

            foreach (TurretConsoleBlock block in Enum.GetValues(typeof(TurretConsoleBlock)))
                longestSlot = Math.Max(longestSlot, TurretConsoleScreenText.SlotBlockText(block).Length);
            Check.That(longestSlot <= TurretConsoleScreenText.SlotBufferLength, "slot buffer: must hold the longest slot (" + longestSlot + ")");

            int longestLabel = 0;
            for (int degrees = -1000; degrees <= 1000; degrees++)
                longestLabel = Math.Max(longestLabel, TextOracles.ScaleLabel(degrees).Length);
            longestLabel = Math.Max(longestLabel, TextOracles.ScaleLabel(int.MinValue).Length);
            Check.That(longestLabel <= TurretConsoleScreenText.LabelBufferLength, "label buffer: must hold the longest label (" + longestLabel + ")");

            var wide = new char[64];
            Check.That(TurretConsoleScreenText.WriteIdleCaption(wide, true) <= TurretConsoleScreenText.CaptionBufferLength,
                "caption buffer: must hold the caption with its cursor");

            // Too-small buffers are truncated, never overrun.
            var tiny = new char[3];
            Check.That(TurretConsoleScreenText.WriteSlot(tiny, TurretConsoleSightMode.Operating, 1005) <= tiny.Length, "slot writer: a too-small buffer is truncated");
            Check.That(TurretConsoleScreenText.WriteSlot(tiny, TurretConsoleSightMode.Operating, 999) <= tiny.Length, "slot writer: a too-small buffer is truncated (cooldown)");
            Check.That(TurretConsoleScreenText.WriteScaleLabel(new char[1], -175) <= 1, "label writer: a too-small buffer is truncated");
            Check.That(TurretConsoleScreenText.WriteIdleCaption(tiny, true) <= tiny.Length, "caption writer: a too-small buffer is truncated");
            Check.Equal(5, TurretConsoleSightLayout.WriteCardStrokes(new TurretConsoleSightRect[5]), "card writer: a too-small buffer is filled, never overrun");
            Check.Equal(1, TurretConsoleSightLayout.WritePointerStrokes(new TurretConsoleSightRect[1], 0f), "pointer writer: a too-small buffer is filled, never overrun");
        }

        private static void AimKeyTracksTenthsOfADegree()
        {
            // The tape and pointer rebuild only when this key changes: one key per shown tenth of a degree.
            var keys = new HashSet<int>();
            for (int tenths = -1800; tenths <= 1800; tenths++)
            {
                int key = TurretConsoleSightLayout.AimTenths(tenths / 10f);
                Check.Equal(tenths, key, "aim key: " + tenths / 10f + " degrees");
                keys.Add(key);
            }

            Check.Equal(3601, keys.Count, "aim key: distinct for every tenth of a degree in range");
            Check.Equal(TurretConsoleSightLayout.AimTenths(12.3f), TurretConsoleSightLayout.AimTenths(12.34f), "aim key: a sub-tenth move keeps the key");
            Check.That(TurretConsoleSightLayout.AimTenths(12.3f) != TurretConsoleSightLayout.AimTenths(12.36f), "aim key: a move that rounds to the next tenth changes it");
            Check.Equal(0, TurretConsoleSightLayout.AimTenths(float.NaN), "aim key: not-a-number reads as 0");
            Check.Equal(0, TurretConsoleSightLayout.AimTenths(float.PositiveInfinity), "aim key: infinity reads as 0");
            Check.Equal(0, TurretConsoleSightLayout.AimTenths(3e9f), "aim key: an absurd value cannot overflow");
        }

        private static void FillScaleCropsWithoutStretching()
        {
            float screen = TurretConsoleScreenText.ScreenWidthMetres / TurretConsoleScreenText.ScreenHeightMetres;
            float sx, sy, ox, oy;

            // The turret view (512x384, 1.333) is narrower than the screen (1.47): full width, vertical crop, centred.
            TurretConsoleScreenText.FillScale(512f / 384f, screen, out sx, out sy, out ox, out oy);
            Check.Near(1f, sx, 1e-5f, "fit: a narrower texture keeps the full width");
            Check.Near((512f / 384f) / screen, sy, 1e-5f, "fit: a narrower texture crops the height by the aspect ratio");
            Check.Near(0f, ox, 1e-5f, "fit: no horizontal offset when the width is kept");
            Check.Near(0.5f, oy + sy * 0.5f, 1e-5f, "fit: the vertical crop is centred");
            Check.Near(screen, (512f / 384f) / sy, 1e-4f, "fit: the visible texture region has exactly the screen aspect, so nothing is stretched");

            // A wider texture crops the sides instead.
            TurretConsoleScreenText.FillScale(2f, screen, out sx, out sy, out ox, out oy);
            Check.Near(1f, sy, 1e-5f, "fit: a wider texture keeps the full height");
            Check.Near(screen / 2f, sx, 1e-5f, "fit: a wider texture crops the width by the aspect ratio");
            Check.Near(0.5f, ox + sx * 0.5f, 1e-5f, "fit: the horizontal crop is centred");

            TurretConsoleScreenText.FillScale(0f, screen, out sx, out sy, out ox, out oy);
            Check.That(sx == 1f && sy == 1f && ox == 0f && oy == 0f, "fit: a degenerate aspect leaves the UVs untouched");
        }

        // #1560 F9 R101: the bundled Lit screen lit flat white because 1.05 white emission (and a stripped
        // _EMISSIVE_COLOR_MAP variant) covered the picture. The picture now goes to every texture property the
        // material has, emission stays black and off, and a missing view shows the card.
        private static void ScreenBindingShowsViewNotWhiteEmission()
        {
            // The bundled TurretConsole_Screen: HDRP/Lit with the emissive map declared.
            var lit = new FakeScreenMaterial(
                "_BaseColor", "_BaseColorMap", "_EmissiveColorMap", "_EmissiveColor", "_EmissiveColorLDR", "_MainTex", "_SurfaceType");
            Check.Equal(TurretConsoleScreenShader.LitClone, TurretConsoleScreenBinding.ChooseShader(false), "shader: without HDRP/Unlit the authored Lit material is cloned");
            TurretConsoleScreenBinding.ApplyRecipe(lit, TurretConsoleScreenShader.LitClone);
            int litSet = TurretConsoleScreenBinding.BindTextureMaps(lit);
            Check.That(lit.TextureMaps.Contains("_BaseColorMap"), "Lit screen: the picture must go to _BaseColorMap, the map HDRP/Lit always samples");
            Check.That(lit.TextureMaps.Contains("_MainTex"), "Lit screen: the picture must go to every candidate the material has (_MainTex)");
            Check.That(!lit.TextureMaps.Contains("_EmissiveColorMap"), "Lit screen: the emissive map must stay unbound (its variant is stripped from the bundle)");
            Check.Equal(2, lit.TextureMaps.Count, "Lit screen: exactly the present candidates are bound");
            Check.Equal(2, CountBits(litSet), "Lit screen: the returned set mask names the bound candidates");
            CheckEmissionOff(lit, "Lit screen");
            Check.Equal(1f, lit.Colors["_BaseColor"].R, "Lit screen: the authored dark green base colour must not tint the picture");

            // HDRP/Unlit from the game: the Unlit colour map is the display.
            var unlit = new FakeScreenMaterial(
                "_UnlitColor", "_UnlitColorMap", "_MainTex", "_BaseColor", "_EmissiveColor", "_EmissiveColorLDR",
                "_SurfaceType", "_BlendMode", "_ZWrite", "_TransparentZWrite", "_AlphaCutoffEnable", "_DoubleSidedEnable", "_CullMode");
            Check.Equal(TurretConsoleScreenShader.Unlit, TurretConsoleScreenBinding.ChooseShader(true), "shader: HDRP/Unlit is preferred whenever the game provides it");
            TurretConsoleScreenBinding.ApplyRecipe(unlit, TurretConsoleScreenShader.Unlit);
            int unlitSet = TurretConsoleScreenBinding.BindTextureMaps(unlit);
            Check.That(unlit.TextureMaps.Contains("_UnlitColorMap"), "Unlit screen: the picture must go to _UnlitColorMap, the map HDRP/Unlit samples");
            Check.That(unlit.TextureMaps.Contains("_MainTex"), "Unlit screen: the picture must go to every candidate the material has (_MainTex)");
            Check.Equal(2, CountBits(unlitSet), "Unlit screen: the returned set mask names the bound candidates");
            CheckEmissionOff(unlit, "Unlit screen");
            Check.Equal(1f, unlit.Colors["_UnlitColor"].R, "Unlit screen: the unlit colour is white so the picture is not tinted");
            Check.Equal(0f, unlit.Floats["_SurfaceType"], "Unlit screen: opaque surface");
            Check.Equal(1f, unlit.Floats["_DoubleSidedEnable"], "Unlit screen: double sided");
            Check.That(unlit.Keywords["_DOUBLESIDED_ON"], "Unlit screen: _DOUBLESIDED_ON enabled");
            Check.That(!unlit.Keywords["_SURFACE_TYPE_TRANSPARENT"], "Unlit screen: not transparent");

            // Every candidate present: every one is bound, in the list's order.
            var every = new FakeScreenMaterial(TurretConsoleScreenBinding.TextureProperties);
            int everySet = TurretConsoleScreenBinding.BindTextureMaps(every);
            Check.Equal(TurretConsoleScreenBinding.TextureProperties.Length, every.TextureMaps.Count, "every present candidate property receives the picture");
            Check.Equal((1 << TurretConsoleScreenBinding.TextureProperties.Length) - 1, everySet, "the set mask covers every candidate");
            Check.Equal(0, TurretConsoleScreenBinding.BindTextureMaps(new FakeScreenMaterial("_Other")), "a material with no candidate property binds nothing");

            // A view that is missing or not created shows the card, never an empty material.
            Check.Equal(TurretConsoleScreenSource.View, TurretConsoleScreenBinding.ResolveScreenSource(true, true), "source: a created view is shown");
            Check.Equal(TurretConsoleScreenSource.Card, TurretConsoleScreenBinding.ResolveScreenSource(true, false), "source: a view that is not created shows the card");
            Check.Equal(TurretConsoleScreenSource.Card, TurretConsoleScreenBinding.ResolveScreenSource(false, false), "source: no view shows the card");
            Check.Equal(TurretConsoleScreenSource.Card, TurretConsoleScreenBinding.ResolveScreenSource(false, true), "source: no view shows the card even if a stale flag says created");
        }

        // #1760 S10 R1: Lawson's glass showed a near-black (black plus ship fog) staircase whose steps fall on the
        // glass mesh's rows. HDRP validates an opaque Unlit material to draw colour only where the depth equals
        // what its prepass (or motion vector pass) wrote. The glass and sight skip both depth writers and test
        // LessEqual; every screen renderer drops the bundle's shadow, per-object motion and probe flags.
        private static void ScreenDrawsWithoutDepthEqualOrSceneLighting()
        {
            // HDRP/Unlit as HDMaterial.ValidateMaterial leaves it: colour pass ZTest Equal (3), passes untouched.
            var unlit = new FakeScreenMaterial("_ZTestDepthEqualForOpaque");
            unlit.Floats["_ZTestDepthEqualForOpaque"] = 3f;
            TurretConsoleScreenBinding.ApplyDrawPath(unlit);
            Check.Equal(4f, unlit.Floats["_ZTestDepthEqualForOpaque"], "Unlit screen: the colour pass must test LessEqual (4), not Equal against its own prepass");
            Check.That(unlit.Passes.TryGetValue("DepthForwardOnly", out bool prepass) && !prepass, "Unlit screen: HDRP's DepthForwardOnly prepass must be off");
            Check.That(unlit.Passes.TryGetValue("MotionVectors", out bool motion) && !motion, "Unlit screen: the MotionVectors pass must be off (it writes depth for moved objects)");

            // The bundle's Screen renderer (offline read of y4ngz-turret-console.bundle): shadows on, receives,
            // per-object motion vectors, light and reflection probes.
            var renderer = new FakeScreenRenderer { CastShadows = true, ReceiveShadows = true, PerObjectMotion = true, LightProbes = true, ReflectionProbes = true };
            TurretConsoleScreenBinding.ApplyRendererRecipe(renderer);
            Check.That(!renderer.CastShadows, "screen renderer: casts no shadow");
            Check.That(!renderer.ReceiveShadows, "screen renderer: receives no shadow");
            Check.That(!renderer.PerObjectMotion, "screen renderer: camera motion only, so no motion vector pass writes its depth");
            Check.That(!renderer.LightProbes && !renderer.ReflectionProbes, "screen renderer: samples no light or reflection probe");
        }

        // #1760 W14-D R9: guards the draw path (no depth prepass or motion vector pass, LessEqual test) on every
        // path that builds or rebinds the glass; the symptom Lawson observed was a duplicate console (see
        // docs/SHIP_TURRET.md). The override must hold on the
        // Unlit material, the Lit clone fallback, and after HDRP's validation (which resets it) on each of them.
        private static void ScreenDrawPathSurvivesEveryBindingPath()
        {
            foreach (TurretConsoleScreenShader shader in new[] { TurretConsoleScreenShader.Unlit, TurretConsoleScreenShader.LitClone })
            {
                string path = shader + " path";
                var material = new FakeScreenMaterial(
                    "_ZTestDepthEqualForOpaque", "_BaseColor", "_UnlitColor", "_EmissiveColor", "_EmissiveColorLDR", "_SurfaceType");

                TurretConsoleScreenBinding.ApplySurface(material, shader);
                Check.Equal(1, material.ValidateCalls, path + ": HDRP's validation runs as part of building the material");
                CheckDrawPath(material, path + " after validate");

                // A later validation (any other caller) resets HDRP's depth-equal colour pass; ApplyDrawPath restores it.
                material.Validate();
                Check.Equal(3f, material.Floats["_ZTestDepthEqualForOpaque"], path + ": the validation really resets the depth test (the fake mirrors HDRP)");
                TurretConsoleScreenBinding.ApplyDrawPath(material);
                CheckDrawPath(material, path + " after a later validation resets the state and ApplyDrawPath restores it");

                // Building the same material again (a rebuilt console) ends in the same state.
                TurretConsoleScreenBinding.ApplySurface(material, shader);
                CheckDrawPath(material, path + " built twice");
            }

            // A material without HDRP's depth-test property still gets both depth writers off and gains no property.
            var bare = new FakeScreenMaterial("_BaseColor");
            TurretConsoleScreenBinding.ApplySurface(bare, TurretConsoleScreenShader.LitClone);
            Check.That(bare.Passes.TryGetValue("DepthForwardOnly", out bool prepass) && !prepass, "material without the depth-test property: prepass off");
            Check.That(bare.Passes.TryGetValue("MotionVectors", out bool motion) && !motion, "material without the depth-test property: motion pass off");
            Check.That(!bare.Floats.ContainsKey("_ZTestDepthEqualForOpaque"), "material without the depth-test property: none is invented");
        }

        private static void CheckDrawPath(FakeScreenMaterial material, string what)
        {
            Check.Equal(4f, material.Floats["_ZTestDepthEqualForOpaque"], what + ": the colour pass tests LessEqual (4)");
            Check.That(material.Passes.TryGetValue("DepthForwardOnly", out bool prepass) && !prepass, what + ": the depth prepass is off");
            Check.That(material.Passes.TryGetValue("MotionVectors", out bool motion) && !motion, what + ": the motion vector pass is off");
        }

        private static void CheckEmissionOff(FakeScreenMaterial material, string what)
        {
            foreach (string property in new[] { "_EmissiveColor", "_EmissiveColorLDR" })
            {
                (float r, float g, float b) = material.Colors[property];
                Check.That(r == 0f && g == 0f && b == 0f, what + ": " + property + " must be black (white emission drowned the picture), got " + r + "," + g + "," + b);
            }

            Check.That(material.Keywords.TryGetValue(TurretConsoleScreenBinding.EmissiveColorMapKeyword, out bool map) && !map, what + ": _EMISSIVE_COLOR_MAP must be explicitly off");
            Check.That(material.Keywords.TryGetValue(TurretConsoleScreenBinding.EmissionKeyword, out bool emission) && !emission, what + ": _EMISSION must be explicitly off");
            foreach (KeyValuePair<string, bool> keyword in material.Keywords)
                Check.That(!keyword.Value || (keyword.Key != TurretConsoleScreenBinding.EmissiveColorMapKeyword && keyword.Key != TurretConsoleScreenBinding.EmissionKeyword), what + ": " + keyword.Key + " must never be enabled");
        }

        private static int CountBits(int mask)
        {
            int count = 0;
            for (; mask != 0; mask &= mask - 1)
                count++;
            return count;
        }

        // #1760 W14-D R5: the sight's top-left tag names the gun on the glass, one tag per gun, and leaves at least a
        // character of space before the widest state slot on the top row.
        private static void SightTagNamesTheGunPerSide()
        {
            Check.Equal("T01 PORT", TurretSides.Tag(TurretSide.Port), "tag: the port gun");
            Check.Equal("T02 STBD", TurretSides.Tag(TurretSide.Starboard), "tag: the starboard gun");

            float slotLeft = TurretConsoleSightLayout.TextEdgeX - TopRowWidth(TurretConsoleScreenText.SlotBufferLength);
            foreach (TurretSide side in new[] { TurretSide.Port, TurretSide.Starboard })
            {
                string tag = TurretSides.Tag(side);
                float tagRight = -TurretConsoleSightLayout.TextEdgeX + TopRowWidth(tag.Length);
                Check.That(tagRight + TopRowWidth(1) <= slotLeft,
                    "tag: " + tag + " ends a character clear of the widest slot (" + tagRight + " against " + slotLeft + ")");
            }
        }

        // #1760 W14-D R6: the idle card names both guns, then the state, and the blink adds only the cursor. The caption
        // with its cursor fills its buffer exactly and ends inside the right text edge.
        private static void IdleCardNamesBothGuns()
        {
            Check.Equal("T01 PORT  T02 STBD  NO OPERATOR _", Caption(true), "idle card with the cursor");
            Check.Equal("T01 PORT  T02 STBD  NO OPERATOR", Caption(false), "idle card without the cursor");
            Check.Equal(Caption(false) + " _", Caption(true), "idle card: the blink adds only the cursor, nothing else moves");
            foreach (TurretSide side in new[] { TurretSide.Port, TurretSide.Starboard })
                Check.That(Caption(false).Contains(TurretSides.Tag(side)), "idle card: names " + TurretSides.Tag(side));

            var wide = new char[64];
            Check.Equal(TurretConsoleScreenText.CaptionBufferLength, TurretConsoleScreenText.WriteIdleCaption(wide, true),
                "idle card: the buffer holds exactly the caption with its cursor");
            float right = -TurretConsoleSightLayout.TextEdgeX + TopRowWidth(TurretConsoleScreenText.CaptionBufferLength);
            Check.That(right <= TurretConsoleSightLayout.TextEdgeX,
                "idle card: the caption with its cursor ends inside the right text edge (" + right + ")");
        }

        // #1760 W14-D R8: each gun's tape ends at its yaw stop. At the stop its tick sits under the caret with nothing
        // beyond it; short of the stop the scale ends where the stop is; away from the stops the tape is the whole scale.
        private static void YawTapeEndsAtTheGunsYawStops()
        {
            foreach (TurretSide side in new[] { TurretSide.Port, TurretSide.Starboard })
            {
                float limit = TurretWallMount.YawLimitDeg(side);
                int stop = (int)limit;
                string gun = "yaw stop " + side + " (" + stop + ")";

                List<(float X, bool Major, int Degrees)> atStop = Tape(limit, limit);
                Check.Equal(7, atStop.Count, gun + ": at +stop the tape shows the 30 degrees before it");
                Check.Near(-150f, atStop[0].X, 1e-3f, gun + ": at +stop the scale starts at the window's left end");
                Check.Near(0f, atStop[atStop.Count - 1].X, 1e-3f, gun + ": at +stop its tick sits under the caret");
                Check.Equal(stop, atStop[atStop.Count - 1].Degrees, gun + ": at +stop the last tick is the stop");

                List<(float X, bool Major, int Degrees)> atOtherStop = Tape(-limit, limit);
                Check.Equal(7, atOtherStop.Count, gun + ": at -stop the tape shows the 30 degrees before it");
                Check.Near(0f, atOtherStop[0].X, 1e-3f, gun + ": at -stop its tick sits under the caret");
                Check.Equal(-stop, atOtherStop[0].Degrees, gun + ": at -stop the first tick is the stop");

                List<(float X, bool Major, int Degrees)> near = Tape(limit - 20f, limit);
                Check.Near(100f, near[near.Count - 1].X, 1e-3f, gun + ": 20 degrees short of the stop the scale ends 100 px right of the caret");
                Check.Equal(stop, near[near.Count - 1].Degrees, gun + ": 20 degrees short of the stop the scale ends on it");

                List<(float X, bool Major, int Degrees)> centre = Tape(0f, limit);
                List<(float X, bool Major, int Degrees)> whole = Tape(0f);
                Check.Equal(whole.Count, centre.Count, gun + ": straight out the window holds the whole scale");
                for (int i = 0; i < whole.Count; i++)
                    Check.That(whole[i] == centre[i], gun + ": straight out tick " + i + " is the whole scale's");

                int reach = (int)(limit * 10f);
                for (int tenths = -reach; tenths <= reach; tenths++)
                {
                    foreach ((float x, bool _, int degrees) in Tape(tenths / 10f, limit))
                    {
                        Check.That(Math.Abs(degrees) <= limit, gun + ": no tick beyond the stop at yaw " + tenths / 10f + " (" + degrees + ")");
                        Check.That(Math.Abs(x) <= TurretConsoleSightLayout.TapeHalfWidth, gun + ": ticks stay in the window at yaw " + tenths / 10f);
                    }
                }
            }

            // The port stop is a labelled tick; the starboard stop falls between labels, 5 degrees past +90.
            List<(float X, bool Major, int Degrees)> port = Tape(90f, 90f);
            Check.That(port[port.Count - 1].Major, "yaw stop: the port stop's tick is labelled");
            Check.Equal("+90", Label(port[port.Count - 1].Degrees), "yaw stop: the port stop reads +90");
            List<(float X, bool Major, int Degrees)> starboard = Tape(95f, 95f);
            Check.That(!starboard[starboard.Count - 1].Major, "yaw stop: the starboard stop's tick is a minor tick");
            Check.Near(-25f, starboard[starboard.Count - 2].X, 1e-3f, "yaw stop: +90 sits 5 degrees left of the starboard stop");
            Check.That(starboard[starboard.Count - 2].Major, "yaw stop: the tick before the starboard stop is the labelled +90");
        }
    }

    /// <summary>A material with a fixed property set that records what the binding rule writes to it.</summary>
    internal sealed class FakeScreenMaterial : ITurretConsoleScreenMaterial
    {
        private readonly HashSet<string> _has;

        internal FakeScreenMaterial(params string[] properties)
        {
            _has = new HashSet<string>(properties);
        }

        internal Dictionary<string, (float R, float G, float B)> Colors { get; } = new Dictionary<string, (float R, float G, float B)>();

        internal Dictionary<string, float> Floats { get; } = new Dictionary<string, float>();

        internal Dictionary<string, bool> Keywords { get; } = new Dictionary<string, bool>();

        internal List<string> TextureMaps { get; } = new List<string>();

        public bool HasProperty(string property) => _has.Contains(property);

        public void SetColor(string property, float r, float g, float b) => Colors[property] = (r, g, b);

        public void SetFloat(string property, float value) => Floats[property] = value;

        public void SetKeyword(string keyword, bool enabled) => Keywords[keyword] = enabled;

        public void SetTextureMap(string property) => TextureMaps.Add(property);

        internal Dictionary<string, bool> Passes { get; } = new Dictionary<string, bool>();

        public void SetShaderPassEnabled(string lightMode, bool enabled) => Passes[lightMode] = enabled;

        internal int ValidateCalls { get; private set; }

        /// <summary>HDMaterial.ValidateMaterial as the game's HDRP leaves an opaque Unlit/Lit: colour pass ZTest Equal (3), both depth passes on.</summary>
        public void Validate()
        {
            ValidateCalls++;
            if (_has.Contains("_ZTestDepthEqualForOpaque"))
                Floats["_ZTestDepthEqualForOpaque"] = 3f;
            Passes["DepthForwardOnly"] = true;
            Passes["MotionVectors"] = true;
        }
    }

    /// <summary>A renderer that records what the screen's renderer recipe sets.</summary>
    internal sealed class FakeScreenRenderer : ITurretConsoleScreenRenderer
    {
        internal bool CastShadows { get; set; }

        internal bool ReceiveShadows { get; set; }

        internal bool PerObjectMotion { get; set; }

        internal bool LightProbes { get; set; }

        internal bool ReflectionProbes { get; set; }

        public void SetShadows(bool cast, bool receive)
        {
            CastShadows = cast;
            ReceiveShadows = receive;
        }

        public void SetPerObjectMotion(bool perObject) => PerObjectMotion = perObject;

        public void SetProbes(bool light, bool reflection)
        {
            LightProbes = light;
            ReflectionProbes = reflection;
        }
    }

    /// <summary>Straightforward string formatting of the state slot and scale labels, to check the char-buffer writers against.</summary>
    internal static class TextOracles
    {
        internal static string SlotText(TurretConsoleSightMode mode, int statusKey)
        {
            switch (mode)
            {
                case TurretConsoleSightMode.Operating:
                    if (statusKey >= 1000)
                    {
                        switch ((TurretConsoleBlock)(statusKey - 1000))
                        {
                            case TurretConsoleBlock.NoPower: return "NO POWER";
                            case TurretConsoleBlock.Emergency: return "EMERGENCY";
                            case TurretConsoleBlock.InOrbit: return "IN ORBIT";
                            default: return "FAULT";
                        }
                    }

                    if (statusKey <= 0)
                        return "READY";
                    return "COOL " + (statusKey / 10).ToString(CultureInfo.InvariantCulture)
                        + "." + (statusKey % 10).ToString(CultureInfo.InvariantCulture);
                case TurretConsoleSightMode.InUse:
                    return "IN USE";
                case TurretConsoleSightMode.Offline:
                    return "OFFLINE";
                default:
                    return string.Empty;
            }
        }

        internal static string ScaleLabel(int degrees)
        {
            long wrapped = ((long)degrees % 360 + 360) % 360;
            if (wrapped > 180)
                wrapped -= 360;
            string digits = Math.Abs(wrapped).ToString(CultureInfo.InvariantCulture);
            if (wrapped < 0)
                return "-" + digits;
            return wrapped == 0 || wrapped == 180 ? digits : "+" + digits;
        }
    }
}
