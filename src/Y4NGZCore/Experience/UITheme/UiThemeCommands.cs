using System;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The write side of the shared UI theme, for callers that may not reference the plugin
    /// owning it.
    ///
    /// <para><b>Why this exists (#731).</b> <see cref="UiThemeState"/> is the neutral read side
    /// (#613): the theme owner pushes the selected palette here and every other assembly reads it.
    /// The theme owner is Y4NGZUI, which is optional for every Y4NGZ package — including
    /// Contracted, whose legacy reflection facade (<c>Y4NGZCompany.Experience.UITheme.UiTheme</c>)
    /// still has to expose <c>Refresh</c>, the preview/commit calls and the two switches to
    /// already-shipped consumers that resolve it by name. Those members used to call Y4NGZUI
    /// directly; they call the handlers here instead, and Y4NGZUI installs the handlers when it
    /// binds its config.</para>
    ///
    /// <para><b>No owner installed:</b> the preview and commit calls are no-ops, there is no
    /// preview and no general-UI overhaul, and <see cref="Refresh"/> re-publishes the current
    /// <see cref="UiThemeState"/> preset so listeners still get their "apply the palette to UI
    /// created since the last change" pass — with the Default palette, which is exactly what that
    /// profile renders.</para>
    ///
    /// <para>Client-local presentation. Nothing here replicates.</para>
    /// </summary>
    public static class UiThemeCommands
    {
        /// <summary>Installed by the theme owner. Answers whether an uncommitted preview is showing.</summary>
        public static Func<bool> HasPreviewProbe;

        /// <summary>Installed by the theme owner. Answers whether its general-UI overhaul is on.</summary>
        public static Func<bool> GlobalUiOverhaulEnabledProbe;

        /// <summary>Installed by the theme owner. Shows a preset without committing it.</summary>
        public static Action<HudColorPreset> PreviewPresetHandler;

        /// <summary>Installed by the theme owner. Commits the showing preview.</summary>
        public static Action CommitPreviewHandler;

        /// <summary>Installed by the theme owner. Discards the showing preview.</summary>
        public static Action RevertPreviewHandler;

        /// <summary>Installed by the theme owner. Commits a preset directly.</summary>
        public static Action<HudColorPreset> CommitPresetHandler;

        /// <summary>Installed by the theme owner. Re-applies the current palette to live UI.</summary>
        public static Action RefreshHandler;

        /// <summary>True while an uncommitted preview is showing. False with no owner.</summary>
        public static bool HasPreview => Probe(HasPreviewProbe);

        /// <summary>True while the owner's general-UI overhaul is on. False with no owner.</summary>
        public static bool GlobalUiOverhaulEnabled => Probe(GlobalUiOverhaulEnabledProbe);

        public static void PreviewPreset(HudColorPreset preset) => Invoke(PreviewPresetHandler, preset);

        public static void CommitPreview() => Invoke(CommitPreviewHandler);

        public static void RevertPreview() => Invoke(RevertPreviewHandler);

        public static void CommitPreset(HudColorPreset preset) => Invoke(CommitPresetHandler, preset);

        /// <summary>
        /// Re-applies the current palette once to UI created after the last change. With no owner
        /// installed this re-publishes <see cref="UiThemeState"/> itself, so the pass still runs.
        /// </summary>
        public static void Refresh()
        {
            Action handler = RefreshHandler;
            if (handler == null)
            {
                UiThemeState.Publish(UiThemeState.CurrentPreset);
                return;
            }

            Invoke(handler);
        }

        /// <summary>
        /// Forgets every handler. For off-engine regression harnesses; the shipped runtime never
        /// calls it.
        /// </summary>
        public static void ResetForTests()
        {
            HasPreviewProbe = null;
            GlobalUiOverhaulEnabledProbe = null;
            PreviewPresetHandler = null;
            CommitPreviewHandler = null;
            RevertPreviewHandler = null;
            CommitPresetHandler = null;
            RefreshHandler = null;
        }

        private static bool Probe(Func<bool> probe)
        {
            if (probe == null)
                return false;

            try
            {
                return probe();
            }
            catch
            {
                return false;
            }
        }

        private static void Invoke(Action handler)
        {
            if (handler == null)
                return;

            try
            {
                handler();
            }
            catch (Exception ex)
            {
                Y4NGZCore.Modules.ModuleDiagnostics.WarnOnce(
                    "uiTheme.commands",
                    $"[UiThemeCommands] The theme owner's handler threw: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static void Invoke(Action<HudColorPreset> handler, HudColorPreset preset)
        {
            if (handler == null)
                return;

            try
            {
                handler(preset);
            }
            catch (Exception ex)
            {
                Y4NGZCore.Modules.ModuleDiagnostics.WarnOnce(
                    "uiTheme.commands",
                    $"[UiThemeCommands] The theme owner's handler threw: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
