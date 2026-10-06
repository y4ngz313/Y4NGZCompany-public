using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.ShipTerminal
{
    internal sealed class TerminalSession
    {
        private enum View
        {
            Home,
            Moons,
            MoonDetail,
            MoonConfirm,
            MoonResult,
            Store,
            FieldSupport,
            FieldSupportStatus,
            FieldSupportManual,
            FieldSupportDiagnostic,
            FieldSupportDiagnosticInfo,
            StoreItems,
            StoreConfirm,
            StoreResult,
            ShipUpgrades,
            ShipUpgradeDetail,
            ShipUpgradeResult,
        }

        private enum MoonMenuFocus
        {
            Constellations,
            Moons,
        }

        private enum MoonPanelLineTone
        {
            Normal,
            Header,
            Selected,
            Disabled,
            Warning,
            // Already carries its own per-segment colour markup; emit verbatim.
            Raw,
        }

        private const int DiagnosticStepMarking = 0;
        private const int DiagnosticStepDisplay = 1;
        private const int DiagnosticStepTotalWires = 2;
        private const int DiagnosticStepRedCount = 3;
        private const int DiagnosticStepBlueCount = 4;
        private const int DiagnosticStepYellowCount = 5;
        private const int DiagnosticStepGreenCount = 6;
        private const int DiagnosticStepWhiteCount = 7;
        private const int DiagnosticStepBlackCount = 8;
        private const int DiagnosticStepWireOrderStart = 9;
        // The rail sits hard against the left edge. It is a drawn box now, so the old
        // pipe divider between the panels is gone: the box's own right border already
        // separates the two, and a second vertical rule beside it read as a glitch.
        private const int MoonPanelIndentWidth = 0;
        private const int MoonConstellationPanelWidth = 18;
        private const int MoonRoutePanelWidth = 40;
        private const int MoonPanelGapWidth = 2;
        private static readonly string MoonPanelGap = new string(' ', MoonPanelGapWidth);
        // Inside the rail's border: one marker column, the name, one focus column.
        private const int MoonRailContentWidth = MoonConstellationPanelWidth - 2;
        private const int MoonRailNameWidth = MoonRailContentWidth - 2;
        private const int MoonVisibleLayoutWidth = MoonPanelIndentWidth + MoonConstellationPanelWidth + MoonPanelGapWidth + MoonRoutePanelWidth;
        // The name column has no constant of its own: it takes whatever the table
        // width leaves after the fixed columns and the optional cost column are paid
        // for, so the same arithmetic serves both the narrow master/detail table and
        // the wider standalone one (see MoonRouteNameWidth). The per-row fuel column
        // is gone: it printed the same landing cost on every row, and the
        // constellation entry cost - the part that actually varies - stays on the
        // left rail.
        private const int MoonWeatherColumnWidth = 8;
        private const int MoonContractColumnWidth = 8;
        private const int MoonRiskColumnWidth = 4;
        private const int MoonCostColumnWidth = 8;
        // Everything the route table spends on columns other than the moon name.
        private const int MoonRouteFixedColumnsWidth =
            1 + MoonWeatherColumnWidth + 1 + MoonContractColumnWidth + 1 + MoonRiskColumnWidth;
        // One column at each end of every route row, occupied by the selection markers.
        // Reserved on every row - not just the selected one - so nothing shifts sideways
        // as the highlight moves.
        private const int MoonRouteMarkerWidth = 1;
        private const int MoonDetailBoxWidth = MoonVisibleLayoutWidth - MoonPanelIndentWidth;
        // The detail zone is ruled top and bottom but has no side borders: two columns of
        // indent buy more usable width than a drawn frame did, and the rules alone are
        // enough to fence the zone off from the tables above it.
        private const int MoonDetailIndentWidth = 2;
        private const int MoonDetailBoxContentWidth = MoonDetailBoxWidth - MoonDetailIndentWidth;
        // Three lines of moon blurb plus the contract's title line and its two lines of
        // gameplay text occupy exactly the height the old four-line blurb block did.
        private const int MoonDetailDescriptionLines = 3;
        private const int MoonDetailContractLines = 2;
        private const float MoonMenuFontScale = 0.82f;
        private const float MoonMenuLineSpacingOffset = -8f;

        private static readonly string[] DiagnosticMarkings = { "KILO", "MANTA", "RUST", "OMEGA", "TYPE-7" };
        private static readonly string[] DiagnosticDisplays = { "ARMED", "ERROR", "LOCKED" };
        private static readonly string[] DiagnosticWireColors = { "red", "blue", "yellow", "green", "white", "black" };
        private static AudioClip _shipUpgradePurchaseClip;

        internal static TerminalSession Active { get; private set; }
        internal static Terminal ActiveTerminal => Active?._terminal;

        private struct MoonPanelLine
        {
            internal readonly string Text;
            internal readonly MoonPanelLineTone Tone;

            internal MoonPanelLine(string text, MoonPanelLineTone tone = MoonPanelLineTone.Normal)
            {
                Text = text ?? string.Empty;
                Tone = tone;
            }
        }

        private readonly Terminal _terminal;
        private readonly List<MenuRow> _rows = new List<MenuRow>();
        private readonly HashSet<string> _expandedShipUpgradeCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private View _view = View.Home;
        private int _selected;
        private int _top;
        private MoonMenuFocus _moonMenuFocus = MoonMenuFocus.Constellations;
        private int _selectedConstellationIndex;
        private int _selectedMoonIndex;
        private int _expandedMoonRouteIndex = -1;
        private int _inlineMoonResultRouteIndex = -1;
        private List<ConstellationInfo> _constellations = new List<ConstellationInfo>();
        private bool _hasHiddenLockedConstellations;
        // No constellation config installed: the rail carries no information, so the
        // route table takes the whole width and focus never leaves the moons.
        private bool _moonLayoutStandalone;
        private bool _moonRoutesArePriced;
        private MoonRouteInfo _selectedMoon;
        private List<ShopItem> _shopItems = new List<ShopItem>();
        private string _storeCategory;
        private ShopItem _selectedShopItem;
        private string _lastResultText;
        private List<ShipUpgradeRow> _shipUpgrades = new List<ShipUpgradeRow>();
        private ShipUpgradeRow _selectedUpgrade;
        private string _expandedShipUpgradeKey;
        private string _inlineShipUpgradeResultKey;
        private string _diagnosticMarking;
        private string _diagnosticDisplay;
        private int _diagnosticTotalWires = -1;
        private int _diagnosticRedCount = -1;
        private int _diagnosticBlueCount = -1;
        private int _diagnosticYellowCount = -1;
        private int _diagnosticGreenCount = -1;
        private int _diagnosticWhiteCount = -1;
        private int _diagnosticBlackCount = -1;
        private int _diagnosticStep;
        private string _diagnosticSubmitResult;
        private readonly List<string> _diagnosticWireOrder = new List<string>();
        private bool _rendering;
        private bool _terminalTextStyleCaptured;
        private float _originalTerminalFontSize;
        private float _originalTerminalLineSpacing;
        private bool _originalTerminalRichText;
        private TMP_SpriteAsset _originalTerminalSpriteAsset;
        private int _suppressSubmitUntilFrame = -1;
        private int _backHandledFrame = -1;

        private TerminalSession(Terminal terminal)
        {
            _terminal = terminal;
        }

        internal bool IsActive { get; private set; }
        internal bool IsRendering => _rendering;

        internal static void Open(Terminal terminal)
        {
            if (!TerminalBootstrap.CustomPresentationEnabled || terminal == null || !terminal.terminalInUse)
                return;

            Active = new TerminalSession(terminal);
            Active.IsActive = true;
            Active.OpenHome();
        }

        internal static bool IsActiveFor(Terminal terminal)
        {
            return Active != null && Active.IsActive && Active._terminal == terminal;
        }

        internal static void ClearFor(Terminal terminal)
        {
            if (Active != null && Active._terminal == terminal)
            {
                Active.IsActive = false;
                Active.RestoreTerminalTextStyle();
                Active = null;
            }
        }

        internal void HandleFrameInput()
        {
            if (!IsActive || _terminal == null || !_terminal.terminalInUse)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            if (keyboard.upArrowKey.wasPressedThisFrame)
                MoveSelection(-1);
            else if (keyboard.downArrowKey.wasPressedThisFrame)
                MoveSelection(1);
            else if (keyboard.leftArrowKey.wasPressedThisFrame)
                MovePage(-1);
            else if (keyboard.rightArrowKey.wasPressedThisFrame)
                MovePage(1);
            else if (keyboard.escapeKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame)
            {
                if (_backHandledFrame == Time.frameCount)
                    return;

                _suppressSubmitUntilFrame = Time.frameCount + 1;
                _backHandledFrame = Time.frameCount;
                Back();
            }
        }

        internal void HandleEnter()
        {
            if (!IsActive)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.escapeKey.isPressed || keyboard.backspaceKey.isPressed))
            {
                _suppressSubmitUntilFrame = Time.frameCount + 1;
                if (_backHandledFrame != Time.frameCount)
                {
                    _backHandledFrame = Time.frameCount;
                    Back();
                }
                else
                {
                    Render();
                }

                return;
            }

            if (Time.frameCount <= _suppressSubmitUntilFrame)
            {
                Render();
                return;
            }

            CoerceSelection();
            if (_view == View.Moons)
            {
                SubmitMoonMenuSelection();
                Render();
                return;
            }

            if (_selected >= 0 && _selected < _rows.Count && _rows[_selected].Enabled)
                _rows[_selected].Action?.Invoke();

            Render();
        }

        internal void RestoreText()
        {
            Render();
        }

        private void OpenHome()
        {
            _view = View.Home;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            _rows.Add(new MenuRow("MOONS", OpenMoons, accent: true));
            _rows.Add(new MenuRow("STORE", OpenStore, accent: true));
            _rows.Add(new MenuRow("FIELD SUPPORT", OpenFieldSupport, accent: true));
            _rows.Add(new MenuRow("SHIP UPGRADES", OpenShipUpgrades, accent: true));
            _rows.Add(new MenuRow("TERMINAL PROMPT", OpenTerminalPrompt, accent: true));
            Render();
        }

        private void OpenFieldSupport()
        {
            _view = View.FieldSupport;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            _rows.Add(new MenuRow("SCAN", () => OpenTerminalKeyword("scan"), accent: true));
            _rows.Add(new MenuRow("BESTIARY", () => OpenTerminalKeyword("bestiary"), accent: true));
            _rows.Add(new MenuRow("STORAGE", () => OpenTerminalKeyword("storage"), accent: true));
            _rows.Add(new MenuRow("DEFUSE DIAGNOSTIC", OpenFieldSupportDiagnostic, accent: true));
            _rows.Add(new MenuRow("DIAGNOSTIC INFO", OpenFieldSupportDiagnosticInfo, accent: true));
            _rows.Add(new MenuRow("BACK", OpenHome));
            Render();
        }

        private void OpenFieldSupportDiagnostic()
        {
            _view = View.FieldSupportDiagnostic;
            _selected = 0;
            _top = 0;
            ResetDefuseDiagnosticDraft();
            RebuildDefuseDiagnosticRows();
            Render();
        }

        private void OpenFieldSupportDiagnosticInfo()
        {
            _view = View.FieldSupportDiagnosticInfo;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            _rows.Add(new MenuRow("BACK", OpenFieldSupport, accent: true));
            Render();
        }

        private void ResetDefuseDiagnosticDraft()
        {
            _diagnosticMarking = null;
            _diagnosticDisplay = null;
            _diagnosticTotalWires = -1;
            _diagnosticRedCount = -1;
            _diagnosticBlueCount = -1;
            _diagnosticYellowCount = -1;
            _diagnosticGreenCount = -1;
            _diagnosticWhiteCount = -1;
            _diagnosticBlackCount = -1;
            _diagnosticStep = DiagnosticStepMarking;
            _diagnosticSubmitResult = null;
            _diagnosticWireOrder.Clear();
        }

        private void RebuildDefuseDiagnosticRows()
        {
            _rows.Clear();
            _selected = 0;
            _top = 0;

            if (_diagnosticStep == DiagnosticStepMarking)
            {
                foreach (string marking in DiagnosticMarkings)
                {
                    string captured = marking;
                    _rows.Add(new MenuRow(marking, () => SelectDiagnosticMarking(captured), accent: true));
                }
            }
            else if (_diagnosticStep == DiagnosticStepDisplay)
            {
                foreach (string display in DiagnosticDisplays)
                {
                    string captured = display;
                    _rows.Add(new MenuRow(display, () => SelectDiagnosticDisplay(captured), accent: true));
                }
            }
            else if (_diagnosticStep == DiagnosticStepTotalWires)
            {
                for (int count = 3; count <= 5; count++)
                {
                    int captured = count;
                    _rows.Add(new MenuRow($"{count} WIRES", () => SelectDiagnosticTotalWires(captured), accent: true));
                }
            }
            else if (IsDiagnosticCountStep(_diagnosticStep))
            {
                string color = GetDiagnosticCountStepColor(_diagnosticStep);
                int remaining = GetDiagnosticCountRemainingBeforeStep(_diagnosticStep);
                int start = _diagnosticStep == DiagnosticStepBlackCount ? remaining : 0;
                for (int count = start; count <= remaining; count++)
                {
                    int captured = count;
                    _rows.Add(new MenuRow($"{count} {color.ToUpperInvariant()}", () => SelectDiagnosticColorCount(color, captured), accent: true));
                }
            }
            else if (IsDiagnosticWireOrderStep())
            {
                foreach (string color in DiagnosticWireColors)
                {
                    if (GetDiagnosticRemainingOrderCount(color) <= 0)
                        continue;

                    string captured = color;
                    _rows.Add(new MenuRow(color.ToUpperInvariant(), () => SelectDiagnosticWireColor(captured), accent: true));
                }
            }
            else
            {
                _rows.Add(new MenuRow("SUBMIT DIAGNOSTIC", SubmitDefuseDiagnostic, accent: true));
                _rows.Add(new MenuRow("RESTART DIAGNOSTIC", RestartDefuseDiagnostic));
            }

            _rows.Add(new MenuRow("BACK", OpenFieldSupport));
        }

        private void SelectDiagnosticMarking(string marking)
        {
            _diagnosticMarking = marking;
            _diagnosticStep = DiagnosticStepDisplay;
            _diagnosticSubmitResult = null;
            RebuildDefuseDiagnosticRows();
        }

        private void SelectDiagnosticDisplay(string display)
        {
            _diagnosticDisplay = display;
            _diagnosticStep = DiagnosticStepTotalWires;
            _diagnosticSubmitResult = null;
            RebuildDefuseDiagnosticRows();
        }

        private void SelectDiagnosticTotalWires(int totalWires)
        {
            _diagnosticTotalWires = Mathf.Clamp(totalWires, 0, 5);
            _diagnosticStep = DiagnosticStepRedCount;
            _diagnosticSubmitResult = null;
            RebuildDefuseDiagnosticRows();
        }

        private void SelectDiagnosticColorCount(string color, int count)
        {
            SetDiagnosticColorCount(color, count);
            _diagnosticStep++;
            _diagnosticSubmitResult = null;
            RebuildDefuseDiagnosticRows();
        }

        private void SelectDiagnosticWireColor(string color)
        {
            if (GetDiagnosticRemainingOrderCount(color) <= 0)
                return;

            _diagnosticWireOrder.Add(color);
            _diagnosticStep++;
            _diagnosticSubmitResult = null;
            RebuildDefuseDiagnosticRows();
        }

        private void RestartDefuseDiagnostic()
        {
            ResetDefuseDiagnosticDraft();
            RebuildDefuseDiagnosticRows();
        }

        private void SubmitDefuseDiagnostic()
        {
            _diagnosticSubmitResult = FieldSupportProvider.SubmitDefuseDiagnostic(
                _diagnosticMarking,
                _diagnosticDisplay,
                Mathf.Max(0, _diagnosticRedCount),
                Mathf.Max(0, _diagnosticBlueCount),
                Mathf.Max(0, _diagnosticYellowCount),
                Mathf.Max(0, _diagnosticGreenCount),
                Mathf.Max(0, _diagnosticWhiteCount),
                Mathf.Max(0, _diagnosticBlackCount),
                Mathf.Max(0, _diagnosticTotalWires),
                string.Join(",", _diagnosticWireOrder.ToArray()));

            if ((_diagnosticSubmitResult ?? string.Empty).StartsWith("DIAGNOSTIC SAVED", StringComparison.OrdinalIgnoreCase))
            {
                OpenFieldSupportDiagnosticInfo();
                return;
            }

            RebuildDefuseDiagnosticRows();
        }

        private bool IsDiagnosticCountStep(int step)
        {
            return step >= DiagnosticStepRedCount && step <= DiagnosticStepBlackCount;
        }

        private bool IsDiagnosticWireOrderStep()
        {
            return _diagnosticTotalWires > 0
                   && _diagnosticStep >= DiagnosticStepWireOrderStart
                   && _diagnosticStep < DiagnosticStepWireOrderStart + _diagnosticTotalWires;
        }

        private bool IsDiagnosticReviewStep()
        {
            return _diagnosticTotalWires > 0
                   && _diagnosticStep >= DiagnosticStepWireOrderStart + _diagnosticTotalWires;
        }

        private string GetDiagnosticCountStepColor(int step)
        {
            switch (step)
            {
                case DiagnosticStepBlueCount:
                    return "blue";
                case DiagnosticStepYellowCount:
                    return "yellow";
                case DiagnosticStepGreenCount:
                    return "green";
                case DiagnosticStepWhiteCount:
                    return "white";
                case DiagnosticStepBlackCount:
                    return "black";
                default:
                    return "red";
            }
        }

        private int GetDiagnosticCountRemainingBeforeStep(int step)
        {
            int used = 0;
            if (step > DiagnosticStepRedCount)
                used += Mathf.Max(0, _diagnosticRedCount);
            if (step > DiagnosticStepBlueCount)
                used += Mathf.Max(0, _diagnosticBlueCount);
            if (step > DiagnosticStepYellowCount)
                used += Mathf.Max(0, _diagnosticYellowCount);
            if (step > DiagnosticStepGreenCount)
                used += Mathf.Max(0, _diagnosticGreenCount);
            if (step > DiagnosticStepWhiteCount)
                used += Mathf.Max(0, _diagnosticWhiteCount);

            return Mathf.Clamp(_diagnosticTotalWires - used, 0, Mathf.Max(0, _diagnosticTotalWires));
        }

        private void SetDiagnosticColorCount(string color, int count)
        {
            count = Mathf.Max(0, count);
            switch (TerminalText.NormalizeKey(color))
            {
                case "blue":
                    _diagnosticBlueCount = count;
                    return;
                case "yellow":
                    _diagnosticYellowCount = count;
                    return;
                case "green":
                    _diagnosticGreenCount = count;
                    return;
                case "white":
                    _diagnosticWhiteCount = count;
                    return;
                case "black":
                    _diagnosticBlackCount = count;
                    return;
                default:
                    _diagnosticRedCount = count;
                    return;
            }
        }

        private int GetDiagnosticColorCount(string color)
        {
            switch (TerminalText.NormalizeKey(color))
            {
                case "blue":
                    return Mathf.Max(0, _diagnosticBlueCount);
                case "yellow":
                    return Mathf.Max(0, _diagnosticYellowCount);
                case "green":
                    return Mathf.Max(0, _diagnosticGreenCount);
                case "white":
                    return Mathf.Max(0, _diagnosticWhiteCount);
                case "black":
                    return Mathf.Max(0, _diagnosticBlackCount);
                default:
                    return Mathf.Max(0, _diagnosticRedCount);
            }
        }

        private int GetDiagnosticRemainingOrderCount(string color)
        {
            string key = TerminalText.NormalizeKey(color);
            int used = _diagnosticWireOrder.Count(value => string.Equals(TerminalText.NormalizeKey(value), key, StringComparison.OrdinalIgnoreCase));
            return Mathf.Max(0, GetDiagnosticColorCount(color) - used);
        }

        private void OpenMoons()
        {
            _view = View.Moons;
            _selected = 0;
            _top = 0;
            _moonMenuFocus = MoonMenuFocus.Constellations;
            _selectedConstellationIndex = 0;
            _selectedMoonIndex = 0;
            _expandedMoonRouteIndex = -1;
            _inlineMoonResultRouteIndex = -1;
            MoonDataProvider.RefreshContractAssignments();
            RebuildMoonRows();
            Render();
        }

        private void RebuildMoonRows()
        {
            _rows.Clear();

            List<ConstellationInfo> catalogue = MoonDataProvider.BuildConstellations(_terminal)
                ?? new List<ConstellationInfo>();

            // Locked constellations stay hidden until their unlock quota is met.
            List<ConstellationInfo> visible = catalogue
                .Where(constellation => constellation != null && constellation.Unlocked)
                .ToList();
            _hasHiddenLockedConstellations = visible.Count < catalogue.Count;

            // The Company constellation always heads the list.
            int companyIndex = visible.FindIndex(MoonDataProvider.IsCompanyConstellation);
            if (companyIndex > 0)
            {
                ConstellationInfo company = visible[companyIndex];
                visible.RemoveAt(companyIndex);
                visible.Insert(0, company);
            }

            _constellations = visible;
            _moonLayoutStandalone = visible.Count == 1 && visible[0] != null && visible[0].IsFallback;
            _moonRoutesArePriced = visible.Any(constellation => constellation?.Routes != null
                && constellation.Routes.Any(route => route != null && route.Price > 0));
            CoerceMoonMasterDetailSelection();
        }

        private int MoonRouteTableWidth => _moonLayoutStandalone ? MoonVisibleLayoutWidth : MoonRoutePanelWidth;

        // Only the standalone table has room to spare, and free-route modpacks never
        // see the column at all.
        private bool MoonCostColumnVisible => _moonLayoutStandalone && _moonRoutesArePriced;

        private int MoonRouteNameWidth => MoonRouteTableWidth
            - (MoonRouteMarkerWidth * 2)
            - MoonRouteFixedColumnsWidth
            - (MoonCostColumnVisible ? 1 + MoonCostColumnWidth : 0);

        private void CoerceMoonMasterDetailSelection()
        {
            if (_constellations == null)
                _constellations = new List<ConstellationInfo>();

            if (_constellations.Count == 0)
            {
                _selectedConstellationIndex = 0;
                _selectedMoonIndex = 0;
                _moonMenuFocus = MoonMenuFocus.Constellations;
                return;
            }

            if (_selectedConstellationIndex < 0
                || _selectedConstellationIndex >= _constellations.Count
                || !CanSelectConstellation(_constellations[_selectedConstellationIndex]))
            {
                int currentIndex = _constellations.FindIndex(constellation => CanSelectConstellation(constellation) && IsCurrentConstellation(constellation));
                if (currentIndex < 0)
                    currentIndex = _constellations.FindIndex(CanSelectConstellation);
                _selectedConstellationIndex = currentIndex >= 0 ? currentIndex : 0;
            }

            ConstellationInfo selectedConstellation = GetSelectedConstellation();
            int routeCount = selectedConstellation?.Routes?.Count ?? 0;
            if (routeCount <= 0)
            {
                _selectedMoonIndex = 0;
                _moonMenuFocus = MoonMenuFocus.Constellations;
                return;
            }

            _selectedMoonIndex = Mathf.Clamp(_selectedMoonIndex, 0, routeCount - 1);
            _selectedMoon = selectedConstellation.Routes[_selectedMoonIndex];
            if (_moonLayoutStandalone)
                _moonMenuFocus = MoonMenuFocus.Moons;
        }

        private void MoveMoonMenuSelection(int direction)
        {
            if (direction == 0)
                return;

            CoerceMoonMasterDetailSelection();
            if (_moonMenuFocus == MoonMenuFocus.Constellations)
            {
                List<int> selectable = GetSelectableConstellationIndices();
                if (selectable.Count == 0)
                    return;

                int position = selectable.IndexOf(_selectedConstellationIndex);
                if (position < 0)
                    position = 0;

                int nextPosition = (position + direction + selectable.Count) % selectable.Count;
                if (_selectedConstellationIndex != selectable[nextPosition])
                {
                    _selectedConstellationIndex = selectable[nextPosition];
                    _selectedMoonIndex = 0;
                    ClearMoonRoutePreview();
                }

                CoerceMoonMasterDetailSelection();
                return;
            }

            ConstellationInfo constellation = GetSelectedConstellation();
            int routeCount = constellation?.Routes?.Count ?? 0;
            if (routeCount <= 0)
                return;

            _selectedMoonIndex = (_selectedMoonIndex + direction + routeCount) % routeCount;
            ClearMoonRoutePreview();
            CoerceMoonMasterDetailSelection();
        }

        private void SwitchMoonMenuFocus(int direction)
        {
            if (direction == 0 || _moonLayoutStandalone)
                return;

            CoerceMoonMasterDetailSelection();
            if (direction < 0)
            {
                _moonMenuFocus = MoonMenuFocus.Constellations;
                return;
            }

            if (GetSelectedMoonRoute() != null)
                _moonMenuFocus = MoonMenuFocus.Moons;
        }

        private void SubmitMoonMenuSelection()
        {
            CoerceMoonMasterDetailSelection();
            if (_moonMenuFocus == MoonMenuFocus.Constellations)
            {
                if (GetSelectedMoonRoute() != null)
                    _moonMenuFocus = MoonMenuFocus.Moons;
                return;
            }

            MoonRouteInfo route = GetSelectedMoonRoute();
            if (route == null)
                return;

            _selectedMoon = route;
            if (_expandedMoonRouteIndex == route.RouteIndex)
            {
                RouteMoonInline(route);
                return;
            }

            _expandedMoonRouteIndex = route.RouteIndex;
            _inlineMoonResultRouteIndex = -1;
            _lastResultText = null;
        }

        private void ClearMoonRoutePreview()
        {
            _expandedMoonRouteIndex = -1;
            _inlineMoonResultRouteIndex = -1;
            _lastResultText = null;
        }

        private List<int> GetSelectableConstellationIndices()
        {
            var result = new List<int>();
            if (_constellations == null)
                return result;

            for (int i = 0; i < _constellations.Count; i++)
            {
                if (CanSelectConstellation(_constellations[i]))
                    result.Add(i);
            }

            return result;
        }

        private static bool CanSelectConstellation(ConstellationInfo constellation)
        {
            return constellation != null && constellation.Unlocked;
        }

        private ConstellationInfo GetSelectedConstellation()
        {
            if (_constellations == null
                || _selectedConstellationIndex < 0
                || _selectedConstellationIndex >= _constellations.Count)
                return null;

            return _constellations[_selectedConstellationIndex];
        }

        private MoonRouteInfo GetSelectedMoonRoute()
        {
            ConstellationInfo constellation = GetSelectedConstellation();
            if (constellation?.Routes == null
                || _selectedMoonIndex < 0
                || _selectedMoonIndex >= constellation.Routes.Count)
                return null;

            return constellation.Routes[_selectedMoonIndex];
        }

        private void RouteMoonInline(MoonRouteInfo route)
        {
            RouteResult result = MoonDataProvider.AttemptRoute(_terminal, route);
            _lastResultText = MoonDataProvider.RouteResultToText(result, route);
            _expandedMoonRouteIndex = route.RouteIndex;
            _inlineMoonResultRouteIndex = route.RouteIndex;
            RebuildMoonRows();
        }

        private void OpenMoonDetail(MoonRouteInfo route)
        {
            _selectedMoon = route;
            _view = View.MoonDetail;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            _rows.Add(new MenuRow("CONFIRM ROUTE", OpenMoonConfirm, accent: true));
            Render();
        }

        private void OpenMoonConfirm()
        {
            _view = View.MoonConfirm;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            _rows.Add(new MenuRow("ROUTE SHIP", RouteSelectedMoon, accent: true));
            _rows.Add(new MenuRow("BACK", () => OpenMoonDetail(_selectedMoon)));
            Render();
        }

        private void RouteSelectedMoon()
        {
            RouteResult result = MoonDataProvider.AttemptRoute(_terminal, _selectedMoon);
            _lastResultText = MoonDataProvider.RouteResultToText(result, _selectedMoon);
            _view = View.MoonResult;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            _rows.Add(new MenuRow(result == RouteResult.Success ? "CLOSE TERMINAL" : "BACK", result == RouteResult.Success ? (Action)CloseTerminal : (() => OpenMoonDetail(_selectedMoon)), accent: true));
            Render();
        }

        private void OpenStore()
        {
            _view = View.Store;
            _selected = 0;
            _top = 0;
            _shopItems = ShopDataProvider.DiscoverItems(_terminal);
            _rows.Clear();
            _rows.Add(new MenuRow($"EQUIPMENT ({_shopItems.Count(i => !i.IsFurniture)})", () => OpenStoreCategory("Equipment"), accent: true));
            _rows.Add(new MenuRow($"FURNITURE ({_shopItems.Count(i => i.IsFurniture)})", () => OpenStoreCategory("Furniture"), accent: true));
            _rows.Add(new MenuRow("BACK", OpenHome));
            Render();
        }

        private void OpenStoreCategory(string category)
        {
            _storeCategory = category;
            _view = View.StoreItems;
            _selected = 0;
            _top = 0;
            RebuildStoreRows();
            Render();
        }

        private void RebuildStoreRows()
        {
            _rows.Clear();
            bool furniture = string.Equals(_storeCategory, "Furniture", StringComparison.OrdinalIgnoreCase);
            var items = _shopItems.Where(i => i.IsFurniture == furniture).ToList();

            foreach (ShopItem item in items)
            {
                ShopItem captured = item;
                _rows.Add(new MenuRow(FormatStoreRow(item), () => OpenStoreConfirm(captured)));
            }

            if (_rows.Count == 0)
                _rows.Add(new MenuRow("NO ITEMS AVAILABLE", null, enabled: false));

            _rows.Add(new MenuRow("BACK", OpenStore));
            CoerceSelection();
        }

        private void OpenStoreConfirm(ShopItem item)
        {
            _selectedShopItem = item;
            _view = View.StoreConfirm;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            _rows.Add(new MenuRow("CONFIRM PURCHASE", PurchaseSelectedItem, accent: true));
            _rows.Add(new MenuRow("BACK", () => OpenStoreCategory(_storeCategory)));
            Render();
        }

        private void PurchaseSelectedItem()
        {
            ShopItem purchased = _selectedShopItem;
            PurchaseResult result = ShopDataProvider.AttemptBuy(
                _terminal,
                purchased,
                resolved => OnPurchaseResolved(purchased, resolved));
            _lastResultText = ShopDataProvider.ResultToText(result, purchased);
            _view = View.StoreResult;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            _rows.Add(new MenuRow("BACK", () => OpenStoreCategory(_storeCategory), accent: true));
            Render();
        }

        /// <summary>
        /// A client's order is settled by the host, so the verdict lands a round trip after the
        /// result screen was drawn (#420). Repaint it in place if the player is still looking at
        /// the result for that item.
        /// </summary>
        private void OnPurchaseResolved(ShopItem item, PurchaseResult result)
        {
            if (!IsActive || _view != View.StoreResult || !ReferenceEquals(item, _selectedShopItem))
                return;

            _lastResultText = ShopDataProvider.ResultToText(result, item);
            Render();
        }

        private void OpenShipUpgrades()
        {
            _view = View.ShipUpgrades;
            _selected = 0;
            _top = 0;
            _expandedShipUpgradeKey = null;
            _inlineShipUpgradeResultKey = null;
            _expandedShipUpgradeCategories.Clear();
            RebuildShipUpgradeRows();
            Render();
        }

        private void RebuildShipUpgradeRows()
        {
            _rows.Clear();
            _shipUpgrades = ShipUpgradeAdapter.GetUpgrades(_terminal);
            foreach (ShipUpgradeCategory category in GetShipUpgradeCategoryOrder())
            {
                List<ShipUpgradeRow> categoryUpgrades = _shipUpgrades
                    .Where(upgrade => GetShipUpgradeCategory(upgrade) == category)
                    .ToList();
                if (categoryUpgrades.Count == 0)
                    continue;

                string categoryKey = GetShipUpgradeCategoryKey(category);
                bool expanded = _expandedShipUpgradeCategories.Contains(categoryKey);
                ShipUpgradeCategory capturedCategory = category;
                string prefix = expanded ? "[-] " : "[+] ";
                _rows.Add(new MenuRow(
                    prefix + GetShipUpgradeCategoryLabel(category) + " (" + categoryUpgrades.Count + ")",
                    () => ToggleShipUpgradeCategory(capturedCategory),
                    accent: true));

                if (!expanded)
                    continue;

                foreach (ShipUpgradeRow upgrade in categoryUpgrades)
                {
                    ShipUpgradeRow captured = upgrade;
                    _rows.Add(new MenuRow("    " + FormatShipUpgradeRow(upgrade), () => ToggleShipUpgradeDetail(captured)));

                    if (string.Equals(_expandedShipUpgradeKey, GetShipUpgradeKey(upgrade), StringComparison.Ordinal))
                        AddInlineShipUpgradeRows(upgrade);
                }
            }

            if (_rows.Count == 0)
                _rows.Add(new MenuRow("SHIP SYSTEMS UNAVAILABLE", null, enabled: false));

            _rows.Add(new MenuRow("BACK", OpenHome));
            CoerceSelection();
        }

        private void ToggleShipUpgradeCategory(ShipUpgradeCategory category)
        {
            string key = GetShipUpgradeCategoryKey(category);
            if (_expandedShipUpgradeCategories.Contains(key))
            {
                _expandedShipUpgradeCategories.Remove(key);
                _expandedShipUpgradeKey = null;
                _inlineShipUpgradeResultKey = null;
            }
            else
            {
                _expandedShipUpgradeCategories.Add(key);
            }

            RebuildShipUpgradeRows();
        }

        private void ToggleShipUpgradeDetail(ShipUpgradeRow upgrade)
        {
            if (upgrade == null)
                return;

            string key = GetShipUpgradeKey(upgrade);
            if (string.Equals(_expandedShipUpgradeKey, key, StringComparison.Ordinal))
            {
                _expandedShipUpgradeKey = null;
                _inlineShipUpgradeResultKey = null;
            }
            else
            {
                _expandedShipUpgradeKey = key;
                _inlineShipUpgradeResultKey = null;
                _lastResultText = null;
            }

            RebuildShipUpgradeRows();
            if (string.Equals(_expandedShipUpgradeKey, key, StringComparison.Ordinal))
                FocusExpandedShipUpgradeDetail(upgrade);
        }

        private void AddInlineShipUpgradeRows(ShipUpgradeRow upgrade)
        {
            const int detailWidth = 42;
            string indent = "      ";
            string line = indent + new string('-', detailWidth);
            string key = GetShipUpgradeKey(upgrade);

            _rows.Add(new MenuRow(line, enabled: false));

            foreach (string wrapped in TerminalText.Wrap(upgrade.ShortDescription, detailWidth).Take(4))
                _rows.Add(new MenuRow(indent + wrapped, enabled: false));

            _rows.Add(new MenuRow(string.Empty, enabled: false));
            _rows.Add(new MenuRow(indent + TerminalText.Trim("Status: " + BuildShipUpgradeDetailStatus(upgrade), detailWidth), enabled: false));
            _rows.Add(new MenuRow(indent + TerminalText.Trim("Cost: " + (upgrade.Available ? "$" + upgrade.Cost : "No purchase available"), detailWidth), enabled: false));
            foreach (string wrapped in TerminalText.Wrap(upgrade.Flavor, detailWidth).Take(3))
                _rows.Add(new MenuRow(indent + wrapped, enabled: false));

            if (string.Equals(_inlineShipUpgradeResultKey, key, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(_lastResultText))
            {
                _rows.Add(new MenuRow(string.Empty, enabled: false));
                foreach (string wrapped in TerminalText.Wrap(_lastResultText, detailWidth).Take(2))
                    _rows.Add(new MenuRow(indent + wrapped, enabled: false));
            }

            if (upgrade.Available)
            {
                ShipUpgradeRow captured = upgrade;
                string confirmLabel = upgrade.IsVehicle ? "[CONFIRM PURCHASE]" : "[CONFIRM UPGRADE]";
                _rows.Add(new MenuRow(
                    indent + confirmLabel.PadLeft(detailWidth),
                    () => PurchaseShipUpgradeInline(captured),
                    enabled: true,
                    accent: true));
            }

            _rows.Add(new MenuRow(line, enabled: false));
        }

        private void FocusExpandedShipUpgradeDetail(ShipUpgradeRow upgrade)
        {
            int upgradeIndex = FindShipUpgradeRowIndex(upgrade);
            int confirmIndex = _rows.FindIndex(row =>
                row.Enabled
                && (row.Text.IndexOf("CONFIRM UPGRADE", StringComparison.OrdinalIgnoreCase) >= 0
                    || row.Text.IndexOf("CONFIRM PURCHASE", StringComparison.OrdinalIgnoreCase) >= 0));

            if (confirmIndex >= 0)
                _selected = confirmIndex;
            else if (upgradeIndex >= 0)
                _selected = upgradeIndex;

            if (upgradeIndex >= 0)
            {
                int visible = Mathf.Max(1, TerminalBootstrap.VisibleRows?.Value ?? 14);
                _top = Mathf.Clamp(upgradeIndex, 0, Mathf.Max(0, _rows.Count - visible));
            }

            EnsureSelectionVisible();
        }

        private int FindShipUpgradeRowIndex(ShipUpgradeRow upgrade)
        {
            if (upgrade == null)
                return -1;

            string title = TerminalText.Trim(upgrade.Title, 24);
            for (int i = 0; i < _rows.Count; i++)
            {
                if (!_rows[i].Enabled)
                    continue;

                string text = _rows[i].Text ?? string.Empty;
                if (text.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0)
                    return i;
            }

            return -1;
        }

        private void PurchaseShipUpgradeInline(ShipUpgradeRow upgrade)
        {
            if (upgrade == null)
                return;

            string key = GetShipUpgradeKey(upgrade);
            _expandedShipUpgradeCategories.Add(GetShipUpgradeCategoryKey(GetShipUpgradeCategory(upgrade)));
            _lastResultText = ShipUpgradeAdapter.Purchase(_terminal, upgrade);
            if (IsPositiveShipUpgradePurchaseResult(_lastResultText))
                PlayShipUpgradePurchaseSound();
            _expandedShipUpgradeKey = key;
            _inlineShipUpgradeResultKey = key;
            RebuildShipUpgradeRows();

            ShipUpgradeRow refreshed = _shipUpgrades.FirstOrDefault(row => string.Equals(GetShipUpgradeKey(row), key, StringComparison.Ordinal)) ?? upgrade;
            FocusExpandedShipUpgradeDetail(refreshed);
        }

        private void OpenShipUpgradeDetail(ShipUpgradeRow upgrade)
        {
            _selectedUpgrade = upgrade;
            _view = View.ShipUpgradeDetail;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            if (upgrade != null && upgrade.Available)
                _rows.Add(new MenuRow("CONFIRM PURCHASE", PurchaseSelectedUpgrade, accent: true));
            _rows.Add(new MenuRow("BACK", OpenShipUpgrades));
            Render();
        }

        private void PurchaseSelectedUpgrade()
        {
            _lastResultText = ShipUpgradeAdapter.Purchase(_terminal, _selectedUpgrade);
            if (IsPositiveShipUpgradePurchaseResult(_lastResultText))
                PlayShipUpgradePurchaseSound();
            _view = View.ShipUpgradeResult;
            _selected = 0;
            _top = 0;
            _rows.Clear();
            _rows.Add(new MenuRow("BACK", OpenShipUpgrades, accent: true));
            Render();
        }

        private void OpenTerminalPrompt()
        {
            TerminalNode node = null;
            if (_terminal.terminalNodes?.specialNodes != null)
            {
                if (_terminal.terminalNodes.specialNodes.Count > 13)
                    node = _terminal.terminalNodes.specialNodes[13];
                else if (_terminal.terminalNodes.specialNodes.Count > 1)
                    node = _terminal.terminalNodes.specialNodes[1];
            }

            OpenVanillaTerminalNode(node, "prompt");
        }

        private void OpenTerminalKeyword(string word)
        {
            TerminalNode node = _terminal?.terminalNodes?.allKeywords?
                .FirstOrDefault(keyword => keyword != null
                                           && !keyword.isVerb
                                           && string.Equals(keyword.word, word, StringComparison.OrdinalIgnoreCase))
                ?.specialKeywordResult;
            OpenVanillaTerminalNode(node, word);
        }

        private void OpenVanillaTerminalNode(TerminalNode node, string context)
        {
            RestoreTerminalTextStyle();
            IsActive = false;
            Active = null;

            try
            {
                if (node != null)
                    _terminal.LoadNewNode(node);
                else
                    TerminalBootstrap.Log?.LogWarning($"[Terminal] Could not find vanilla terminal node for {context}.");

                _terminal.screenText.interactable = true;
                _terminal.screenText.ActivateInputField();
                _terminal.screenText.Select();
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Terminal] Failed to open {context}: {e.Message}");
            }
        }

        private void Back()
        {
            switch (_view)
            {
                case View.Home:
                    CloseTerminal();
                    return;
                case View.Store:
                case View.FieldSupport:
                    OpenHome();
                    return;
                case View.FieldSupportStatus:
                case View.FieldSupportManual:
                case View.FieldSupportDiagnostic:
                case View.FieldSupportDiagnosticInfo:
                    OpenFieldSupport();
                    return;
                case View.ShipUpgrades:
                    if (!string.IsNullOrEmpty(_expandedShipUpgradeKey))
                    {
                        _expandedShipUpgradeKey = null;
                        _inlineShipUpgradeResultKey = null;
                        RebuildShipUpgradeRows();
                        Render();
                        return;
                    }

                    OpenHome();
                    return;
                case View.Moons:
                    if (_expandedMoonRouteIndex >= 0)
                    {
                        _expandedMoonRouteIndex = -1;
                        _inlineMoonResultRouteIndex = -1;
                        RebuildMoonRows();
                        Render();
                        return;
                    }

                    OpenHome();
                    return;
                case View.MoonDetail:
                case View.MoonConfirm:
                case View.MoonResult:
                    _view = View.Moons;
                    RebuildMoonRows();
                    Render();
                    return;
                case View.StoreItems:
                    OpenStore();
                    return;
                case View.StoreConfirm:
                case View.StoreResult:
                    OpenStoreCategory(_storeCategory);
                    return;
                case View.ShipUpgradeDetail:
                case View.ShipUpgradeResult:
                    OpenShipUpgrades();
                    return;
            }
        }

        private void CloseTerminal()
        {
            IsActive = false;
            RestoreTerminalTextStyle();
            Active = null;
            try
            {
                _terminal?.QuitTerminal();
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[Terminal] Quit failed: {e.Message}");
            }
        }

        private void MoveSelection(int direction)
        {
            if (_view == View.Moons)
            {
                MoveMoonMenuSelection(direction);
                Render();
                return;
            }

            if (_rows.Count == 0)
                return;

            int index = _selected;
            for (int i = 0; i < _rows.Count; i++)
            {
                index = (index + direction + _rows.Count) % _rows.Count;
                if (_rows[index].Enabled)
                {
                    _selected = index;
                    EnsureSelectionVisible();
                    Render();
                    return;
                }
            }
        }

        private void MovePage(int direction)
        {
            if (_view == View.Moons)
            {
                SwitchMoonMenuFocus(direction);
                Render();
                return;
            }

            if (_rows.Count == 0 || direction == 0)
                return;

            int visible = Mathf.Max(1, TerminalBootstrap.VisibleRows?.Value ?? 14);
            int maxTop = Mathf.Max(0, _rows.Count - visible);
            if (maxTop <= 0)
                return;

            int targetTop = Mathf.Clamp(_top + (direction * visible), 0, maxTop);
            if (targetTop == _top)
                return;

            _top = targetTop;

            int end = Mathf.Min(_rows.Count, _top + visible);
            int selected = FindEnabledRowInRange(_top, end);
            if (selected < 0)
                selected = direction > 0 ? FindNextEnabledRow(_top) : FindPreviousEnabledRow(end - 1);

            if (selected >= 0)
                _selected = selected;

            Render();
        }

        private int FindEnabledRowInRange(int start, int end)
        {
            start = Mathf.Clamp(start, 0, Mathf.Max(0, _rows.Count));
            end = Mathf.Clamp(end, start, _rows.Count);
            for (int i = start; i < end; i++)
            {
                if (_rows[i].Enabled)
                    return i;
            }

            return -1;
        }

        private int FindNextEnabledRow(int start)
        {
            start = Mathf.Clamp(start, 0, Mathf.Max(0, _rows.Count - 1));
            for (int i = start; i < _rows.Count; i++)
            {
                if (_rows[i].Enabled)
                    return i;
            }

            return -1;
        }

        private int FindPreviousEnabledRow(int start)
        {
            start = Mathf.Clamp(start, 0, Mathf.Max(0, _rows.Count - 1));
            for (int i = start; i >= 0; i--)
            {
                if (_rows[i].Enabled)
                    return i;
            }

            return -1;
        }

        private void CoerceSelection()
        {
            if (_view == View.Moons)
            {
                CoerceMoonMasterDetailSelection();
                return;
            }

            if (_rows.Count == 0)
            {
                _selected = 0;
                _top = 0;
                return;
            }

            _selected = Mathf.Clamp(_selected, 0, _rows.Count - 1);
            if (_rows[_selected].Enabled)
            {
                EnsureSelectionVisible();
                return;
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Enabled)
                {
                    _selected = i;
                    EnsureSelectionVisible();
                    return;
                }
            }

            _selected = 0;
            _top = 0;
        }

        private void EnsureSelectionVisible()
        {
            int visible = Mathf.Max(1, TerminalBootstrap.VisibleRows?.Value ?? 14);
            if (_selected < _top)
                _top = _selected;
            if (_selected >= _top + visible)
                _top = _selected - visible + 1;
            _top = Mathf.Clamp(_top, 0, Mathf.Max(0, _rows.Count - visible));
        }

        private void ApplyViewTextStyle()
        {
            if (_view == View.Moons)
                ApplyMoonMenuTextStyle();
            else
                RestoreTerminalTextStyle();
        }

        private void ApplyMoonMenuTextStyle()
        {
            TMP_Text textComponent = _terminal?.screenText?.textComponent;
            if (textComponent == null)
                return;

            CaptureTerminalTextStyle(textComponent);

            if (_originalTerminalFontSize > 0f)
                textComponent.fontSize = Mathf.Max(8f, _originalTerminalFontSize * MoonMenuFontScale);
            textComponent.lineSpacing = _originalTerminalLineSpacing + MoonMenuLineSpacingOffset;
            textComponent.richText = true;
            TerminalGlyphs.Probe(textComponent);
            TerminalFuelSprite.TryInstall(_terminal);
        }

        private void CaptureTerminalTextStyle(TMP_Text textComponent)
        {
            if (_terminalTextStyleCaptured || textComponent == null)
                return;

            _originalTerminalFontSize = textComponent.fontSize;
            _originalTerminalLineSpacing = textComponent.lineSpacing;
            _originalTerminalRichText = textComponent.richText;
            _originalTerminalSpriteAsset = textComponent.spriteAsset;
            _terminalTextStyleCaptured = true;
        }

        private void RestoreTerminalTextStyle()
        {
            TMP_Text textComponent = _terminal?.screenText?.textComponent;
            if (!_terminalTextStyleCaptured || textComponent == null)
                return;

            textComponent.fontSize = _originalTerminalFontSize;
            textComponent.lineSpacing = _originalTerminalLineSpacing;
            textComponent.richText = _originalTerminalRichText;
            textComponent.spriteAsset = _originalTerminalSpriteAsset;
            _terminalTextStyleCaptured = false;
        }

        private void Render()
        {
            if (!IsActive || _terminal == null || _terminal.screenText == null)
                return;

            ApplyViewTextStyle();
            CoerceSelection();

            string text = BuildText();
            try
            {
                _rendering = true;
                ApplyTerminalText(text);
            }
            finally
            {
                _rendering = false;
            }
        }

        private void ApplyTerminalText(string text)
        {
            text = text ?? string.Empty;
            _terminal.screenText.interactable = true;
            _terminal.screenText.text = text;
            _terminal.currentText = text;
            _terminal.textAdded = 0;
            _terminal.screenText.caretPosition = text.Length;
            _terminal.screenText.ActivateInputField();
            _terminal.screenText.Select();
        }

        private string BuildText()
        {
            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine(TerminalText.Header(GetTitle()));
            sb.AppendLine();

            switch (_view)
            {
                case View.Moons:
                    AppendContext(sb);
                    AppendMoonMasterDetail(sb);
                    return sb.ToString();
                case View.MoonDetail:
                    AppendMoonDetail(sb, confirm: false);
                    break;
                case View.MoonConfirm:
                    AppendMoonDetail(sb, confirm: true);
                    break;
                case View.MoonResult:
                    AppendMoonResult(sb);
                    break;
                case View.StoreConfirm:
                    AppendStoreConfirm(sb);
                    break;
                case View.StoreResult:
                    AppendResult(sb, _lastResultText);
                    break;
                case View.ShipUpgradeDetail:
                    AppendShipUpgradeDetail(sb);
                    break;
                case View.ShipUpgradeResult:
                    AppendResult(sb, _lastResultText);
                    break;
                default:
                    AppendContext(sb);
                    break;
            }

            AppendRows(sb);
            return sb.ToString();
        }

        private string GetTitle()
        {
            switch (_view)
            {
                case View.Home:
                    return TerminalBootstrap.MenuTitle?.Value ?? "MAIN TERMINAL";
                case View.Moons:
                case View.MoonDetail:
                case View.MoonConfirm:
                case View.MoonResult:
                    return "Moons";
                case View.Store:
                case View.StoreItems:
                case View.StoreConfirm:
                case View.StoreResult:
                    return "Store";
                case View.FieldSupport:
                case View.FieldSupportStatus:
                case View.FieldSupportManual:
                case View.FieldSupportDiagnostic:
                case View.FieldSupportDiagnosticInfo:
                    return "Field Support";
                case View.ShipUpgrades:
                case View.ShipUpgradeDetail:
                case View.ShipUpgradeResult:
                    return "Ship Upgrades";
                default:
                    return "Terminal";
            }
        }

        private void AppendContext(StringBuilder sb)
        {
            if (_view == View.Home)
            {
                sb.AppendLine(TerminalPalette.WhiteText("  " + $"CREDITS: ${(_terminal?.groupCredits ?? 0)}"));
                sb.AppendLine();
            }
            else if (_view == View.Moons)
            {
                // Nothing above the tables: the controls moved to a key-hint footer
                // under the detail zone, where they read as a status bar instead of as
                // an instruction sentence the crew has to re-read every visit.
            }
            else if (_view == View.Store)
            {
                sb.AppendLine(TerminalPalette.WhiteText("  " + $"CREDITS: ${(_terminal?.groupCredits ?? 0)}"));
                sb.AppendLine();
            }
            else if (_view == View.FieldSupport)
            {
                sb.AppendLine(TerminalPalette.WhiteText("  Defuse support desk."));
                sb.AppendLine();
            }
            else if (_view == View.FieldSupportDiagnostic)
            {
                AppendDefuseDiagnosticQuiz(sb);
            }
            else if (_view == View.FieldSupportDiagnosticInfo)
            {
                AppendFieldSupportText(sb, FieldSupportProvider.GetDefuseDiagnosticInfoText());
            }
            else if (_view == View.FieldSupportStatus)
            {
                AppendFieldSupportText(sb, FieldSupportProvider.GetStatusText());
            }
            else if (_view == View.FieldSupportManual)
            {
                AppendFieldSupportText(sb, FieldSupportProvider.GetDefuseManualText());
            }
            else if (_view == View.StoreItems)
            {
                sb.AppendLine(TerminalPalette.WhiteText("  " + $"CREDITS: ${(_terminal?.groupCredits ?? 0)}"));
                sb.AppendLine(TerminalPalette.WhiteText("  " + (_storeCategory?.ToUpperInvariant() ?? "ITEMS")));
                sb.AppendLine();
                sb.AppendLine(TerminalPalette.WhiteText("  " + TerminalText.FormatColumns(
                    Tuple.Create("ITEM", 34, string.Empty),
                    Tuple.Create("COST", 8, string.Empty))));
                sb.AppendLine(TerminalPalette.WhiteText("  " + new string('-', 44)));
                sb.AppendLine();
            }
            else if (_view == View.ShipUpgrades)
            {
                sb.AppendLine(TerminalPalette.WhiteText("  " + $"CREDITS: ${(_terminal?.groupCredits ?? 0)}"));
                sb.AppendLine(TerminalPalette.WhiteText("  Select a category, then choose a ship upgrade."));
                sb.AppendLine(TerminalPalette.WhiteText("  ENTER selects. ESC or BACKSPACE returns."));
                sb.AppendLine();
            }
        }

        private void AppendDefuseDiagnosticQuiz(StringBuilder sb)
        {
            sb.AppendLine(TerminalPalette.WhiteText("  Answer from on-site observations."));
            sb.AppendLine();

            AppendDiagnosticDraftLine(sb, "MARKING", _diagnosticMarking);
            AppendDiagnosticDraftLine(sb, "DISPLAY", _diagnosticDisplay);
            AppendDiagnosticDraftLine(sb, "TOTAL WIRES", _diagnosticTotalWires >= 0 ? _diagnosticTotalWires.ToString() : null);
            AppendDiagnosticDraftLine(sb, "COUNTS", BuildDiagnosticCountSummary());
            AppendDiagnosticDraftLine(sb, "WIRE ORDER", _diagnosticWireOrder.Count > 0 ? string.Join(", ", _diagnosticWireOrder.ToArray()) : null);

            sb.AppendLine();
            foreach (string line in TerminalText.Wrap(GetDefuseDiagnosticPrompt(), TerminalText.DetailWidth))
                sb.AppendLine(TerminalPalette.WhiteText("  " + line));

            if (!string.IsNullOrWhiteSpace(_diagnosticSubmitResult))
            {
                sb.AppendLine();
                foreach (string line in TerminalText.Wrap(_diagnosticSubmitResult, TerminalText.DetailWidth))
                    sb.AppendLine(TerminalPalette.WarningText("  " + line));
            }

            sb.AppendLine();
        }

        private void AppendDiagnosticDraftLine(StringBuilder sb, string label, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                value = "--";

            sb.AppendLine(TerminalPalette.WhiteText("  " + label + ": " + value));
        }

        private string BuildDiagnosticCountSummary()
        {
            if (_diagnosticRedCount < 0
                && _diagnosticBlueCount < 0
                && _diagnosticYellowCount < 0
                && _diagnosticGreenCount < 0
                && _diagnosticWhiteCount < 0
                && _diagnosticBlackCount < 0)
            {
                return null;
            }

            return "red " + FormatDiagnosticCount(_diagnosticRedCount)
                   + ", blue " + FormatDiagnosticCount(_diagnosticBlueCount)
                   + ", yellow " + FormatDiagnosticCount(_diagnosticYellowCount)
                   + ", green " + FormatDiagnosticCount(_diagnosticGreenCount)
                   + ", white " + FormatDiagnosticCount(_diagnosticWhiteCount)
                   + ", black " + FormatDiagnosticCount(_diagnosticBlackCount);
        }

        private static string FormatDiagnosticCount(int count)
        {
            return count < 0 ? "--" : count.ToString();
        }

        private string GetDefuseDiagnosticPrompt()
        {
            switch (_diagnosticStep)
            {
                case DiagnosticStepMarking:
                    return "Select the marking sticker printed on the case.";
                case DiagnosticStepDisplay:
                    return "Select the display text shown on the keypad screen.";
                case DiagnosticStepTotalWires:
                    return "Select the total number of visible wires.";
                case DiagnosticStepRedCount:
                case DiagnosticStepBlueCount:
                case DiagnosticStepYellowCount:
                case DiagnosticStepGreenCount:
                case DiagnosticStepWhiteCount:
                case DiagnosticStepBlackCount:
                    return "Select how many " + GetDiagnosticCountStepColor(_diagnosticStep) + " wire(s) are visible.";
                default:
                    if (IsDiagnosticWireOrderStep())
                    {
                        int slot = _diagnosticStep - DiagnosticStepWireOrderStart + 1;
                        return "Select the color of wire slot " + slot + " from left to right.";
                    }

                    if (IsDiagnosticReviewStep())
                        return "Review the diagnostic. Submit only when the report matches the case.";

                    return "Diagnostic ready for review.";
            }
        }

        private void AppendFieldSupportText(StringBuilder sb, string text)
        {
            foreach (string paragraph in (text ?? string.Empty).Replace("\r", string.Empty).Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(paragraph))
                {
                    sb.AppendLine();
                    continue;
                }

                foreach (string wrapped in TerminalText.Wrap(paragraph, TerminalText.DetailWidth))
                    sb.AppendLine(TerminalPalette.WhiteText("  " + wrapped));
            }

            sb.AppendLine();
        }

        private void AppendRows(StringBuilder sb)
        {
            int visible = Mathf.Max(1, TerminalBootstrap.VisibleRows?.Value ?? 14);
            int start = Mathf.Clamp(_top, 0, Mathf.Max(0, _rows.Count - 1));
            int end = Mathf.Min(_rows.Count, start + visible);

            for (int i = start; i < end; i++)
                sb.AppendLine(TerminalText.Row(_rows[i].Text, i == _selected, _rows[i].Enabled, _rows[i].Accent, _rows[i].Greyed, _rows[i].WhiteSelectable));

            if (_rows.Count > visible)
            {
                int page = (_top / visible) + 1;
                int pages = Mathf.CeilToInt((float)_rows.Count / visible);
                sb.AppendLine();
                sb.AppendLine(TerminalPalette.WhiteText("  " + $"Page {page}/{pages}    < LEFT / RIGHT >"));
            }
        }

        private void AppendMoonMasterDetail(StringBuilder sb)
        {
            CoerceMoonMasterDetailSelection();

            if (_constellations == null || _constellations.Count == 0)
            {
                sb.AppendLine(TerminalPalette.WhiteText(_hasHiddenLockedConstellations
                    ? "  NO CONSTELLATIONS UNLOCKED"
                    : "  NO CONSTELLATIONS FOUND"));
                return;
            }

            List<MoonPanelLine> moonLines = BuildMoonPanelLines(GetSelectedConstellation());
            if (_moonLayoutStandalone)
            {
                AppendMoonPanelLine(sb, new MoonPanelLine(
                    PadPanelText(FormatMoonPanelHeader(), MoonRouteTableWidth),
                    MoonPanelLineTone.Header));
                sb.AppendLine();
                foreach (MoonPanelLine line in moonLines)
                    AppendMoonPanelLine(sb, line);

                AppendMoonDetailZone(sb);
                return;
            }

            List<MoonPanelLine> constellationLines = BuildConstellationPanelLines();

            // One header row spans both panels, so the rail and the table read as two
            // columns of a single screen rather than as two stacked widgets. The layout
            // is fixed-width and always fits the terminal, so there is no stacked
            // fallback to fall back to.
            sb.Append(new string(' ', MoonPanelIndentWidth));
            sb.Append(TerminalPalette.ChromeText(PadPanelText(" SYSTEMS", MoonConstellationPanelWidth)));
            sb.Append(MoonPanelGap);
            sb.Append(TerminalPalette.ChromeText(PadPanelText(FormatMoonPanelHeader(), MoonRoutePanelWidth)));
            sb.AppendLine();

            // The table's first row lines up with the rail's first entry, one line below
            // the rail's top border.
            moonLines.Insert(0, new MoonPanelLine(new string(' ', MoonRoutePanelWidth), MoonPanelLineTone.Disabled));

            int lineCount = Math.Max(constellationLines.Count, moonLines.Count);
            for (int i = 0; i < lineCount; i++)
            {
                MoonPanelLine left = i < constellationLines.Count
                    ? constellationLines[i]
                    : new MoonPanelLine(new string(' ', MoonConstellationPanelWidth), MoonPanelLineTone.Disabled);
                MoonPanelLine right = i < moonLines.Count
                    ? moonLines[i]
                    : new MoonPanelLine(new string(' ', MoonRoutePanelWidth), MoonPanelLineTone.Disabled);

                sb.Append(new string(' ', MoonPanelIndentWidth));
                sb.Append(ColorMoonPanelLine(left));
                sb.Append(MoonPanelGap);
                sb.Append(ColorMoonPanelLine(right));
                sb.AppendLine();
            }

            AppendMoonDetailZone(sb);
        }

        private void AppendMoonPanelLine(StringBuilder sb, MoonPanelLine line)
        {
            sb.Append(new string(' ', MoonPanelIndentWidth));
            sb.Append(ColorMoonPanelLine(line));
            sb.AppendLine();
        }

        /// <summary>
        /// The ruled detail zone plus the key-hint footer that closes the screen.
        /// </summary>
        private void AppendMoonDetailZone(StringBuilder sb)
        {
            sb.AppendLine();
            foreach (MoonPanelLine boxLine in BuildMoonDetailBoxLines())
                AppendMoonPanelLine(sb, boxLine);

            sb.Append(new string(' ', MoonPanelIndentWidth));
            sb.Append(BuildMoonKeyHintFooter());
            sb.AppendLine();
        }

        /// <summary>
        /// Keys read as keys and verbs recede, so the footer scans as a legend instead
        /// of as a sentence. Standalone mode has no second panel to switch to.
        /// </summary>
        private string BuildMoonKeyHintFooter()
        {
            var footer = new StringBuilder();
            footer.Append("  ");
            footer.Append(TerminalPalette.WhiteText(TerminalGlyphs.ArrowUp + TerminalGlyphs.ArrowDown));
            footer.Append(TerminalPalette.ChromeText(" move   "));
            if (!_moonLayoutStandalone)
            {
                footer.Append(TerminalPalette.WhiteText(TerminalGlyphs.FocusLeft + TerminalGlyphs.FocusRight));
                footer.Append(TerminalPalette.ChromeText(" panel   "));
            }

            footer.Append(TerminalPalette.WhiteText("ENTER"));
            footer.Append(TerminalPalette.ChromeText(" route   "));
            footer.Append(TerminalPalette.WhiteText("ESC"));
            footer.Append(TerminalPalette.ChromeText(" back"));
            return footer.ToString();
        }

        private List<MoonPanelLine> BuildConstellationPanelLines()
        {
            // The rail is a drawn box: its border is what tells the eye where the systems
            // column stops, now that the shared header row sits above both panels and no
            // longer labels them separately.
            var lines = new List<MoonPanelLine> { BuildRailBorder(RailBorder.Top) };

            if (_constellations == null || _constellations.Count == 0)
            {
                lines.Add(BuildRailEntryLine(
                    _hasHiddenLockedConstellations ? "None unlocked" : "No route data",
                    false,
                    MoonPanelLineTone.Disabled));
                lines.Add(BuildRailBorder(RailBorder.Bottom));
                return lines;
            }

            for (int i = 0; i < _constellations.Count; i++)
            {
                ConstellationInfo constellation = _constellations[i];
                bool selected = i == _selectedConstellationIndex;
                MoonPanelLineTone tone = !CanSelectConstellation(constellation)
                    ? MoonPanelLineTone.Disabled
                    : selected && _moonMenuFocus == MoonMenuFocus.Constellations
                        ? MoonPanelLineTone.Selected
                        : MoonPanelLineTone.Normal;

                lines.Add(BuildRailEntryLine(FormatConstellationEntryName(constellation), selected, tone));

                // Selling scrap is the one destination every crew needs to find, so the
                // Company system is fenced off from the ordinary travel destinations
                // instead of being the first row of an undifferentiated list. Inside a
                // box that fence is a tee'd rule, not a run of dashes.
                if (MoonDataProvider.IsCompanyConstellation(constellation) && i + 1 < _constellations.Count)
                    lines.Add(BuildRailBorder(RailBorder.Divider));
            }

            lines.Add(BuildRailBorder(RailBorder.Bottom));
            return lines;
        }

        private enum RailBorder
        {
            Top,
            Divider,
            Bottom,
        }

        private static MoonPanelLine BuildRailBorder(RailBorder kind)
        {
            string left;
            string right;
            switch (kind)
            {
                case RailBorder.Top:
                    left = TerminalGlyphs.BoxTopLeft;
                    right = TerminalGlyphs.BoxTopRight;
                    break;
                case RailBorder.Divider:
                    left = TerminalGlyphs.BoxTeeLeft;
                    right = TerminalGlyphs.BoxTeeRight;
                    break;
                default:
                    left = TerminalGlyphs.BoxBottomLeft;
                    right = TerminalGlyphs.BoxBottomRight;
                    break;
            }

            return new MoonPanelLine(
                TerminalPalette.ChromeText(left + TerminalGlyphs.Rule(MoonRailContentWidth) + right),
                MoonPanelLineTone.Raw);
        }

        /// <summary>
        /// One boxed rail entry. The border is chrome and the entry text keeps its own
        /// tone, so the two are emitted as separate coloured runs; width is measured on
        /// the plain name before any of that markup exists.
        /// </summary>
        private MoonPanelLine BuildRailEntryLine(string name, bool selected, MoonPanelLineTone tone)
        {
            string marker = selected ? TerminalGlyphs.SelectionLeft : " ";
            // The focus arrow only appears while the rail is the panel the keys drive.
            string focus = selected && _moonMenuFocus == MoonMenuFocus.Constellations
                ? TerminalGlyphs.FocusLeft
                : " ";
            // Plain text first: the entry is padded to the rail's inner width before a
            // single colour tag is added, so the border always lands in the same column.
            string body = marker
                + TerminalFuelSprite.PadRightVisible(
                    TerminalText.Trim(name ?? string.Empty, MoonRailNameWidth),
                    MoonRailNameWidth)
                + focus;

            return new MoonPanelLine(
                TerminalPalette.ChromeText(TerminalGlyphs.BoxVertical)
                    + TerminalPalette.Colorize(body, ToneColor(tone))
                    + TerminalPalette.ChromeText(TerminalGlyphs.BoxVertical),
                MoonPanelLineTone.Raw);
        }

        private static string ToneColor(MoonPanelLineTone tone)
        {
            switch (tone)
            {
                case MoonPanelLineTone.Header:
                    return TerminalPalette.Chrome;
                case MoonPanelLineTone.Selected:
                    return TerminalPalette.White;
                case MoonPanelLineTone.Disabled:
                    return TerminalPalette.Grey;
                case MoonPanelLineTone.Warning:
                    return TerminalPalette.Warning;
                default:
                    return TerminalPalette.Accent;
            }
        }

        private List<MoonPanelLine> BuildMoonPanelLines(ConstellationInfo constellation)
        {
            // No constellation title here: the rail already names it, and the detail
            // box repeats it whenever the rail has focus.
            int width = MoonRouteTableWidth;
            var lines = new List<MoonPanelLine>();

            if (constellation == null)
            {
                lines.Add(new MoonPanelLine(PadPanelText(" Select a constellation.", width), MoonPanelLineTone.Disabled));
                return lines;
            }

            if (!constellation.Unlocked)
            {
                lines.Add(new MoonPanelLine(PadPanelText(" Constellation locked.", width), MoonPanelLineTone.Disabled));
                return lines;
            }

            if (constellation.Routes == null || constellation.Routes.Count == 0)
            {
                lines.Add(new MoonPanelLine(PadPanelText(" No moon routes found.", width), MoonPanelLineTone.Disabled));
                return lines;
            }

            for (int i = 0; i < constellation.Routes.Count; i++)
            {
                MoonRouteInfo route = constellation.Routes[i];
                bool selected = i == _selectedMoonIndex && _moonMenuFocus == MoonMenuFocus.Moons;
                bool current = MoonDataProvider.IsCurrentRoute(route);

                // A selected row stays one uniform white block: per-cell colour would
                // fight the highlight. Everything else is coloured cell by cell.
                if (selected)
                {
                    lines.Add(BuildSelectedMoonRow(
                        PadPanelText(FormatMoonPanelRouteLine(route, current, false), width)));
                    continue;
                }

                // The current route keeps its [brackets] but stays accent-coloured:
                // white is reserved for the highlight so the two never compete.
                lines.Add(new MoonPanelLine(
                    FormatMoonPanelRouteLine(route, current, true),
                    MoonPanelLineTone.Raw));
            }

            return lines;
        }

        /// <summary>
        /// The entry's plain name. The brackets are gone from the ordinary entries - the
        /// box border and the selection marker carry that job now - and survive only on
        /// the constellation the ship is actually parked in.
        /// </summary>
        private string FormatConstellationEntryName(ConstellationInfo constellation)
        {
            string displayName = (constellation?.Name ?? "UNKNOWN").ToUpperInvariant();
            return IsCurrentConstellation(constellation)
                ? "[" + TerminalText.Trim(displayName, MoonRailNameWidth - 2) + "]"
                : displayName;
        }

        /// <summary>
        /// Column labels for the route table. The leading space is the selection marker's
        /// reserved column, so the labels sit over the cells they name.
        /// </summary>
        private string FormatMoonPanelHeader()
        {
            string header = new string(' ', MoonRouteMarkerWidth)
                + "MOON".PadRight(MoonRouteNameWidth)
                + " "
                + "WEATHER".PadRight(MoonWeatherColumnWidth)
                + " "
                + "CONTRACT".PadRight(MoonContractColumnWidth)
                + " "
                + "RISK".PadRight(MoonRiskColumnWidth);

            return MoonCostColumnVisible
                ? header + " " + "COST".PadLeft(MoonCostColumnWidth)
                : header;
        }

        /// <summary>
        /// The highlighted route row. The background tint is a TMP &lt;mark&gt; tag, which
        /// the vanilla terminal's TMP_InputField may or may not honour, so the row is
        /// *also* fenced by edge markers and printed in white. If the tag is ignored the
        /// row still reads as selected; the tag is pure markup and never enters the
        /// width arithmetic, which already ran on the plain text passed in here.
        /// </summary>
        private static MoonPanelLine BuildSelectedMoonRow(string plainRow)
        {
            string body = plainRow ?? string.Empty;
            int markerRoom = MoonRouteMarkerWidth;
            string inner = body.Length > markerRoom * 2
                ? body.Substring(markerRoom, body.Length - (markerRoom * 2))
                : body;

            string marked = "<mark=" + TerminalPalette.SelectionMark + ">"
                + TerminalPalette.WhiteText(TerminalGlyphs.SelectionLeft + inner + TerminalGlyphs.SelectionRight)
                + "</mark>";
            return new MoonPanelLine(marked, MoonPanelLineTone.Raw);
        }

        /// <summary>
        /// One route row. All padding is measured on the plain cell text, so the
        /// coloured variant lines up byte for byte with the uncoloured one.
        /// </summary>
        private string FormatMoonPanelRouteLine(MoonRouteInfo route, bool current, bool colorize)
        {
            int nameWidth = MoonRouteNameWidth;
            string routeName = route?.DisplayName ?? "Unknown";
            if (current)
                routeName = "[" + TerminalText.Trim(routeName, nameWidth - 2) + "]";

            string routeCell = TerminalText.Trim(routeName, nameWidth).PadRight(nameWidth);
            string weather = MoonDataProvider.FormatWeather(route?.Level);
            string weatherCell = TerminalText.Trim(weather, MoonWeatherColumnWidth).PadRight(MoonWeatherColumnWidth);
            string contractCell = TerminalText.Trim(MoonDataProvider.GetContractShortName(route), MoonContractColumnWidth)
                .PadRight(MoonContractColumnWidth);
            TerminalFuelQuote fuel = ShipFuelAdapter.GetQuote(route, GetConstellationForRoute(route));
            string riskCell = FormatRiskCell(route, fuel, colorize);
            string costCell = MoonCostColumnVisible
                ? FormatRouteCostCell(route)
                : null;

            if (colorize)
            {
                routeCell = TerminalPalette.Colorize(routeCell, TerminalPalette.Accent);
                weatherCell = TerminalPalette.Colorize(
                    weatherCell,
                    MoonDataProvider.IsFlaggedWeather(weather) ? TerminalPalette.Warning : TerminalPalette.Accent);
                contractCell = TerminalPalette.Colorize(contractCell, TerminalPalette.Accent);
                if (costCell != null)
                    costCell = TerminalPalette.Colorize(costCell, TerminalPalette.Accent);
            }

            // Both marker columns are blank here. The selected row is rebuilt by
            // BuildSelectedMoonRow, which swaps those two columns for the edge markers;
            // reserving them on every row is what stops the table shifting sideways.
            string edge = new string(' ', MoonRouteMarkerWidth);
            string line = edge + routeCell + " " + weatherCell + " " + contractCell + " " + riskCell;
            return (costCell == null ? line : line + " " + costCell) + edge;
        }

        private static string FormatRouteCostCell(MoonRouteInfo route)
        {
            // The route already under the ship is free everywhere else - detail box,
            // legacy detail page, AttemptRoute - so the table must not quote a price.
            int price = MoonDataProvider.IsCurrentRoute(route) ? 0 : route?.Price ?? 0;
            return (price > 0 ? "$" + price : string.Empty).PadLeft(MoonCostColumnWidth);
        }

        /// <summary>
        /// Persistent detail box drawn full-width under both panels. It redraws on
        /// every selection change, and describes whichever panel currently has focus.
        /// </summary>
        private List<MoonPanelLine> BuildMoonDetailBoxLines()
        {
            var lines = new List<MoonPanelLine> { BuildBoxRule() };

            if (!_moonLayoutStandalone && _moonMenuFocus == MoonMenuFocus.Constellations)
                AppendConstellationBoxBody(lines, GetSelectedConstellation());
            else
                AppendMoonBoxBody(lines, GetSelectedMoonRoute());

            lines.Add(BuildBoxRule());
            return lines;
        }

        private void AppendMoonBoxBody(List<MoonPanelLine> lines, MoonRouteInfo route)
        {
            if (route == null)
            {
                lines.Add(BuildBoxLine(("Select a moon route.", TerminalPalette.Grey)));
                return;
            }

            string risk = MoonDataProvider.FormatRisk(route.Level);
            string weather = MoonDataProvider.FormatWeather(route.Level);
            string weatherColor = MoonDataProvider.IsFlaggedWeather(weather)
                ? TerminalPalette.Warning
                : TerminalPalette.Accent;

            // One title line: the moon and the job it is offering are the same decision,
            // so the contract no longer gets a CONTRACT-prefixed line of its own.
            string trailing = "RISK " + risk + "  " + weather;
            string moonTitle = TrimTitleForBox(
                route.DisplayName.ToUpperInvariant()
                    + " " + TerminalGlyphs.EmDash + " "
                    + MoonDataProvider.GetContractTitle(route).ToUpperInvariant(),
                trailing);
            lines.Add(BuildBoxLine(
                (moonTitle, TerminalPalette.White),
                (BuildBoxGap(moonTitle.Length, trailing), null),
                ("RISK ", TerminalPalette.Chrome),
                (risk, TerminalPalette.RiskTier(risk)),
                ("  ", null),
                (weather, weatherColor)));
            lines.Add(BuildBoxLine());

            // What the crew has to do, then what the site is like. The brief comes first
            // because it is the part that changes the answer.
            AppendContractBoxLines(lines, route);
            lines.Add(BuildBoxLine());

            foreach (string wrapped in WrapForBox(route.Level?.LevelDescription, MoonDetailDescriptionLines))
                lines.Add(BuildBoxLine((wrapped, TerminalPalette.Accent)));

            TerminalFuelQuote fuel = ShipFuelAdapter.GetQuote(route, GetConstellationForRoute(route));
            bool fuelSystemEnabled = ShipFuelAdapter.IsFuelSystemEnabled();
            bool showFuelData = fuelSystemEnabled && fuel.FuelSystemAvailable;
            // The row markers no longer carry a legend line, so name the features here.
            // SITE survives the master toggle because LUCKY-8 is not fuel data, and it is
            // not gated on the per-route quote either: whether the quote resolved is a
            // property of the route you happen to be on, and letting it decide the line's
            // presence would shift the footer as you arrow down the table.
            string features = BuildRouteFeatureSummary(route, fuel);
            bool showSite = !string.IsNullOrEmpty(features);
            // The route price lost its home when the contract title merged into the
            // header, so it shares the SITE line - the one trailing line that always has
            // slack. Presence is decided by table-level state (does ANY visible route
            // cost credits?) rather than by this route's own price, so arrowing from a
            // priced route onto the free current one leaves the box the same height; the
            // cost segment simply renders blank there.
            int price = Mathf.Max(0, route.Price);
            bool charged = price > 0 && !MoonDataProvider.IsCurrentRoute(route);
            bool showSiteCostLine = showSite || _moonRoutesArePriced;

            // No spacer when the fuel section and the SITE/COST line all render nothing;
            // otherwise AppendMoonBoxStatus's own spacer doubles up.
            if (fuelSystemEnabled || showSiteCostLine)
                lines.Add(BuildBoxLine());

            if (!showFuelData)
            {
                // Fuel disabled by the host renders nothing here, not a diagnostic.
                if (fuelSystemEnabled)
                    lines.Add(BuildBoxLine(("Fuel data unavailable.", TerminalPalette.Grey)));
            }
            else
            {
                string cost = (fuel.IsCurrentConstellation
                        ? "in orbit"
                        : "jump " + FormatFuelAmount(fuel.EntryFuelCost))
                    + " + land " + FormatFuelAmount(fuel.MoonFuelCost)
                    + " = " + FormatFuelAmount(fuel.TotalFuelCost);
                string tank = FormatFuelAmount(Mathf.Max(0f, fuel.FuelAfterRoute))
                    + "/" + FormatFuelAmount(fuel.FuelCapacity);

                lines.Add(BuildBoxLine(
                    ("FUEL ", TerminalPalette.Chrome),
                    (cost, fuel.IsAffordable ? TerminalPalette.Accent : TerminalPalette.Warning),
                    (BuildBoxGap(5 + cost.Length + 5, tank), null),
                    ("TANK ", TerminalPalette.Chrome),
                    (tank, TerminalPalette.Accent)));
            }

            if (showSiteCostLine)
            {
                string site = showSite ? features : string.Empty;
                string priceText = charged ? "$" + price : string.Empty;
                int consumed = showSite ? 5 + site.Length : 0;
                lines.Add(BuildBoxLine(
                    (showSite ? "SITE " : null, TerminalPalette.Chrome),
                    (showSite ? site : null, TerminalPalette.Accent),
                    (charged ? BuildBoxGap(consumed + 5, priceText) : null, null),
                    (charged ? "COST " : null, TerminalPalette.Chrome),
                    (charged ? priceText : null, TerminalPalette.Accent)));
            }

            AppendMoonBoxStatus(lines, route);
        }

        /// <summary>
        /// Routing is a two-step ENTER (preview, then confirm). The box is the only
        /// place that reports which step you are on, so it must always render last.
        /// </summary>
        private void AppendMoonBoxStatus(List<MoonPanelLine> lines, MoonRouteInfo route)
        {
            if (_inlineMoonResultRouteIndex == route.RouteIndex && !string.IsNullOrWhiteSpace(_lastResultText))
            {
                lines.Add(BuildBoxLine());
                foreach (string wrapped in TerminalText.Wrap(_lastResultText, MoonDetailBoxContentWidth).Take(2))
                    lines.Add(BuildBoxLine((wrapped, TerminalPalette.White)));
                return;
            }

            if (_expandedMoonRouteIndex != route.RouteIndex)
                return;

            lines.Add(BuildBoxLine());
            lines.Add(BuildBoxLine((MoonDataProvider.IsCurrentRoute(route)
                ? "CURRENT ROUTE"
                : "ENTER AGAIN TO CONFIRM ROUTE", TerminalPalette.White)));
        }

        private void AppendConstellationBoxBody(List<MoonPanelLine> lines, ConstellationInfo constellation)
        {
            if (constellation == null)
            {
                lines.Add(BuildBoxLine(("Select a constellation.", TerminalPalette.Grey)));
                return;
            }

            int moonCount = constellation.Routes?.Count ?? 0;
            string status = IsCurrentConstellation(constellation)
                ? "IN ORBIT"
                : constellation.Unlocked ? "UNLOCKED" : "LOCKED";
            string count = moonCount + (moonCount == 1 ? " MOON" : " MOONS");

            string trailing = count + "   " + status;
            string title = TrimTitleForBox((constellation.Name ?? "UNKNOWN").ToUpperInvariant(), trailing);
            lines.Add(BuildBoxLine(
                (title, TerminalPalette.White),
                (BuildBoxGap(title.Length, trailing), null),
                (count, TerminalPalette.Accent),
                ("   ", null),
                (status, TerminalPalette.Accent)));
            lines.Add(BuildBoxLine());

            if (!constellation.Unlocked)
            {
                lines.Add(BuildBoxLine(("This constellation has not been unlocked yet.", TerminalPalette.Grey)));
                return;
            }

            string entry;
            if (!ShipFuelAdapter.IsFuelSystemEnabled())
                entry = IsCurrentConstellation(constellation) ? "Already in orbit." : string.Empty;
            else
                entry = IsCurrentConstellation(constellation)
                    ? "Already in orbit - no jump cost from here."
                    : "Jumping here spends " + FormatFuelAmount(GetConstellationEntryFuelCost(constellation))
                        + "% of the tank, before each moon's landing cost.";
            if (MoonDataProvider.IsCompanyConstellation(constellation))
                entry = ("Sell scrap to the Company here. " + entry).TrimEnd();

            // Always two lines, even when fuel is disabled and there is nothing to say:
            // WrapForBox pads, and the box must not change height between selections.
            foreach (string wrapped in WrapForBox(entry, 2))
                lines.Add(BuildBoxLine((wrapped, TerminalPalette.Accent)));

            if (moonCount == 0)
                return;

            lines.Add(BuildBoxLine());
            string roster = string.Join(", ", constellation.Routes.Select(r => r.DisplayName));
            foreach (string wrapped in WrapForBox(roster, 2))
                lines.Add(BuildBoxLine((wrapped, TerminalPalette.Accent)));
        }

        /// <summary>
        /// What the crew actually has to do. The contract's title and its price both moved
        /// out - the title into the zone's header line beside the moon name, the price onto
        /// the SITE/COST line - so all that is left here is the brief itself, at a fixed
        /// line count so the zone never changes height between selections.
        /// </summary>
        private void AppendContractBoxLines(List<MoonPanelLine> lines, MoonRouteInfo route)
        {
            string description = TerminalText.SquashWhitespace(MoonDataProvider.GetContractGameplayDescription(route));
            foreach (string wrapped in WrapForBox(description, MoonDetailContractLines, true))
                lines.Add(BuildBoxLine((wrapped, TerminalPalette.Accent)));
        }

        private static string BuildRouteFeatureSummary(MoonRouteInfo route, TerminalFuelQuote fuel)
        {
            var features = new List<string>(2);
            if (fuel.HasFuelSource)
                features.Add("oil refinery (" + ShipFuelAdapter.GetFuelSourceFillCount() + " pumps)");
            if (route != null && Y4NGZCompany.Core.RouteMarkers.IsActive("lucky8", route.RouteIndex))
                features.Add("LUCKY-8");

            return features.Count == 0
                ? string.Empty
                : TerminalText.Trim(string.Join(", ", features), MoonDetailBoxContentWidth - 5);
        }

        /// <summary>
        /// Wraps to the box's content width and always yields exactly
        /// <paramref name="maxLines"/> lines so the box never changes height. With
        /// <paramref name="markTruncation"/> the last line ends in an ellipsis when
        /// the text did not fit, so a cut sentence reads as cut rather than as the
        /// whole brief. Text that fits is left untouched.
        /// </summary>
        private static IEnumerable<string> WrapForBox(string text, int maxLines, bool markTruncation = false)
        {
            List<string> all = TerminalText.Wrap(text, MoonDetailBoxContentWidth).ToList();
            List<string> wrapped = all.Take(maxLines).ToList();
            if (markTruncation && all.Count > maxLines && wrapped.Count > 0)
                wrapped[wrapped.Count - 1] = AppendEllipsis(wrapped[wrapped.Count - 1]);

            while (wrapped.Count < maxLines)
                wrapped.Add(string.Empty);
            return wrapped;
        }

        /// <summary>Appends "..." to a box line, freeing room for it if needed.</summary>
        private static string AppendEllipsis(string line)
        {
            string body = (line ?? string.Empty).TrimEnd();
            if (body.Length + 3 > MoonDetailBoxContentWidth)
                body = body.Substring(0, Mathf.Max(0, MoonDetailBoxContentWidth - 3)).TrimEnd();

            return body + "...";
        }

        /// <summary>
        /// Trims a box title so the right-aligned <paramref name="trailing"/> group
        /// always fits, leaving at least one space between the two.
        /// </summary>
        private static string TrimTitleForBox(string title, string trailing)
        {
            int room = Mathf.Max(1, MoonDetailBoxContentWidth - (trailing?.Length ?? 0) - 1);
            return TerminalText.Trim(title ?? string.Empty, room);
        }

        private static string BuildBoxGap(int consumed, string trailing)
        {
            return new string(' ', Mathf.Max(1, MoonDetailBoxContentWidth - consumed - (trailing?.Length ?? 0)));
        }

        private static MoonPanelLine BuildBoxRule()
        {
            // A full-width rule, not a boxed corner: dropping the side borders is what
            // gives the detail zone the four extra columns the header line needs.
            return new MoonPanelLine(
                TerminalPalette.ChromeText(TerminalGlyphs.Rule(MoonDetailBoxWidth)),
                MoonPanelLineTone.Raw);
        }

        /// <summary>
        /// Builds one bordered row. Padding is measured on the plain text before any
        /// colour markup is applied, so per-segment colouring cannot break alignment.
        /// </summary>
        private static MoonPanelLine BuildBoxLine(params (string Text, string Color)[] parts)
        {
            var body = new StringBuilder();
            int used = 0;
            foreach ((string Text, string Color) part in parts ?? Array.Empty<(string, string)>())
            {
                if (string.IsNullOrEmpty(part.Text))
                    continue;

                int room = MoonDetailBoxContentWidth - used;
                if (room <= 0)
                    break;

                string text = part.Text.Length > room ? part.Text.Substring(0, room) : part.Text;
                body.Append(TerminalPalette.Colorize(text, part.Color));
                used += text.Length;
            }

            return new MoonPanelLine(
                new string(' ', MoonDetailIndentWidth)
                    + body
                    + new string(' ', Mathf.Max(0, MoonDetailBoxContentWidth - used)),
                MoonPanelLineTone.Raw);
        }

        private static string PadPanelText(string content, int width)
        {
            int contentWidth = Mathf.Max(1, width);
            return TerminalFuelSprite.PadRightVisible(content ?? string.Empty, contentWidth);
        }

        private static string ColorMoonPanelLine(MoonPanelLine line)
        {
            // Chrome recedes: panel titles, column labels and rules are scaffolding, so
            // white can stay reserved for "what am I pointed at".
            return line.Tone == MoonPanelLineTone.Raw
                ? line.Text
                : TerminalPalette.Colorize(line.Text, ToneColor(line.Tone));
        }

        private void AppendMoonDetail(StringBuilder sb, bool confirm)
        {
            MoonRouteInfo route = _selectedMoon;
            if (route == null)
            {
                sb.AppendLine(TerminalPalette.WhiteText("  Route unavailable."));
                sb.AppendLine();
                return;
            }

            sb.AppendLine(TerminalPalette.WhiteText("  " + route.DisplayName.ToUpperInvariant()));
            string detailWeather = MoonDataProvider.FormatWeather(route.Level);
            string detailWeatherText = MoonDataProvider.IsFlaggedWeather(detailWeather)
                ? TerminalPalette.WarningText(detailWeather)
                : TerminalPalette.WhiteText(detailWeather);
            sb.AppendLine(TerminalPalette.WhiteText("  WEATHER: ") + detailWeatherText + TerminalPalette.WhiteText("    RISK: " + MoonDataProvider.FormatRisk(route.Level)));
            sb.AppendLine(TerminalPalette.WhiteText("  CONTRACT: " + MoonDataProvider.GetContractTitle(route) + " (" + MoonDataProvider.GetContractLabel(route) + ")"));
            if (route.Price > 0 && !MoonDataProvider.IsCurrentRoute(route))
                sb.AppendLine(TerminalPalette.WhiteText("  COST: $" + route.Price));
            if (MoonDataProvider.IsCurrentRoute(route))
                sb.AppendLine(TerminalPalette.WhiteText("  [CURRENT ROUTE]"));

            TerminalFuelQuote fuel = ShipFuelAdapter.GetQuote(route, GetConstellationForRoute(route));
            if (fuel.FuelSystemAvailable)
            {
                sb.AppendLine(TerminalPalette.WhiteText("  FUEL COST: " + FormatFuelAmount(fuel.TotalFuelCost)
                    + "    AFTER ROUTE: " + FormatFuelAmount(Mathf.Max(0f, fuel.FuelAfterRoute))
                    + "/" + FormatFuelAmount(fuel.FuelCapacity)));
                sb.AppendLine(TerminalPalette.WhiteText("  Constellation routing: "
                    + (fuel.IsCurrentConstellation ? "in orbit" : FormatFuelAmount(fuel.EntryFuelCost))));
                sb.AppendLine(TerminalPalette.WhiteText("  Moon routing: " + FormatFuelAmount(fuel.MoonFuelCost)));
                if (fuel.HasFuelSource)
                {
                    sb.AppendLine(TerminalPalette.WhiteText("  Oil refinery detected"));
                    sb.AppendLine(TerminalPalette.WhiteText("  Pump required. Capacity: " + ShipFuelAdapter.GetFuelSourceFillCount()
                        + " pumps, +" + ShipFuelAdapter.GetFilledPumpFuelAmount() + " fuel each."));
                }
            }
            else if (ShipFuelAdapter.IsFuelSystemEnabled())
            {
                sb.AppendLine(TerminalPalette.WhiteText("  Fuel data unavailable."));
            }

            sb.AppendLine(TerminalPalette.WhiteText("  " + new string('-', 64)));

            foreach (string line in TerminalText.Wrap(route.Level?.LevelDescription, TerminalText.DetailWidth))
                sb.AppendLine(TerminalPalette.WhiteText("  " + line));

            sb.AppendLine(TerminalPalette.WhiteText("  " + new string('-', 64)));
            foreach (string line in TerminalText.Wrap(MoonDataProvider.GetContractBriefing(route), TerminalText.DetailWidth))
                sb.AppendLine(TerminalPalette.WhiteText("  " + line));

            string art = MoonDataProvider.GetContractArt(route);
            if (!string.IsNullOrWhiteSpace(art))
            {
                sb.AppendLine();
                foreach (string line in art.Split(new[] { '\n' }, StringSplitOptions.None))
                    sb.AppendLine(TerminalPalette.WhiteText("      " + line));
            }

            sb.AppendLine();
            if (confirm)
            {
                if (fuel.FuelSystemAvailable)
                    sb.AppendLine(TerminalPalette.WhiteText("  Confirm route change and reserve ship fuel."));
                else
                    sb.AppendLine(TerminalPalette.WhiteText("  Confirm route change."));
            }
            sb.AppendLine();
        }

        private void AppendMoonResult(StringBuilder sb)
        {
            AppendResult(sb, _lastResultText);
            sb.AppendLine(TerminalPalette.WhiteText("  " + $"CREDITS: ${(_terminal?.groupCredits ?? 0)}"));
            sb.AppendLine();
        }

        private void AppendStoreConfirm(StringBuilder sb)
        {
            ShopItem item = _selectedShopItem;
            if (item == null)
            {
                sb.AppendLine(TerminalPalette.WhiteText("  Item unavailable."));
                sb.AppendLine();
                return;
            }

            sb.AppendLine(TerminalPalette.WhiteText("  " + ToTitleCase(item.Name)));
            sb.AppendLine(TerminalPalette.WhiteText("  TYPE: " + item.Category));
            sb.AppendLine(TerminalPalette.WhiteText("  COST: $" + item.Price));
            sb.AppendLine(TerminalPalette.WhiteText("  CREDITS: $" + (_terminal?.groupCredits ?? 0)));
            if (IsFuelPumpItem(item))
            {
                sb.AppendLine();
                sb.AppendLine(TerminalPalette.WhiteText("  Use on moons with detected oil refineries."));
                sb.AppendLine(TerminalPalette.WhiteText("  Deposit filled pumps in the fuel chute."));
                sb.AppendLine(TerminalPalette.WhiteText("  Source capacity: " + ShipFuelAdapter.GetFuelSourceFillCount()
                    + " pumps. Filled pump: +" + ShipFuelAdapter.GetFilledPumpFuelAmount() + " fuel."));
            }
            sb.AppendLine();
        }

        private static string FormatStoreRow(ShopItem item)
        {
            string name = TerminalText.Trim(ToTitleCase(item?.Name), 34).PadRight(34);
            string price = ("$" + (item?.Price ?? 0)).PadLeft(8);
            return name + "  " + price;
        }

        private static string FormatShipUpgradeRow(ShipUpgradeRow upgrade)
        {
            if (upgrade == null)
                return "UNKNOWN";

            string title = TerminalText.Trim(upgrade.Title, 30).PadRight(30);
            return title + " " + BuildShipUpgradeListStatus(upgrade);
        }

        private static string BuildShipUpgradeListStatus(ShipUpgradeRow upgrade)
        {
            if (upgrade == null)
                return string.Empty;

            if (upgrade.IsVehicle && !upgrade.Available)
                return "BUSY";

            if (upgrade.Available)
                return "$" + upgrade.Cost;

            if (upgrade.Level > 0)
                return upgrade.MaxLevel > 1 ? $"LVL {upgrade.Level}/{upgrade.MaxLevel}" : "INSTALLED";

            return "LOCKED";
        }

        private static string BuildShipUpgradeDetailStatus(ShipUpgradeRow upgrade)
        {
            if (upgrade == null)
                return "Unavailable";

            if (upgrade.IsVehicle && !upgrade.Available)
                return "Delivery busy";

            if (upgrade.Available)
                return upgrade.Level > 0 ? $"Level {upgrade.Level}/{upgrade.MaxLevel}; upgrade available" : "Ready";

            if (upgrade.Level > 0)
                return upgrade.MaxLevel > 1 ? $"Installed {upgrade.Level}/{upgrade.MaxLevel}" : "Installed";

            return "Locked";
        }

        private void PlayShipUpgradePurchaseSound()
        {
            try
            {
                AudioClip clip = BuildShipUpgradePurchaseClip();
                AudioSource source = _terminal != null ? _terminal.terminalAudio : null;
                if (source == null && HUDManager.Instance != null)
                    source = HUDManager.Instance.UIAudio;

                source?.PlayOneShot(clip, 0.85f);
            }
            catch (Exception e)
            {
                TerminalBootstrap.Log?.LogWarning($"[ShipUpgrades] Purchase sound failed: {e.Message}");
            }
        }

        private static AudioClip BuildShipUpgradePurchaseClip()
        {
            if (_shipUpgradePurchaseClip != null)
                return _shipUpgradePurchaseClip;

            const int sampleRate = 44100;
            const float duration = 0.34f;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float phaseT = t < 0.16f ? t : t - 0.16f;
                float frequency = t < 0.16f ? 660f : 880f;
                float attack = Mathf.Clamp01(t / 0.018f);
                float release = Mathf.Clamp01((duration - t) / 0.08f);
                float envelope = attack * release;
                float tone = Mathf.Sin(2f * Mathf.PI * frequency * phaseT)
                             + 0.28f * Mathf.Sin(2f * Mathf.PI * frequency * 2f * phaseT);
                data[i] = tone * envelope * 0.32f;
            }

            _shipUpgradePurchaseClip = AudioClip.Create("LGUShipUpgradePurchase", sampleCount, 1, sampleRate, false);
            _shipUpgradePurchaseClip.SetData(data, 0);
            return _shipUpgradePurchaseClip;
        }

        private static bool IsPositiveShipUpgradePurchaseResult(string result)
        {
            if (string.IsNullOrWhiteSpace(result))
                return false;

            string lower = result.ToLowerInvariant();
            return lower.Contains("installed")
                   || lower.Contains("purchased")
                   || lower.Contains("request sent");
        }

        private static string GetShipUpgradeKey(ShipUpgradeRow upgrade)
        {
            if (upgrade == null)
                return string.Empty;

            return upgrade.Id != null ? upgrade.Id.ToString() : (upgrade.Title ?? string.Empty);
        }

        private static ShipUpgradeCategory[] GetShipUpgradeCategoryOrder()
        {
            return new[]
            {
                ShipUpgradeCategory.Power,
                ShipUpgradeCategory.Systems,
                ShipUpgradeCategory.Refits,
                ShipUpgradeCategory.Vehicles,
            };
        }

        private static ShipUpgradeCategory GetShipUpgradeCategory(ShipUpgradeRow upgrade)
        {
            if (upgrade == null)
                return ShipUpgradeCategory.Systems;

            if (upgrade.IsVehicle)
                return ShipUpgradeCategory.Vehicles;

            string key = TerminalText.NormalizeKey(upgrade.Title);
            switch (key)
            {
                case "batteryplating":
                case "batteryreinforcement":
                case "backupcapacitor":
                case "shipalarm":
                    return ShipUpgradeCategory.Power;
                case "widership":
                case "2storyship":
                case "twostoryship":
                    return ShipUpgradeCategory.Refits;
                case "teleporter":
                case "inverseteleporter":
                case "fireexit":
                case "signaltranslator":
                case "loudhorn":
                case "floodlight":
                case "cctvterminal":
                case "turret":
                    return ShipUpgradeCategory.Systems;
                default:
                    return upgrade.Category;
            }
        }

        private static string GetShipUpgradeCategoryKey(ShipUpgradeCategory category)
        {
            return category.ToString();
        }

        private static string GetShipUpgradeCategoryLabel(ShipUpgradeCategory category)
        {
            switch (category)
            {
                case ShipUpgradeCategory.Power:
                    return "POWER";
                case ShipUpgradeCategory.Systems:
                    return "SYSTEMS";
                case ShipUpgradeCategory.Refits:
                    return "REFITS";
                case ShipUpgradeCategory.Vehicles:
                    return "VEHICLES";
                default:
                    return "SYSTEMS";
            }
        }

        private static string ToTitleCase(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "Unknown";

            string normalized = SplitDisplayName(value);
            string[] words = normalized.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
                return "Unknown";

            return string.Join(" ", words.Select(FormatDisplayWord).ToArray());
        }

        private static string SplitDisplayName(string value)
        {
            string clean = TerminalText.SquashWhitespace(value).Trim();
            var builder = new StringBuilder(clean.Length + 8);

            for (int i = 0; i < clean.Length; i++)
            {
                char ch = clean[i] == '_' ? ' ' : clean[i];
                char previous = i > 0 ? clean[i - 1] : '\0';
                char next = i + 1 < clean.Length ? clean[i + 1] : '\0';

                if (ch == ' ')
                {
                    if (builder.Length > 0 && builder[builder.Length - 1] != ' ')
                        builder.Append(' ');
                    continue;
                }

                if (builder.Length > 0
                    && builder[builder.Length - 1] != ' '
                    && ShouldInsertDisplaySpace(previous, ch, next))
                {
                    builder.Append(' ');
                }

                builder.Append(ch);
            }

            return builder.ToString().Trim();
        }

        private static bool ShouldInsertDisplaySpace(char previous, char current, char next)
        {
            if (previous == '\0' || char.IsWhiteSpace(previous) || char.IsWhiteSpace(current))
                return false;

            if (previous == '_' || current == '_')
                return false;

            if (char.IsDigit(current) && char.IsLetter(previous))
                return true;

            if (char.IsLetter(current) && char.IsDigit(previous))
                return true;

            return char.IsUpper(current)
                && char.IsLetter(previous)
                && (char.IsLower(previous) || (char.IsUpper(previous) && next != '\0' && char.IsLower(next)));
        }

        private static string FormatDisplayWord(string word)
        {
            var builder = new StringBuilder(word.Length);
            var token = new StringBuilder(word.Length);

            foreach (char ch in word)
            {
                if (ch == '-' || ch == '/')
                {
                    builder.Append(FormatDisplayPart(token.ToString()));
                    token.Length = 0;
                    builder.Append(ch);
                    continue;
                }

                token.Append(ch);
            }

            builder.Append(FormatDisplayPart(token.ToString()));
            return builder.ToString();
        }

        private static string FormatDisplayPart(string part)
        {
            if (string.IsNullOrEmpty(part))
                return string.Empty;

            int letters = part.Count(char.IsLetter);
            bool preserveAcronym = letters > 0
                && letters <= 4
                && part.Where(char.IsLetter).All(char.IsUpper);

            if (preserveAcronym)
                return part;

            var builder = new StringBuilder(part.Length);
            bool capitalized = false;
            foreach (char ch in part)
            {
                if (!char.IsLetter(ch))
                {
                    builder.Append(ch);
                    continue;
                }

                builder.Append(!capitalized ? char.ToUpperInvariant(ch) : char.ToLowerInvariant(ch));
                capitalized = true;
            }

            return builder.ToString();
        }

        private void AppendShipUpgradeDetail(StringBuilder sb)
        {
            ShipUpgradeRow upgrade = _selectedUpgrade;
            if (upgrade == null)
            {
                sb.AppendLine(TerminalPalette.WhiteText("  Ship systems unavailable."));
                sb.AppendLine();
                return;
            }

            sb.AppendLine(TerminalPalette.WhiteText("  " + upgrade.Title.ToUpperInvariant()));
            sb.AppendLine(TerminalPalette.WhiteText("  STATUS: " + (upgrade.Available ? "READY" : upgrade.Level > 0 ? $"INSTALLED {upgrade.Level}/{upgrade.MaxLevel}" : "LOCKED")));
            sb.AppendLine(TerminalPalette.WhiteText("  COST: " + (upgrade.Available ? "$" + upgrade.Cost : "--")));
            sb.AppendLine(TerminalPalette.WhiteText("  " + new string('-', 64)));

            foreach (string line in TerminalText.Wrap(upgrade.ShortDescription, TerminalText.DetailWidth))
                sb.AppendLine(TerminalPalette.WhiteText("  " + line));
            foreach (string line in TerminalText.Wrap(upgrade.Flavor, TerminalText.DetailWidth))
                sb.AppendLine(TerminalPalette.WhiteText("  " + line));

            sb.AppendLine();
        }

        private void AppendResult(StringBuilder sb, string text)
        {
            foreach (string line in TerminalText.Wrap(text, TerminalText.DetailWidth))
                sb.AppendLine(TerminalPalette.WhiteText("  " + line));
            sb.AppendLine();
        }

        private bool IsCurrentConstellation(ConstellationInfo constellation)
        {
            if (constellation?.Routes == null)
                return false;

            foreach (MoonRouteInfo route in constellation.Routes)
            {
                if (MoonDataProvider.IsCurrentRoute(route))
                    return true;

                TerminalFuelQuote fuel = ShipFuelAdapter.GetQuote(route, constellation);
                if (fuel.FuelSystemAvailable && fuel.IsCurrentConstellation)
                    return true;
            }

            return false;
        }

        private static float GetConstellationEntryFuelCost(ConstellationInfo constellation)
        {
            return ShipFuelAdapter.GetConstellationEntryFuelCost(constellation);
        }

        private static string AlignRight(string left, string right, int width)
        {
            left = left ?? string.Empty;
            right = right ?? string.Empty;
            int maxLeftWidth = Mathf.Max(1, width - right.Length - 2);
            left = TerminalText.Trim(left, maxLeftWidth);
            int spaces = Mathf.Max(2, width - left.Length - right.Length);
            return left + new string(' ', spaces) + right;
        }

        private ConstellationInfo GetConstellationForRoute(MoonRouteInfo route)
        {
            if (route == null || _constellations == null)
                return null;

            return _constellations.FirstOrDefault(constellation =>
                constellation?.Routes != null
                && constellation.Routes.Any(candidate => candidate.RouteIndex == route.RouteIndex));
        }

        private static string FormatFuelAmount(float value)
        {
            return Mathf.Max(0f, value).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string FormatRiskCell(MoonRouteInfo route, TerminalFuelQuote fuel, bool colorize)
        {
            string fullRisk = MoonDataProvider.FormatRisk(route?.Level);
            string risk = TerminalText.Trim(fullRisk, MoonRiskColumnWidth);
            var icons = new StringBuilder(2);
            if (fuel.FuelSystemAvailable && fuel.HasFuelSource)
                icons.Append(TerminalFuelSprite.OilRigIconMarkupOrFallback("*"));
            if (route != null && Y4NGZCompany.Core.RouteMarkers.IsActive("lucky8", route.RouteIndex))
                icons.Append(TerminalFuelSprite.Lucky8IconMarkupOrFallback("8"));

            int iconCount = TerminalFuelSprite.VisibleLength(icons.ToString());
            if (iconCount > 0)
                risk = TerminalText.Trim(risk, Mathf.Max(1, MoonRiskColumnWidth - iconCount - 1));

            // Padding is measured before colour markup, and the sprite icons stay
            // outside the tier colour so they keep their own art. The tier itself is
            // read from the untrimmed risk: "Safe" abbreviated to "S." must not be
            // mistaken for S-tier once the icons eat into the column.
            string plain = iconCount > 0 ? risk + " " + icons : risk;
            string padding = new string(' ', Mathf.Max(0, MoonRiskColumnWidth - TerminalFuelSprite.VisibleLength(plain)));
            string body = colorize ? TerminalPalette.Colorize(risk, TerminalPalette.RiskTier(fullRisk)) : risk;

            return (iconCount > 0 ? body + " " + icons : body) + padding;
        }


        private static string BuildMoonPreviewSummary(MoonRouteInfo route)
        {
            if (route == null)
                return "UNKNOWN ROUTE";

            string name = TerminalText.Trim(route.DisplayName.ToUpperInvariant(), 16).PadRight(16);
            string weather = TerminalText.Trim(MoonDataProvider.FormatWeather(route.Level), 8).PadRight(8);
            string contract = TerminalText.Trim(MoonDataProvider.GetContractShortName(route), 8);
            return name + " " + weather + " " + contract;
        }

        private static bool IsFuelPumpItem(ShopItem item)
        {
            return item != null
                && item.Name != null
                && item.Name.IndexOf("fuel pump", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
