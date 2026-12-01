using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame chat's claim on vanilla's chat element (<c>hud.Chat.canvasGroup</c>): its plates and the input field's
    /// visuals as the stock Minimal chat hides them (<see cref="ChatStockMinimal"/>: each plate's Image disabled, the
    /// field's background, text, placeholder and caret at alpha 0 through a group on the field's own object that keeps
    /// <c>interactable</c> and <c>blocksRaycasts</c>), and the log and the typing indicator, each through its own
    /// CanvasGroup (<see cref="VisorStockLeaves"/>), so vanilla's writes to the log's text and the indicator's
    /// <c>enabled</c> land unseen. The element's own group and every node holding the input field are never claimed, so
    /// opening, typing, submitting and cancelling stay vanilla's. A node that is absent, is the root or carries its own
    /// Canvas is left alone. The claim exists only while Y4NGZUI owns the chat, a loaded chat mod included (Chat
    /// Coverage On), so it hides the stock chat whenever it exists, as Hairline's prefab claim does. Refresh hides every
    /// part again; Dispose hands each back as it found it.
    /// </summary>
    internal static class VisorChatStock
    {
        private const int Log = 0;
        private const int Indicator = 1;

        /// <summary>Claims the stock chat under <paramref name="stockRoot"/>; null without one.</summary>
        internal static HudSurfaceAttachment Claim(Transform stockRoot) =>
            stockRoot != null ? new ChatClaim(stockRoot) : null;

        // The log or the typing indicator; never a node holding the input field.
        private static Transform Find(Transform root, int node)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return null;

            TextMeshProUGUI part = node == Log ? hud.chatText : node == Indicator ? hud.typingIndicator : null;
            TMP_InputField field = hud.chatTextField;
            return part != null && (field == null || !field.transform.IsChildOf(part.transform)) ? part.transform : null;
        }

        // The plates and the field through the stock Minimal chat's hold, the log and the indicator through leaves.
        private sealed class ChatClaim : HudSurfaceAttachment
        {
            private readonly Transform _root;
            private readonly ChatStockMinimal _platesAndField = new ChatStockMinimal();
            private readonly VisorStockLeaves _leaves;
            private bool _disposed;

            internal ChatClaim(Transform root)
            {
                _root = root;
                _leaves = new VisorStockLeaves(root, Indicator + 1, Find);
                HidePlatesAndField();
            }

            public override void Refresh()
            {
                if (_disposed)
                    return;

                _leaves.Refresh();
                HidePlatesAndField();
            }

            public override void Dispose()
            {
                if (_disposed)
                    return;

                _disposed = true;
                _leaves.Dispose();
                _platesAndField.Release();
            }

            private void HidePlatesAndField()
            {
                HUDManager hud = HUDManager.Instance;
                if (hud == null)
                    _platesAndField.Release();
                else
                    _platesAndField.Apply(_root, hud.chatText, hud.chatTextField, true);
            }
        }
    }
}
