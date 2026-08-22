using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DunGen;
using GameNetcodeStuff;
using Y4NGZCompany.Facility.Cameras;
using Y4NGZCompany.Core.Compat;
using LethalCompanyInputUtils.Api;
using LethalCompanyInputUtils.BindingPathEnums;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Surveillance
{
    internal static partial class MonitorFocus
    {
        /// <summary>
        /// #577 — hold state of the rebindable push-to-talk action, for overlay hosts that live
        /// outside station focus and therefore never see the performed/canceled callbacks below.
        /// The action is authoritative whenever it exists, disabled included: a disabled action
        /// reports not-pressed, which is input being suppressed on purpose and must not be
        /// second-guessed by reading the hardware. The raw V fallback covers only the window where
        /// there is no action at all — before MonitorFocus initializes, or after Shutdown.
        /// </summary>
        internal static bool IsWalkiePushToTalkHeld()
        {
            InputAction action = _inputActions?.WalkiePushToTalk;
            if (action != null)
                return action.IsPressed();

            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.vKey.isPressed;
        }

        private static void OnCycleActivePrevPerformed(InputAction.CallbackContext _)
        {
            if (!IsFocused) return;
            if (IsStationEditInputActive()) return;
            if (IsHackingOverlayOpen)
            {
                SurveillanceBootstrap.Log?.LogInfo("[LethalCCTV][CCTVHackTerminal] Focus action LEFT received.");
                _hackingOverlay.NavigateLeft("action-left");
                return;
            }
            if (IsMainframeOverlayOpen) { _mainframeOverlay.NavigateLeft("action-left"); return; }
            if (_placementEditorOpen) return;
            if (_reviewMenuOpen) return;
            NavigateHorizontal(-1);
        }

        private static void OnCameraPreCull(Camera camera)
        {
            if (!IsFocused || _isExitingFocus || _focusViewExitPending || _focusViewAnimating)
                return;
            if (_stationThirdPersonPreviewActive)
                return;
            if (_physicalFocusCamera == null || _physicalFocusCameraTransform == null)
                return;
            if (camera != _physicalFocusCamera)
                return;

            ApplyStationPhysicalFocusView();
        }

        private static void OnCycleActiveNextPerformed(InputAction.CallbackContext _)
        {
            if (!IsFocused) return;
            if (IsStationEditInputActive()) return;
            if (IsHackingOverlayOpen)
            {
                SurveillanceBootstrap.Log?.LogInfo("[LethalCCTV][CCTVHackTerminal] Focus action RIGHT received.");
                _hackingOverlay.NavigateRight("action-right");
                return;
            }
            if (IsMainframeOverlayOpen) { _mainframeOverlay.NavigateRight("action-right"); return; }
            if (_placementEditorOpen) return;
            if (_reviewMenuOpen) return;
            NavigateHorizontal(+1);
        }

        private static void OnPagePrevPerformed(InputAction.CallbackContext _)
        {
            if (!IsFocused) return;
            if (IsStationEditInputActive()) return;
            if (IsHackingOverlayOpen)
            {
                SurveillanceBootstrap.Log?.LogInfo("[LethalCCTV][CCTVHackTerminal] Focus action UP received.");
                _hackingOverlay.NavigateUp("action-up");
                return;
            }
            if (IsMainframeOverlayOpen) { _mainframeOverlay.NavigateUp("action-up"); return; }
            if (_placementEditorOpen) return;
            if (_reviewMenuOpen) return;
            NavigateVertical(-1);
            // ActiveSlot deliberately NOT reset — highlight follows screen
            // position per SPEC Decision 4. New camera in the same slot picks
            // up its own per-camera offset state (lives on CCTVCamera GO).
        }

        private static void OnPageNextPerformed(InputAction.CallbackContext _)
        {
            if (!IsFocused) return;
            if (IsStationEditInputActive()) return;
            if (IsHackingOverlayOpen)
            {
                SurveillanceBootstrap.Log?.LogInfo("[LethalCCTV][CCTVHackTerminal] Focus action DOWN received.");
                _hackingOverlay.NavigateDown("action-down");
                return;
            }
            if (IsMainframeOverlayOpen) { _mainframeOverlay.NavigateDown("action-down"); return; }
            if (_placementEditorOpen) return;
            if (_reviewMenuOpen) return;
            NavigateVertical(+1);
        }

        private static void OnHackSubmitPerformed(InputAction.CallbackContext _)
        {
            if (!IsFocused) return;
            if (IsStationEditInputActive()) return;
            if (IsMainframeOverlayOpen)
            {
                SurveillanceBootstrap.Log?.LogInfo("[LethalCCTV][MainframeControl] Focus action ENTER received.");
                PlayInteractSfx();
                _mainframeOverlay.Submit("action-enter");
                return;
            }
            if (!IsHackingOverlayOpen) return;
            SurveillanceBootstrap.Log?.LogInfo("[LethalCCTV][CCTVHackTerminal] Focus action ENTER received.");
            PlayInteractSfx();
            _hackingOverlay.Submit("action-enter");
        }

        private static void OnPingMarkerPerformed(InputAction.CallbackContext _)
        {
            if (!IsFocused) return;
            if (IsStationEditInputActive()) return;
            if (_placementEditorOpen) return;
            if (_reviewMenuOpen) return;
            if (IsHackingOverlayOpen) return;
            if (IsTurretPageActive)
            {
                ResetStationRadarLookView();
                CCTVStationEvents.RaiseActionButtonPressed("turret-fire");
                ShipTurretController.TryFire();
                return;
            }
            ResetStationRadarLookView();
            CCTVStationEvents.RaiseActionButtonPressed("station-action");
            PlayInteractSfx();
            TriggerCameraPing();
        }

        private static void OnWalkiePushToTalkPerformed(InputAction.CallbackContext _)
        {
            if (!IsFocused) return;
            if (IsStationEditInputActive()) return;
            // Inside the mainframe INTERCOM submenu, push-to-talk drives the intercom broadcast.
            if (IsMainframeOverlayOpen)
            {
                _mainframeOverlay.SetPushToTalk(true);
                RefreshOperatorStats(force: true);
                return;
            }
            if (_placementEditorOpen) return;
            if (_reviewMenuOpen) return;
            if (IsHackingOverlayOpen) return;
            CCTVWalkieTalkieBridge.SetLocalSpeaking(true);
            RefreshOperatorStats(force: true);
        }

        private static void OnWalkiePushToTalkCanceled(InputAction.CallbackContext _)
        {
            // A release is never gated. The guards that used to sit here suppress *starting* a
            // transmission, but suppressing the matching release is how a hold gets stuck: opening
            // the station edit menu (or the placement editor, or the hacking overlay) mid-hold
            // swallowed the key-up and left the operator keyed open with no way to release.
            if (IsMainframeOverlayOpen)
            {
                // The overlay owns the bridge while it is open, and only the key source is released
                // here — a pointer hold on its transmit button keeps the intercom live.
                _mainframeOverlay.SetPushToTalk(false);
                RefreshOperatorStats(force: true);
                return;
            }

            CCTVWalkieTalkieBridge.SetLocalSpeaking(false);
            RefreshOperatorStats(force: true);
        }

        /// <summary>
        /// #541 — flip the controls tooltip on/off without leaving the station.
        /// Writing the ConfigEntry persists the choice and reuses the existing
        /// teardown/rebuild transition in CCTVFocusControlsOverlay.Tick, which
        /// re-reads the value every frame.
        /// </summary>
        private static void OnToggleControlsOverlayPerformed(InputAction.CallbackContext _)
        {
            if (!IsFocused) return;
            // #579 — the panel this toggled is retired for normal play; the sticky
            // note carries the controls instead. H stays wired only as a debug
            // affordance so the edit-mode panel can be flipped without leaving.
            if (!IsOperatorDebugToolsEnabled) return;
            if (IsStationEditInputActive()) return;
            if (IsHackingOverlayOpen) return;
            if (IsMainframeOverlayOpen) return;
            if (_placementEditorOpen) return;
            if (_reviewMenuOpen) return;

            var entry = SurveillanceBootstrap.Config?.ShowOperatorControlsOverlay;
            if (entry == null) return;

            entry.Value = !entry.Value;
            PlayInteractSfx();
            SurveillanceBootstrap.Log?.LogInfo(
                $"[LethalCCTV] Operator controls overlay toggled {(entry.Value ? "on" : "off")} by keybind.");
        }

        private static void NavigateHorizontal(int delta)
        {
            NavigateSingleCamera(delta);
        }

        private static void PlayPageChangeSfxIfPageChanged(int previousPage)
        {
            if (IsFocused && QuadCameraAssignment.CurrentPage != previousPage)
            {
                PlayPageSfx();
                CCTVStationEvents.RaiseActionButtonPressed("camera-page");
                CCTVStationEvents.RaiseCameraSelected(ActiveSlot);
            }
        }

        private static void NavigateVertical(int delta)
        {
            NavigateSingleCamera(delta);
        }

        private static void LeaveTurretPage(bool forward)
        {
            int totalPages = QuadCameraAssignment.TotalPages;
            if (totalPages <= 0)
                return;

            int targetPage = forward ? 0 : totalPages - 1;
            QuadCameraAssignment.GoToPage(targetPage);
            ActiveSlot = forward ? 0 : 3;
            SetTurretPageActive(false);
            SetActiveSlot(ActiveSlot);
            PlayPageSfx();
            CCTVStationEvents.RaiseActionButtonPressed("camera-page");
        }

        private static void SetTurretPageActive(bool active)
        {
            bool shouldActivate = active && ShipTurretController.IsUnlocked;
            if (_turretPageActive == shouldActivate)
            {
                RefreshTurretFocusPage();
                RefreshFocusDockLayout();
                UpdatePageIndicator(QuadCameraAssignment.CurrentPage, QuadCameraAssignment.TotalPages);
                return;
            }

            _turretPageActive = shouldActivate;
            if (_turretPageActive)
            {
                ActiveSlot = 0;
                CCTVMonitorFeedSync.NotifyLocalActiveSlotChanged(ActiveSlot);
            }

            if (IsFocused)
                CCTVStationEvents.RaiseActionButtonPressed("camera-page");

            HideCameraScanOverlay();
            ApplyActivePaneLayout();
            RefreshTurretFocusPage();
            RefreshFocusDockLayout();
            UpdatePageIndicator(QuadCameraAssignment.CurrentPage, QuadCameraAssignment.TotalPages);
            PaneHighlight.SetActive(ActiveSlot);
            SyncCameraAudioProxy();
            UpdateActivePaneReticle();
            RefreshOperatorStats(force: true);

            if (!_turretPageActive)
                QuadCameraAssignment.WakeRender();
        }

        private static void SetActiveSlot(int slot)
        {
            int previous = ActiveSlot;
            ActiveSlot = 0;
            PaneHighlight.SetActive(ActiveSlot);
            ApplyActivePaneLayout();
            HideCameraScanOverlay();
            UpdateActivePaneReticle();
            SyncCameraAudioProxy();
            ApplyZoomToActiveCamera();
            if (IsFocused && previous != ActiveSlot)
            {
                PlaySwitchCameraSfx();
                QuadCameraAssignment.RequestWakeAllSlots();
                CCTVStationEvents.RaiseCameraSelected(ActiveSlot);
            }

            // Replicate to observer clients so CCTVCameraThrottle can keep the
            // right facility camera awake on their machines too (no-ops when we
            // are not the operator, see NotifyLocalActiveSlotChanged).
            CCTVMonitorFeedSync.NotifyLocalActiveSlotChanged(ActiveSlot);
        }

        private static void NavigateSingleCamera(int delta)
        {
            // Feed navigation owns only the selected feed. SPACE independently
            // owns the physical radar glance and must survive every arrow press.
            if (IsTurretPageActive)
            {
                LeaveTurretPage(delta >= 0);
                return;
            }

            int totalPages = QuadCameraAssignment.TotalPages;
            if (ShipTurretController.IsUnlocked && totalPages > 0)
            {
                bool atFirstNormalPage = QuadCameraAssignment.CurrentPage <= 0;
                bool atLastNormalPage = QuadCameraAssignment.CurrentPage >= totalPages - 1;
                if (delta < 0 && atFirstNormalPage)
                {
                    SetTurretPageActive(true);
                    return;
                }
                if (delta > 0 && atLastNormalPage)
                {
                    SetTurretPageActive(true);
                    return;
                }
            }

            int previousPage = QuadCameraAssignment.CurrentPage;
            QuadCameraAssignment.GoToPage(QuadCameraAssignment.CurrentPage + delta);
            SetActiveSlot(0);
            BoostStationCameraRenderCadence(0.25f);
            PlayPageChangeSfxIfPageChanged(previousPage);
            if (IsFocused && QuadCameraAssignment.CurrentPage != previousPage)
            {
                QuadCameraAssignment.RequestWakeAllSlots();
                SyncCameraAudioProxy();
                UpdateActivePaneReticle();
                RefreshOperatorStats(force: true);
            }
        }

        internal static void UpdateCameraLabel(int slot, string labelText)
        {
            if (_overlayCameraLabels == null || slot < 0 || slot >= _overlayCameraLabels.Length) return;
            TextMeshProUGUI label = _overlayCameraLabels[slot];
            Image background = _overlayCameraLabelBackgrounds != null && slot < _overlayCameraLabelBackgrounds.Length
                ? _overlayCameraLabelBackgrounds[slot]
                : null;
            if (label == null) return;

            if (!string.IsNullOrEmpty(labelText))
            {
                label.text = labelText;
                label.enabled = true;
                if (background != null) background.enabled = true;
            }
            else
            {
                label.text = "CAM_--";
                label.enabled = false;
                if (background != null) background.enabled = false;
            }
            UpdateActiveSlotLabel(ActiveSlot);
        }

        internal static void UpdatePageIndicator(int currentPageZeroIndexed, int totalPages)
        {
            if (_overlayPageText == null) return;
            if (ShipTurretController.IsUnlocked)
            {
                int focusTotal = Mathf.Max(1, totalPages + 1);
                _overlayPageText.text = IsTurretPageActive
                    ? $"PAGE 1/{focusTotal} // TURRET"
                    : $"PAGE {Mathf.Clamp(currentPageZeroIndexed + 2, 2, focusTotal)}/{focusTotal}";
                return;
            }
            _overlayPageText.text = totalPages > 0
                ? $"PAGE {currentPageZeroIndexed + 1}/{totalPages}"
                : "NO CAMERAS";
        }

        internal static void UpdateActiveSlotLabel(int activeSlot)
        {
            if (_overlayCameraLabels != null)
            {
                for (int i = 0; i < _overlayCameraLabels.Length; i++)
                {
                    TextMeshProUGUI label = _overlayCameraLabels[i];
                    if (label == null) continue;
                    label.color = i == activeSlot ? OVERLAY_ACTIVE_GREEN : Color.white;
                }
            }

            if (_overlayActiveText != null)
            {
                if (IsTurretPageActive)
                {
                    _overlayActiveText.text = "ACTIVE TURRET";
                }
                else if (OpenBodyCamsCompat.IsFocusSlot(activeSlot) && OpenBodyCamsCompat.ShouldShowFocusSlot())
                {
                    _overlayActiveText.text = "ACTIVE BODYCAM";
                }
                else
                {
                    CCTVCamera active = QuadCameraAssignment.GetBoundCamera(activeSlot);
                    _overlayActiveText.text = active != null
                        ? "ACTIVE " + active.ResolvedLabel
                        : "ACTIVE EMPTY";
                }
            }
            RadarOverlay.UpdateHighlights();
            UpdateActivePaneReticle();
            SyncCameraAudioProxy();
        }

        private static void RefreshBodycamFocusSlot()
        {
            if (_overlayRoot == null || !_overlayRoot.activeInHierarchy)
                return;
            if (!OpenBodyCamsCompat.IsLoaded || _overlayRawImages == null) return;

            int slot = OpenBodyCamsCompat.FocusSlotIndex;
            if (slot < 0 || slot >= _overlayRawImages.Length) return;

            RawImage image = _overlayRawImages[slot];
            if (image == null) return;

            if (OpenBodyCamsCompat.TryGetFocusTexture(out Texture bodycamTexture))
            {
                image.texture = bodycamTexture;
                UpdateCameraLabel(slot, "BODYCAM");
                return;
            }

            image.texture = QuadMonitor.GetCurrentDisplayTexture(slot);
            CCTVCamera boundCamera = QuadCameraAssignment.GetBoundCamera(slot);
            UpdateCameraLabel(slot, boundCamera != null ? boundCamera.ResolvedLabel : null);
        }

        private static void RefreshTurretFocusPage()
        {
            if (_overlayRoot == null || !_overlayRoot.activeInHierarchy)
                return;
            if (_overlayRawImages == null) return;

            if (!IsTurretPageActive)
            {
                for (int slot = 0; slot < _overlayRawImages.Length; slot++)
                {
                    if (_overlayRawImages[slot] != null && !_overlayRawImages[slot].gameObject.activeSelf)
                        _overlayRawImages[slot].gameObject.SetActive(true);
                    if (OverlayOutlines != null && slot < OverlayOutlines.Length && OverlayOutlines[slot] != null && !OverlayOutlines[slot].gameObject.activeSelf)
                        OverlayOutlines[slot].gameObject.SetActive(true);
                    if (_overlayCameraLabelBackgrounds != null && slot < _overlayCameraLabelBackgrounds.Length && _overlayCameraLabelBackgrounds[slot] != null && !_overlayCameraLabelBackgrounds[slot].gameObject.activeSelf)
                        _overlayCameraLabelBackgrounds[slot].gameObject.SetActive(true);

                    Texture texture = QuadMonitor.GetCurrentDisplayTexture(slot);
                    if (_overlayRawImages[slot] != null && texture != null)
                        _overlayRawImages[slot].texture = texture;

                    if (!OpenBodyCamsCompat.IsFocusSlot(slot))
                    {
                        CCTVCamera camera = QuadCameraAssignment.GetBoundCamera(slot);
                        UpdateCameraLabel(slot, camera != null ? camera.ResolvedLabel : null);
                    }
                }
                return;
            }

            for (int slot = 0; slot < _overlayRawImages.Length; slot++)
            {
                bool visible = slot == 0;
                if (_overlayRawImages[slot] != null)
                    _overlayRawImages[slot].gameObject.SetActive(visible);
                if (OverlayOutlines != null && slot < OverlayOutlines.Length && OverlayOutlines[slot] != null)
                    OverlayOutlines[slot].gameObject.SetActive(visible);
                if (_overlayCameraLabelBackgrounds != null && slot < _overlayCameraLabelBackgrounds.Length && _overlayCameraLabelBackgrounds[slot] != null)
                    _overlayCameraLabelBackgrounds[slot].gameObject.SetActive(visible);
            }

            if (_overlayRawImages[0] != null)
                _overlayRawImages[0].texture = ShipTurretController.ViewTexture ?? Texture2D.blackTexture;
            UpdateCameraLabel(0, "TURRET");
        }

        private static void TickStationRadarZoomInput()
        {
            if (IsStationEditInputActive())
                return;
            if (!IsStationRadarLookHeld() || CCTVOperatorStation.IsDebugPlacementActive)
                return;

            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) < 0.01f)
                return;

            VanillaRadarFeed.AdjustZoom(scroll / 120f);
        }


    }
}
