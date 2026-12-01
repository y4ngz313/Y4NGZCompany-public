using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 (R4): draws a stock TMP text whose color a vanilla Animator rewrites every frame (the weight
    /// counter, the scan node texts) in its role ink, from <c>OnPreRenderText</c>: every mesh build, before the
    /// upload. Each character's stock color (TMP's <c>characterInfo.color</c>, the color the Animator wrote)
    /// is mapped by <see cref="StockRoleInk"/> and its four vertices take that ink with their own alpha. The
    /// text's <c>color</c> is never written, there is no Update, and <see cref="UnhookAll"/> queues one
    /// rebuild per text, which draws vanilla's colors again. Same pattern as the Hairline text inks.
    /// #1882 C2 (B8): a pickup pulse's flash comes off the text's color before it counts as hooked, and nothing
    /// writes that color while it is (<see cref="HudFeedback.RetireFlashBeforeInk"/>, <see cref="HudPulseDriver"/>).
    /// </summary>
    internal sealed class StockRoleTextInk
    {
        internal enum Target
        {
            /// <summary><c>HUDManager.weightCounter</c>: the Accent, Warning, Danger ramp.</summary>
            Weight,

            /// <summary>A scan node's <c>Text/HeaderText</c> or <c>Text/SubText</c>.</summary>
            ScanText,
        }

        // Every hooked text by instance id: the recolor's color writes skip them with one lookup.
        private static readonly Dictionary<int, StockRoleTextInk> Hooked = new Dictionary<int, StockRoleTextInk>();
        private static readonly List<int> Gone = new List<int>();

        // #1882 C2 (B8): the dependency runs Theme -> Hud on purpose: the hook is the ink's only way in, so asking the
        // feedback here covers every path that lays it; cached, so a hook allocates no delegate.
        private static readonly Action<TMP_Text> RetireFlash = HudFeedback.RetireFlashBeforeInk;

        private readonly TMP_Text _text;
        private readonly Target _target;
        private readonly Action<TMP_TextInfo> _recolor;

        private StockRoleTextInk(TMP_Text text, Target target)
        {
            _text = text;
            _target = target;
            _recolor = Recolor;
        }

        /// <summary>True when <paramref name="graphic"/> is a hooked text.</summary>
        internal static bool IsHooked(Graphic graphic) => graphic != null && Hooked.ContainsKey(graphic.GetInstanceID());

        /// <summary>Hooks <paramref name="text"/> (idempotent) and queues a rebuild so the ink shows at once.</summary>
        internal static void Hook(TMP_Text text, Target target)
        {
            if (text == null)
                return;

            int id = text.GetInstanceID();
            if (Hooked.TryGetValue(id, out StockRoleTextInk existing))
            {
                if (existing._text == text && existing._target == target)
                    return;
                existing.Detach();
            }
            else
            {
                // A HUD torn down with its scene leaves its texts' entries behind; drop them as new ones come.
                Sweep(false);
            }

            var ink = new StockRoleTextInk(text, target);
            StockRoleInk.HookAfterFlashRetire(Hooked, id, ink, text, RetireFlash);
            text.OnPreRenderText += ink._recolor;
            text.havePropertiesChanged = true;
        }

        /// <summary>Unhooks <paramref name="text"/> and queues a rebuild; nothing when it is not hooked.</summary>
        internal static void Unhook(TMP_Text text)
        {
            if (text == null)
                return;

            int id = text.GetInstanceID();
            if (!Hooked.TryGetValue(id, out StockRoleTextInk ink))
                return;

            Hooked.Remove(id);
            ink.Detach();
        }

        /// <summary>Queues a rebuild of every hooked text, so each redraws in the current preset.</summary>
        internal static void RefreshAll() => Sweep(true);

        // Forgets every destroyed text and, when asked, queues a rebuild of each live one.
        private static void Sweep(bool refresh)
        {
            Gone.Clear();
            foreach (KeyValuePair<int, StockRoleTextInk> entry in Hooked)
            {
                TMP_Text text = entry.Value._text;
                if (text == null)
                    Gone.Add(entry.Key);
                else if (refresh)
                    text.havePropertiesChanged = true;
            }

            for (int i = 0; i < Gone.Count; i++)
                Hooked.Remove(Gone[i]);
            Gone.Clear();
        }

        /// <summary>Unhooks every text, each queuing one rebuild that draws vanilla's colors again.</summary>
        internal static void UnhookAll()
        {
            foreach (StockRoleTextInk ink in Hooked.Values)
                ink.Detach();
            Hooked.Clear();
        }

        // Nothing for a destroyed text: its event went with it.
        private void Detach()
        {
            if (_text == null)
                return;
            _text.OnPreRenderText -= _recolor;
            _text.havePropertiesChanged = true;
        }

        private void Recolor(TMP_TextInfo info)
        {
            if (!StockRoleInk.TryPalette(UiTheme.CurrentPreset, out UiPalette palette))
                return;
            // #1523: a third-party Scan owner's texts are never preset-tinted, nor ones inked before it took Scan.
            if (_target == Target.ScanText && !StockScanTintGate.MayTint)
                return;

            TMP_CharacterInfo[] characters = info?.characterInfo;
            TMP_MeshInfo[] meshes = info?.meshInfo;
            if (characters == null || meshes == null)
                return;

            Color32 lastStock = default;
            Color32 lastInk = default;
            bool cached = false;
            int count = Mathf.Min(info.characterCount, characters.Length);
            for (int i = 0; i < count; i++)
            {
                ref TMP_CharacterInfo character = ref characters[i];
                if (!character.isVisible)
                    continue;

                int mesh = character.materialReferenceIndex;
                if (mesh < 0 || mesh >= meshes.Length)
                    continue;
                Color32[] colors = meshes[mesh].colors32;
                int vertex = character.vertexIndex;
                if (colors == null || vertex < 0 || vertex + 3 >= colors.Length)
                    continue;

                Color32 stock = character.color;
                if (!cached || stock.r != lastStock.r || stock.g != lastStock.g || stock.b != lastStock.b
                    || stock.a != lastStock.a)
                {
                    lastStock = stock;
                    lastInk = _target == Target.Weight
                        ? StockRoleInk.Weight(stock, palette)
                        : StockRoleInk.Scan(stock, StockRoleInk.ScanPart.Text, palette);
                    cached = true;
                }

                for (int v = vertex; v < vertex + 4; v++)
                    colors[v] = new Color32(lastInk.r, lastInk.g, lastInk.b, colors[v].a);
            }
        }
    }
}
