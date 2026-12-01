using System;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The tag strip a control tip's text loses its TextMeshPro tags to (<see cref="VisorContractText.StripTags"/>); every
    /// failure names its row. The frame's shared ellipsis cut (<see cref="VisorTopRightModel.Cut"/>) runs inside the chat model,
    /// which VisorChatRows exercises.
    /// </summary>
    internal static class VisorTopRightRows
    {
        internal static void Run(Action<bool, string> assert)
        {
            TagStripKeepsKeys(assert);
        }

        // ------------------------------------------------------------------------------------------------------ TR-10

        private static void TagStripKeepsKeys(Action<bool, string> assert)
        {
            string plain = VisorContractText.StripTags("Hold <E> to <color=#FF8000>open</color> <B>now</B> <#FFF>a<size=120%>b</size>");
            const string key = "Press <E> : [Q]";
            assert(plain == "Hold <E> to open now ab" && ReferenceEquals(VisorContractText.StripTags(key), key),
                $"TR-10: a tip loses TextMeshPro's tags (colour, hex colour, bold in any case, size) and keeps any other angle-bracket text, such as the key '<E>' ('{plain}').");
        }
    }
}
