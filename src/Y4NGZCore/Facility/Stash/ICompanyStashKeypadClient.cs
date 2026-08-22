using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZCompany.Facility.Stash
{
    /// <summary>
    /// The seam <see cref="CompanyStashKeypadInteractor"/> drives instead of naming its two
    /// owners directly.
    ///
    /// The keypad is generic hardware: it finds button meshes, builds interact triggers,
    /// animates presses, and paints a four-slot display. What a press <em>means</em> belongs
    /// to whatever the keypad is bolted to. Before #393 that was hard-coded as "the Company
    /// Stash, or else the Defuse bomb", which made one file depend on both plugins at once.
    /// Now the keypad lives in Y4NGZCore and each owner registers itself by implementing
    /// this interface on the component the keypad sits under - LethalCCTV's
    /// <c>CompanyStashController</c> on one side, Y4NGZCompany's <c>DefuseBombController</c>
    /// on the other. The interactor resolves it with <c>GetComponentInParent</c>, so nothing
    /// has to wire the reference up by hand.
    /// </summary>
    public interface ICompanyStashKeypadClient
    {
        /// <summary>True while presses should be accepted and animated.</summary>
        bool IsKeypadInteractable();

        /// <summary>True when the local player has typed at least one digit not yet submitted.</summary>
        bool HasLocalKeypadInput { get; }

        /// <summary>Hover tip for one button; <c>-1</c> is <see cref="CompanyStashKeypadInteractor.EnterButton"/>.</summary>
        string GetKeypadButtonTip(int button);

        /// <summary>Hover tip shown while <see cref="IsKeypadInteractable"/> is false.</summary>
        string GetKeypadDisabledTip();

        /// <summary>Applies one press on this client. The owner owns any networking that follows.</summary>
        void PressKeypadButtonLocally(int button, PlayerControllerB player);

        /// <summary>Display text to show when a press arrives while the keypad is locked.</summary>
        string GetKeypadLockedDisplayText();

        /// <summary>Display state that pairs with <see cref="GetKeypadLockedDisplayText"/>.</summary>
        CompanyStashKeypadDisplayState GetKeypadLockedDisplayState();

        /// <summary>
        /// True when the interactor may synthesize a TextMeshPro display onto the nearest
        /// panel surface if the prefab ships without one. The bomb authors its own display,
        /// so it declines; the stash prefab may or may not have one, so it accepts.
        /// </summary>
        bool AllowsFallbackDisplayText { get; }

        /// <summary>
        /// True when the interactor may synthesize primitive cube buttons for any digit whose
        /// mesh it could not find. The bomb declines - a floating cube grid on a defusable
        /// bomb reads as a bug - and gets <see cref="MissingButtonVisualsWarning"/> logged once
        /// instead.
        /// </summary>
        bool AllowsFallbackButtonVisuals { get; }

        /// <summary>
        /// One-shot warning text used when <see cref="AllowsFallbackButtonVisuals"/> is false
        /// and a button mesh is missing. Null suppresses the log.
        /// </summary>
        string MissingButtonVisualsWarning { get; }
    }
}
