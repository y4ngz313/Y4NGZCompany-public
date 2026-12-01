using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ContractCardPath = Y4NGZCompany.Experience.UITheme.HudPrefabContract.ContractCardPath;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// The card prefab instance's nodes a <see cref="HairlineContractPaint"/> writes: the title tag (the
    /// Image on <c>HeaderDock/Header</c>), the title text and icon, and each check row's CanvasGroup with its
    /// <c>Box</c>, <c>Done</c> and <c>Text</c>. A node the instance lacks is skipped. The beat callback is built
    /// once and sits on <see cref="Canvas.willRenderCanvases"/> only while <see cref="ListenToBeat"/> says so.
    /// The nodes go down with the instance, so nothing hands them back.
    /// </summary>
    internal sealed class HairlineContractCardNodes : IHairlineCardCanvas
    {
        private static readonly Func<float> UnscaledClock = () => Time.unscaledTime;

        private readonly Graphic _tag;
        private readonly Graphic _title;
        private readonly Graphic _icon;
        private readonly CanvasGroup[] _groups = new CanvasGroup[HairlineContractPaint.RowCount];
        private readonly Graphic[] _boxes = new Graphic[HairlineContractPaint.RowCount];
        private readonly Graphic[] _dones = new Graphic[HairlineContractPaint.RowCount];
        private readonly Graphic[] _texts = new Graphic[HairlineContractPaint.RowCount];
        private Canvas.WillRenderCanvases _beat;

        private HairlineContractCardNodes(Transform root)
        {
            _tag = HairlineContractChrome.Find<Image>(root, ContractCardPath.Header);
            _title = HairlineContractChrome.Find<TextMeshProUGUI>(root, ContractCardPath.Title);
            _icon = HairlineContractChrome.Find<Image>(root, ContractCardPath.Icon);
            for (int i = 0; i < _groups.Length; i++)
            {
                string row = i < ContractCardPath.ObjectiveCount ? ContractCardPath.Objective(i) : ContractCardPath.Side;
                _groups[i] = HairlineContractChrome.Find<CanvasGroup>(root, row);
                _boxes[i] = HairlineContractChrome.Find<Image>(root, row + "/" + ContractCardPath.Box);
                _dones[i] = HairlineContractChrome.Find<Image>(root, row + "/" + ContractCardPath.Done);
                _texts[i] = HairlineContractChrome.Find<TextMeshProUGUI>(root, row + "/" + ContractCardPath.Text);
            }
        }

        /// <summary>
        /// The paint over <paramref name="instanceRoot"/>'s nodes (the prefab instance, <c>BeltDock</c>'s parent); null
        /// when there is no instance.
        /// </summary>
        internal static IHairlineCardPaint Attach(Transform instanceRoot) =>
            instanceRoot != null ? new HairlineContractPaint(new HairlineContractCardNodes(instanceRoot), UnscaledClock) : null;

        public void Bind(Action beat) => _beat = new Canvas.WillRenderCanvases(beat);

        public void WriteHeader(Color tag, Color glyph)
        {
            Write(_tag, tag);
            Write(_title, glyph);
            Write(_icon, glyph);
        }

        public void WriteRow(int row, Color tint, float alpha)
        {
            Write(_boxes[row], tint);
            Write(_dones[row], tint);
            Write(_texts[row], tint);
            CanvasGroup group = _groups[row];
            if (group != null)
                group.alpha = alpha;
        }

        public void ListenToBeat(bool on)
        {
            if (on)
                Canvas.willRenderCanvases += _beat;
            else
                Canvas.willRenderCanvases -= _beat;
        }

        private static void Write(Graphic graphic, Color color)
        {
            if (graphic != null)
                graphic.color = color;
        }
    }
}
