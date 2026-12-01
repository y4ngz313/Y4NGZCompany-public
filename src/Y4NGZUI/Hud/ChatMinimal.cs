using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;

namespace Y4NGZUI
{
    /// <summary>
    /// #1523 C1: the Minimal chat (<c>[Idle Fade] Chat = Minimal</c>). While the player is not composing only the
    /// message text draws; while composing the chat looks as it always does. The chat shows at full alpha on each
    /// message received or sent and on the input closing, for the whole time the player composes, and hides (alpha 0)
    /// <see cref="ChatMinimalClock.HoldSeconds"/> after the last of those. Client-local and engine-light: no Harmony,
    /// no clock reads, so the rows drive it with explicit times. <c>ChatCoverage</c> wires it in the game.
    /// </summary>
    internal static class ChatMinimal
    {
        // A vanilla chat ping's start alpha landed since the last take.
        private static bool _activity;

        // #1523 C2: the last log handed to the view and what it showed.
        private static string _shownSource;
        private static string _shown = string.Empty;

        /// <summary>
        /// True while a <see cref="ChatMinimalAlpha"/> owns the chat's target, from the Apply that takes it to its
        /// Release. The idle driver then writes neither the chat's live target nor its hand-backs. Only
        /// <see cref="ChatMinimalAlpha"/> sets it; the rows put it back.
        /// </summary>
        internal static bool OwnsChatTarget { get; set; }

        /// <summary>
        /// Minimal applies whenever it is chosen, <c>[Idle Fade] Enabled</c> (the master) is on and a known chat mod does
        /// not own the chat, so it also runs on the stock chat (HUD theme Vanilla, or Chat Coverage off). A third-party
        /// owner is never touched.
        /// </summary>
        internal static bool Applies(HudSurfaceOwner owner)
        {
            HudIdleMode mode = HudIdleFadeSettings.Chat?.Value ?? HudIdleMode.Follow;
            return mode == HudIdleMode.Minimal && HudIdleFadeSettings.IdleDrives(mode)
                && owner.Kind != HudSurfaceOwnerKind.ThirdParty;
        }

        /// <summary>
        /// #1882 C2: <see cref="Applies(HudSurfaceOwner)"/> for the chat's third-party owner
        /// (<see cref="HudSurfaceOwnership.ThirdPartyOwnerOf"/>), so a loaded chat mod keeps its chat under the Vanilla
        /// theme too. ChatCoverage's frame asks this.
        /// </summary>
        internal static bool Applies() => Applies(HudSurfaceOwnership.ThirdPartyOwnerOf(HudSurface.Chat));

        /// <summary>
        /// Vanilla wrote <paramref name="alpha"/> to the chat's target. Its pings start at 1 (a message added, a
        /// submit, a cancel, the input opening); their 0.2 and 0.13 endpoints are not activity.
        /// </summary>
        internal static void NoteVanillaWrite(float alpha)
        {
            if (alpha >= 1f)
                _activity = true;
        }

        /// <summary>True once per vanilla ping noted since the last call.</summary>
        internal static bool TakeActivity()
        {
            bool activity = _activity;
            _activity = false;
            return activity;
        }

        /// <summary>
        /// The themed chat's frame: the plate and rule while not Minimal or while composing, the log (#1523 C2: without
        /// vanilla's leading line break, <see cref="ShownLog"/>), the hint only while neither composing nor Minimal, the
        /// compose line while composing, and the group alpha. With <paramref name="minimal"/> false this is the themed
        /// chat as it always was.
        /// </summary>
        internal static void PushThemed(IHudChatView view, bool minimal, bool composing,
            string log, string hint, string input, float alpha)
        {
            if (view == null)
                return;

            view.SetChrome(!minimal || composing);
            view.SetLog(ShownLog(log));
            view.SetHint(hint, !composing && !minimal);
            view.SetInput(input, composing);
            view.SetAlpha(alpha);
        }

        /// <summary>
        /// #1523 C2: the log as the themed chat shows it. Vanilla's <c>HUDManager.AddChatMessage</c> rebuilds
        /// <c>chatText.text</c> as "\n" + entry for each history entry, so its log always starts with a line break,
        /// and the themed log's first line drew blank under the rule. Every chat mode passes here, so the leading
        /// breaks go for all of them. Rebuilt only when the log's reference changes, so a steady log (the recolored
        /// log is the same string every frame) allocates nothing.
        /// </summary>
        private static string ShownLog(string log)
        {
            if (ReferenceEquals(log, _shownSource))
                return _shown;

            _shownSource = log;
            _shown = string.IsNullOrEmpty(log) ? string.Empty : log.TrimStart('\n');
            return _shown;
        }
    }

    /// <summary>
    /// #1523 C2: the themed chat's compose line, <c>NAME: typed</c>, with the name in the log's player-name color and
    /// the typed text in the line's own white. Presentation only: it reads vanilla's input field and never writes
    /// <c>field.text</c>, which vanilla submits as typed. The name is <c>PlayerControllerB.playerUsername</c>, as vanilla
    /// sends it with the message, and its color tag is the one the log's name tags take. The line is rich text, so the
    /// name and the typed text are escaped (<see cref="Escape"/>) and a typed tag prints literally. The prefix is rebuilt
    /// only when the name changes and the line only when the typed text or the prefix does, so a steady frame returns
    /// the same string and allocates nothing.
    /// </summary>
    internal sealed class ChatComposeLine
    {
        private const string NoparseLessThan = "<noparse><</noparse>";

