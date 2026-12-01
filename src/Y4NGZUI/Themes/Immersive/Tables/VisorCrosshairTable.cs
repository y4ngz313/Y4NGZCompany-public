using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The crosshair set the visor draws on Under under the Immersive frame: the combat reticle's bars, cues and hit marker,
    /// the interaction cursor's ring, the hold track and arc, and the cursor's tip row. Radii, gaps and reaches are px of a
    /// 1440-high screen, carried to frame px through the picture's gains (<see cref="VisorPictureView"/>); stroke widths, caps
    /// and the hit stroke are frame px, as every visor stroke is. Levels are the ink's, before the ink's 0.95.
    /// </summary>
    internal static class VisorCrosshairTable
    {
        // ----------------------------------------------------------------------------------------------- the reticle

        /// <summary>A bar's minor side, frame px; a square pip keeps its own side.</summary>
        internal const float BarStroke = 2f;

        internal const float WeaponLevel = 0.85f; // times the weapon's share, held to 1
        internal const float CueLevel = 1f; // times the cue's share
        internal const float DisabledCueLevel = 0.4f; // the disabled interactable's cue, times its share

        /// <summary>The hit marker's stroke at hit scale 1, frame px; it scales with the marker.</summary>
        internal const float HitStroke = 2.6f;

        /// <summary>The hit marker's colour, #3AA8FF.</summary>
        internal static readonly Color32 HitColour = new Color32(0x3A, 0xA8, 0xFF, 255);

        // ----------------------------------------------------------------------------------------------- the cursor

        internal const float RingRadius = 17f;
        internal const float RingStroke = 2f;
        internal const float RingLevel = 0.85f;
        internal const float DisabledRingLevel = 0.4f;

        /// <summary>The hold's radius with no weapon reticle drawn; with one, the weapon's radius less <see cref="HoldInset"/>, held to <see cref="HoldRadiusMin"/> .. this.</summary>
        internal const float HoldRadius = 23f;
        internal const float HoldRadiusMin = 12f;
        internal const float HoldInset = 5f;

        internal const float TrackStroke = 1.6f; // the unlit track: no halo, its dark edge only
        internal const float TrackLevel = 0.28f;
        internal const float ArcStroke = 2f; // the lit arc, clockwise from the top
        internal const float ArcLevel = 1f;

        /// <summary>Points round a whole circle; an arc takes its share of them.</summary>
        internal const int CirclePoints = 64;

        // ----------------------------------------------------------------------------------------------- the tip row

        /// <summary>The ring's or the hold's reach is its radius and this.</summary>
        internal const float ReachPad = 1f;

        internal const float TipGap = 14f; // from the outermost mark right of the centre to the label
        internal const float KeyGap = 9f; // from the label's end to the key cap

        /// <summary>The tip row's label: the control tips' label style, left-aligned.</summary>
        internal static readonly VisorText TipLabel = new VisorText
        {
            Cap = VisorTipsTable.Label.Cap, Spacing = VisorTipsTable.Label.Spacing, Level = VisorTipsTable.Label.Level,
            Align = VisorAlign.Left,
        };

        internal const float KeyLevel = VisorTipsTable.PictureLevel;
        internal const float DisabledLabelShare = 0.55f; // the label's level and the key's, times these, for a disabled cursor
        internal const float DisabledKeyShare = 0.9f;
    }
}
