using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (S5): on a settings row's label and on its control. The pointer entering either makes the row the one
    /// the page's help line describes; leaving it lets the selected control's row take over again.
    /// </summary>
    internal sealed class NativeSettingsRowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private NativeHudSettingsPanel _panel;
        private NativeHudSettingsRow _row;

        internal static void Attach(GameObject target, NativeHudSettingsPanel panel, NativeHudSettingsRow row)
        {
            NativeSettingsRowHover hover = target.AddComponent<NativeSettingsRowHover>();
            hover._panel = panel;
            hover._row = row;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_panel != null)
                _panel.HoveredRow = _row;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_panel != null && ReferenceEquals(_panel.HoveredRow, _row))
                _panel.HoveredRow = null;
        }
    }

    /// <summary>
    /// #1882 (S5): on the HUD settings page, so it runs only while the page is open. Each frame it shows the
    /// description of the row under the pointer, else of the row whose control is selected (keyboard or controller),
    /// else nothing. It writes the text only when the current row changes or its text may have (an ownership change
    /// marks it, <see cref="NativeSettingsHelpGate"/>); a sibling plugin's row works the same.
    /// </summary>
    internal sealed class NativeSettingsHelpLine : MonoBehaviour
    {
        internal NativeHudSettingsPanel Panel;
        internal TMP_Text Text;
        private GameObject _selected;
        private NativeHudSettingsRow _selectedRow;
        private readonly NativeSettingsHelpGate _gate = new NativeSettingsHelpGate();
        private Action _onOwnershipChanged;

        private void OnEnable()
        {
            if (_onOwnershipChanged == null)
                _onOwnershipChanged = _gate.MarkDirty;
            HudSurfaceOwnership.OwnershipChanged += _onOwnershipChanged;
            _gate.MarkDirty();
        }

        private void OnDisable()
        {
            if (_onOwnershipChanged != null)
                HudSurfaceOwnership.OwnershipChanged -= _onOwnershipChanged;
            if (Panel != null)
                Panel.HoveredRow = null;
            _selected = null;
            _selectedRow = null;
            _gate.Reset();
            if (Text != null)
                Text.text = string.Empty;
        }

        private void LateUpdate()
        {
            if (Panel == null || Text == null)
                return;
            EventSystem events = EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            if (!ReferenceEquals(selected, _selected))
            {
                _selected = selected;
                _selectedRow = RowOf(selected);
            }

            NativeHudSettingsRow row = Panel.HoveredRow;
            if (row == null || !row.Shown)
                row = _selectedRow;
            if (row != null && !row.Shown)
                row = null;
            if (!_gate.ShouldWrite(row))
                return;
            Text.text = row != null ? row.Description ?? string.Empty : string.Empty;
        }

        private NativeHudSettingsRow RowOf(GameObject selected)
        {
            if (selected == null)
                return null;
            foreach (NativeHudSettingsRow row in Panel.Rows)
            {
                if (row.Control != null && ReferenceEquals(row.Control.gameObject, selected))
                    return row;
            }
            return null;
        }
    }
}