        private readonly string _nameColorTag;
        private string _name;
        private string _prefix = string.Empty;
        private string _typed;
        private string _linePrefix;
        private string _line = string.Empty;

        internal ChatComposeLine(string nameColorTag)
        {
            _nameColorTag = nameColorTag ?? string.Empty;
        }

        /// <summary>
        /// The compose line for <paramref name="name"/> and <paramref name="field"/>'s typed text, empty while not
        /// <paramref name="composing"/>; without a name it is the typed text alone.
        /// </summary>
        internal string Present(string name, TMP_InputField field, bool composing)
        {
            if (!composing)
                return string.Empty;

            if (!ReferenceEquals(name, _name))
            {
                _name = name;
                _prefix = string.IsNullOrEmpty(name) ? string.Empty : _nameColorTag + Escape(name) + "</color>: ";
            }

            string typed = (field != null ? field.text : null) ?? string.Empty;
            if (!ReferenceEquals(typed, _typed) || !ReferenceEquals(_prefix, _linePrefix))
            {
                _typed = typed;
                _linePrefix = _prefix;
                _line = _prefix + Escape(typed);
            }
            return _line;
        }

        /// <summary>
        /// <paramref name="text"/> with every '&lt;' wrapped in <c>noparse</c>, so it prints literally on a rich-text
        /// line: TMP draws a '&lt;' inside <c>noparse</c> as itself, and a typed "&lt;/noparse&gt;" loses its own '&lt;'
        /// the same way, so it cannot close the escape. Unchanged without a '&lt;'.
        /// </summary>
        internal static string Escape(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0)
                return text;

            return text.Replace("<", NoparseLessThan);
        }
    }

    /// <summary>
    /// #1523 C1: when the Minimal chat last had something to show. Each message, each submit or cancel and the input
    /// closing restart the hold; composing keeps the chat up throughout. Allocation-free, one timestamp compare a call.
    /// </summary>
    internal struct ChatMinimalClock
    {
        /// <summary>Seconds the chat stays up after the last message or the input closing.</summary>
        internal const float HoldSeconds = 8f;

        private bool _armed;
        private bool _composing;
        private float _last;

        /// <summary>Something to show at <paramref name="now"/>: the hold starts over.</summary>
        internal void Restart(float now)
        {
            _armed = true;
            _last = now;
        }

        /// <summary>
        /// Whether the chat shows at <paramref name="now"/>. Composing always shows; the frame composing ends is the
        /// input closing, so the hold restarts there.
        /// </summary>
        internal bool Visible(float now, bool composing)
        {
            if (composing)
            {
                _composing = true;
                return true;
            }

            if (_composing)
            {
                _composing = false;
                Restart(now);
            }
            return _armed && now - _last < HoldSeconds;
        }

        /// <summary>Nothing shown yet: a fresh HUD's chat starts hidden.</summary>
        internal void Reset()
        {
            _armed = false;
            _composing = false;
            _last = 0f;
        }
    }

    /// <summary>
    /// #1523 C1: the Minimal chat's target alpha, 1 while shown and 0 otherwise. It ignores vanilla's target on
    /// purpose, lifting the idle cap: vanilla's AddChatMessage ping drops the target to 0.2 after 4 s, and Minimal holds
    /// for 8. A holder hiding the chat or a fade-in carrying it is never fought: they take the value through their
    /// held target. While it owns the chat (<see cref="ChatMinimal.OwnsChatTarget"/>) the idle driver stays off the
    /// chat's target and hand-backs. <see cref="Release"/> hands the chat back exactly once. #1882 (R2b): the target
    /// takes HUD opacity (<see cref="HudOpacity"/>), so a shown Minimal chat sits at m, and the hand-back is a value
    /// the chat shows, m already in. <see cref="Found"/> is kept without m, so a hand-back from it takes the m of the
    /// release (1 after the teardown's reset).
    /// </summary>
    internal struct ChatMinimalAlpha
    {
        private bool _owned;
        private float _found;

        /// <summary>True between the first <see cref="Apply"/> and the <see cref="Release"/>.</summary>
        internal bool Owned => _owned;

        /// <summary>The live target the chat had when Minimal took it, HUD opacity taken out.</summary>
        internal float Found => _found;

        internal void Apply(HUDElement element, bool shown)
        {
            if (element == null)
                return;

            if (!_owned)
            {
                _owned = true;
                _found = HudOpacity.Remove(element, element.targetAlpha);
                ChatMinimal.OwnsChatTarget = true;
            }
            Write(element, HudOpacity.Apply(element, shown ? 1f : 0f));
        }

        /// <summary>Hands <paramref name="handBack"/> to the chat if Minimal owns it; a no-op otherwise.</summary>
        internal void Release(HUDElement element, float handBack)
        {
            if (!_owned)
                return;

            _owned = false;
            ChatMinimal.OwnsChatTarget = false;
            if (element != null)
                Write(element, handBack);
        }

        // As the idle fade's push: blocked, only the hand-back takes the value; else the live target, on a change.
        private static void Write(HUDElement element, float value)
        {
            CanvasGroup group = element.canvasGroup;
            if (HudSuppressionRegistry.IsSuppressed(group) || HudSuppressionRegistry.IsFadingIn(group))
            {
                HudSuppressionRegistry.UpdateHeldTarget(element, value);
                return;
            }

            if (element.targetAlpha != value)
                element.targetAlpha = value;
        }
    }
}
