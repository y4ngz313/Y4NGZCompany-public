using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>
    /// The HUD's sounds the insanity HUD dropout silences while the HUD is gone: from <see cref="Begin"/> to
    /// <see cref="End"/> a <c>PlayOneShot</c> on the HUD's dialogue source plays nothing, and one on the HUD's UI source
    /// plays nothing when its clip is a listed HUD cue. Every other source, and every other clip on the UI source (the
    /// damage and fall-damage sounds, the critical-injury cue, the ship's alarm horn), plays. A skipped sound is never
    /// replayed. <c>HudDropoutAudioPatch</c> asks <see cref="Plays"/> for every <c>PlayOneShot</c>; the sources and the
    /// cues are the HUD's when the HUD went, and <see cref="End"/> lets go of them, so nothing here outlives the HUD it
    /// was filled from. Reference compares, and on a match Unity's null check, so a source or cue Unity has destroyed is
    /// never silenced and the call goes on to vanilla's own handling; nothing allocates. Client-local.
    /// </summary>
    internal static class HudDropoutCues
    {
        /// <summary>The most single cues one fill holds.</summary>
        internal const int MaxClips = 24;

        /// <summary>The most cue lists one fill holds.</summary>
        internal const int MaxLists = 4;

        private static readonly AudioClip[] Clips = new AudioClip[MaxClips];
        private static readonly AudioClip[][] Lists = new AudioClip[MaxLists][];
        private static int _clipCount;
        private static int _listCount;
        private static AudioSource _ui;
        private static AudioSource _dialogue;

        /// <summary>
        /// True from <see cref="Begin"/> to <see cref="End"/>. The patch reads it first, so a <c>PlayOneShot</c> while
        /// false costs that one read; only <see cref="Begin"/> and <see cref="End"/> write it.
        /// </summary>
        internal static bool Silent;

        /// <summary>
        /// Silences <paramref name="dialogue"/> whole and, on <paramref name="ui"/>, the cues <see cref="Add(AudioClip)"/>
        /// and <see cref="Add(AudioClip[])"/> name next; any earlier fill is dropped.
        /// </summary>
        internal static void Begin(AudioSource ui, AudioSource dialogue)
        {
            End();
            _ui = ui;
            _dialogue = dialogue;
            Silent = true;
        }

        /// <summary>One cue on the UI source; none and one past <see cref="MaxClips"/> are left out.</summary>
        internal static void Add(AudioClip clip)
        {
            if ((object)clip != null && _clipCount < MaxClips)
                Clips[_clipCount++] = clip;
        }

        /// <summary>A list of cues on the UI source, read where it lies; none and one past <see cref="MaxLists"/> are left out.</summary>
        internal static void Add(AudioClip[] clips)
        {
            if (clips != null && _listCount < MaxLists)
                Lists[_listCount++] = clips;
        }

        /// <summary>Every sound plays again, and the sources and cues are let go.</summary>
        internal static void End()
        {
            Silent = false;
            _ui = null;
            _dialogue = null;
            System.Array.Clear(Clips, 0, _clipCount);
            System.Array.Clear(Lists, 0, _listCount);
            _clipCount = 0;
            _listCount = 0;
        }

        /// <summary>
        /// Whether a <c>PlayOneShot</c> of <paramref name="clip"/> on <paramref name="source"/> plays: always while not
        /// <see cref="Silent"/>; while silent, never on the dialogue source and, on the UI source, only for a clip that is
        /// not a listed cue. The sources are compared first, so a sound on any other source costs two compares. A matched
        /// source or cue that Unity has destroyed plays, so the call reaches vanilla's own handling of it.
        /// </summary>
        internal static bool Plays(AudioSource source, AudioClip clip)
        {
            if (!Silent || (object)source == null)
                return true;
            if (ReferenceEquals(source, _dialogue))
                return _dialogue == null;
            if (!ReferenceEquals(source, _ui) || _ui == null)
                return true;
            if ((object)clip == null)
                return true;

            for (int i = 0; i < _clipCount; i++)
            {
                if (ReferenceEquals(Clips[i], clip))
                    return clip == null;
            }

            for (int i = 0; i < _listCount; i++)
            {
                AudioClip[] list = Lists[i];
                for (int j = 0; j < list.Length; j++)
                {
                    if (ReferenceEquals(list[j], clip))
                        return clip == null;
                }
            }

            return true;
        }
    }
}
