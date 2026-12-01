using System;
using UnityEngine;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>A moment in a consumer's view that a theme may animate in its own style.</summary>
    public enum HudMotionCue
    {
        /// <summary>The view becomes visible.</summary>
        Show = 0,

        /// <summary>The view is about to hide.</summary>
        Hide = 1,

        /// <summary>The view's first appearance for a round or session.</summary>
        Intro = 2,

        /// <summary>The selected element changed.</summary>
        Select = 3,

        /// <summary>The local player took damage.</summary>
        Damage = 4,

        /// <summary>A scan pulse went out.</summary>
        ScanWave = 5,

        /// <summary>A new node or entry appeared in the view.</summary>
        NodeAppear = 6,

        /// <summary>The view entered a caution state.</summary>
        Warning = 7,

        /// <summary>The view stepped forward, such as a page, stage or counter.</summary>
        Advance = 8,

        /// <summary>A threat or alert level rose.</summary>
        Escalate = 9,

        /// <summary>Forwards vanilla <c>HUDManager.HUDAnimator</c> trigger <c>SmallHit</c> (#1523).</summary>
        SmallHit = 10,

        /// <summary>Forwards vanilla <c>HUDManager.HUDAnimator</c> trigger <c>CriticalHit</c> (#1523).</summary>
        CriticalHit = 11,

        /// <summary>Forwards vanilla <c>HUDManager.HUDAnimator</c> trigger <c>HealFromCritical</c> (#1523).</summary>
        HealFromCritical = 12,

        /// <summary>Forwards vanilla <c>HUDManager.weightCounterAnimator</c> trigger <c>GetItem</c> (#1523).</summary>
        GetItem = 13,

        /// <summary>Forwards vanilla <c>HUDManager.batteryBlinkUI</c> bool <c>blink</c> set true (#1523).</summary>
        BlinkOn = 14,

        /// <summary>Forwards vanilla <c>HUDManager.batteryBlinkUI</c> bool <c>blink</c> set false (#1523).</summary>
        BlinkOff = 15
    }

    /// <summary>
    /// One HUD theme's presentation, registered with <see cref="HudThemePackages"/> by the plugin that ships it.
    ///
    /// <para><b>Abstract class, not interface (#1523).</b> Later members arrive as virtuals with a
    /// neutral default, so a package compiled against an older Core keeps loading.</para>
    ///
    /// <para>Vanilla has no package: it is the stock HUD drawn with the colour preset, and every
    /// surface whose theme has no renderer keeps its consumer's own vanilla drawing.</para>
    /// </summary>
    public abstract class HudThemePackage
    {
        /// <summary>
        /// Binds the package to a non-Vanilla theme (Hairline or Immersive) and the name the settings list shows.
        /// </summary>
        /// <exception cref="ArgumentException">
        /// <paramref name="theme"/> is Vanilla or undefined (including the retired values 1 and 3), or
        /// <paramref name="displayName"/> is null or blank.
        /// </exception>
        protected HudThemePackage(HudTheme theme, string displayName)
        {
            if (theme == HudTheme.Vanilla || !HudThemes.IsDefined(theme))
                throw new ArgumentException($"A HUD theme package needs a defined non-Vanilla theme, not {theme}.", nameof(theme));
            if (string.IsNullOrWhiteSpace(displayName))
                throw new ArgumentException("A HUD theme package needs a display name.", nameof(displayName));

            Theme = theme;
            DisplayName = displayName;
        }

        /// <summary>The theme this package draws.</summary>
        public HudTheme Theme { get; }

        /// <summary>The theme's name in the settings list.</summary>
        public string DisplayName { get; }

        /// <summary>
        /// Whether the package can draw now, for example once its bundle has loaded. Read on
        /// <see cref="HudThemePackages.Register"/> and <see cref="HudThemePackages.Refresh"/> only;
        /// a getter that throws counts as unavailable.
        /// </summary>
        public abstract bool IsAvailable { get; }

        /// <summary>
        /// The renderer for <paramref name="surface"/>, or null to leave that surface's vanilla drawing.
        /// Read once per surface each time this package becomes the active one; a call that throws
        /// counts as null for that surface.
        /// </summary>
        public virtual HudSurfaceRenderer GetRenderer(HudSurface surface) => null;
    }

    /// <summary>A theme's presentation of one <see cref="HudSurface"/>.</summary>
    public abstract class HudSurfaceRenderer
    {
        /// <summary>
        /// Takes over the presentation of the consumer's view rooted at <paramref name="root"/>. The
        /// renderer may restyle, re-parent, hide or add children: it has full layout freedom. The
        /// consumer keeps writing its own content (texts, values) into its view.
        /// </summary>
        public abstract HudSurfaceAttachment Attach(Transform root);
    }

    /// <summary>A renderer's hold on one consumer view, released by <see cref="Dispose"/>.</summary>
    public abstract class HudSurfaceAttachment : IDisposable
    {
        /// <summary>
        /// Plays the theme's motion for <paramref name="cue"/> and returns its length in seconds.
        /// Zero means the theme has none and the consumer keeps its own motion.
        /// </summary>
        public virtual float Play(HudMotionCue cue) => 0f;

        /// <summary>
        /// Told when the consumer changed its view's content or structure. Called on change only,
        /// never per frame.
        /// </summary>
        public virtual void Refresh() { }

        /// <summary>
        /// Receives the consumer's data source for this view (#1523 S8), or null once the consumer withdrew
        /// it: right after the slot attaches this attachment while <see cref="HudSurfaceSlot.Source"/> is set,
        /// and on every <see cref="HudSurfaceSlot.SetSource"/> while attached. The default ignores it. An
        /// attachment that subscribes to <see cref="IHudSurfaceSource.Changed"/> unsubscribes in
        /// <see cref="Dispose"/>; the source belongs to the consumer and outlives the attachment.
        /// </summary>
        public virtual void BindSource(IHudSurfaceSource source) { }

        /// <summary>Releases the view and restores the consumer's view exactly as it was before attaching.</summary>
        public abstract void Dispose();
    }

    /// <summary>
    /// A consumer's data for its view, handed to the theme through <see cref="HudSurfaceSlot.SetSource"/>
    /// (#1523 S8), so a prefab theme can draw the content itself instead of restyling the consumer's
    /// objects. Neutral and optional: the consumer mutates its state in place, then raises
    /// <see cref="Changed"/>; nothing allocates per change.
    /// </summary>
    public interface IHudSurfaceSource
    {
        /// <summary>Raised after the consumer changed the state it exposes.</summary>
        event Action Changed;
    }
}
