namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// The ammo a HUD ammo row shows, published by the mod that owns the row (Better Armory) for a HUD theme that
    /// draws it itself, and the theme's claim on a compact row layout. Readers poll <see cref="Version"/>; nothing here
    /// raises an event.
    ///
    /// <para><b>Publisher.</b> <see cref="Register"/> once, then every pass one of <see cref="PublishMagazine"/>,
    /// <see cref="PublishMeter"/> or <see cref="ClearAmmo"/>, and <see cref="PublishThrowable"/>; <see cref="Clear"/>
    /// when the rows hide or are rebuilt, <see cref="Unregister"/> on shutdown. Every setter compares with the stored
    /// state and moves <see cref="Version"/> only on a change, so an equal call is a no-op and the publisher keeps no
    /// change cache of its own.</para>
    ///
    /// <para><b>Compact claim.</b> One owner at a time, by reference: <see cref="RequestCompact"/> by another live owner
    /// is refused with one warning, <see cref="ReleaseCompact"/> clears only the owner's own claim, and a destroyed
    /// owner stops counting the next time <see cref="IsCompactRequested"/> is asked. Neither <see cref="Register"/>
    /// nor <see cref="Unregister"/> touches the claim. While a claim stands the publisher lays its rows out compact and
    /// the theme draws the ammo part from the published values; without one the publisher draws its stock layout.</para>
    ///
    /// <para><b>Binding.</b> The publisher binds this type by name (<c>Type.GetType</c> of
    /// <c>Y4NGZCompany.Experience.UITheme.HudAmmoReadout, Y4NGZCore</c>), checks <see cref="ProtocolVersion"/> and binds
    /// each method once as a typed delegate, as with <see cref="HudRoundEndRank"/>; every argument is a primitive, a
    /// string or a <see cref="UnityEngine.Object"/>.</para>
    ///
    /// <para>Main thread only. Client-local presentation; nothing here replicates.</para>
    /// </summary>
    public static class HudAmmoReadout
    {
        /// <summary>Bumped only for a breaking change to a member a publisher binds.</summary>
        public const int ProtocolVersion = 1;

        /// <summary>No ammo row shows.</summary>
        public const int KindNone = 0;

        /// <summary>A magazine: <see cref="Magazine"/>, <see cref="Size"/> and <see cref="Reserve"/>.</summary>
        public const int KindMagazine = 1;

        /// <summary>A rev meter: <see cref="Percent"/>, <see cref="Fill"/> and an optional <see cref="Prompt"/>.</summary>
        public const int KindRev = 2;

        /// <summary>A tank meter, read as <see cref="KindRev"/>.</summary>
        public const int KindTank = 3;

        private static bool _hasPublisher;
        private static int _version;
        private static int _kind;
        private static int _weapon;
        private static int _magazine;
        private static int _size;
        private static int _reserve;
        private static int _percent;
        private static float _fill;
        private static string _prompt;
        private static bool _promptDanger;
        private static bool _throwableShown;
        private static UnityEngine.Object _claimant;
        private static UnityEngine.Object _refused;

        /// <summary>True between <see cref="Register"/> and <see cref="Unregister"/>.</summary>
        public static bool HasPublisher => _hasPublisher;

        /// <summary>Moves on every change of a stored value, of <see cref="HasPublisher"/> and of the claim; wraps.</summary>
        public static int Version => _version;

        /// <summary><see cref="KindNone"/>, <see cref="KindMagazine"/>, <see cref="KindRev"/> or <see cref="KindTank"/>.</summary>
        public static int Kind => _kind;

        /// <summary>The shown weapon's instance id; 0 with no ammo row.</summary>
        public static int Weapon => _weapon;

        /// <summary>The loaded rounds, 0 or more.</summary>
        public static int Magazine => _magazine;

        /// <summary>The magazine's size, 0 when unknown.</summary>
        public static int Size => _size;

        /// <summary>The rounds in reserve, 0 or more.</summary>
        public static int Reserve => _reserve;

        /// <summary>A meter's percent, 0 to 100.</summary>
        public static int Percent => _percent;

        /// <summary>A meter's fill, 0 to 1.</summary>
        public static float Fill => _fill;

        /// <summary>The text that replaces a meter's percent, or null.</summary>
        public static string Prompt => _prompt;

        /// <summary>True when <see cref="Prompt"/> is a warning.</summary>
        public static bool PromptDanger => _promptDanger;

        /// <summary>True while an ammo row shows (<see cref="Kind"/> is not <see cref="KindNone"/>).</summary>
        public static bool AmmoShown => _kind != KindNone;

        /// <summary>True while the throwable row shows, its fade-out included.</summary>
        public static bool ThrowableShown => _throwableShown;

        /// <summary>A publisher is present.</summary>
        public static void Register()
        {
            if (_hasPublisher)
                return;
            _hasPublisher = true;
            Bump();
        }

        /// <summary>No publisher any more; every value goes back to <see cref="Clear"/>'s. The claim stays.</summary>
        public static void Unregister()
        {
            bool changed = _hasPublisher;
            _hasPublisher = false;
            changed |= Store(KindNone, 0, 0, 0, 0, 0, 0f, null, false);
            changed |= SetThrowable(false);
            if (changed)
                Bump();
        }

        /// <summary>
        /// A magazine weapon: <paramref name="weapon"/> is its instance id, <paramref name="size"/> 0 when unknown; a
        /// negative magazine, size or reserve reads as 0.
        /// </summary>
        public static void PublishMagazine(int weapon, int magazine, int size, int reserve)
        {
            if (Store(KindMagazine, weapon, Positive(magazine), Positive(size), Positive(reserve), 0, 0f, null, false))
                Bump();
        }

        /// <summary>
        /// A meter (<paramref name="kind"/> <see cref="KindRev"/> or <see cref="KindTank"/>; any other kind changes
        /// nothing). <paramref name="percent"/> clamps to 0..100 and <paramref name="fill"/> to 0..1;
        /// <paramref name="prompt"/>, null or empty for none, replaces the percent.
        /// </summary>
        public static void PublishMeter(int weapon, int kind, int percent, float fill, string prompt, bool promptDanger)
        {
            if (kind != KindRev && kind != KindTank)
                return;
            int clampedPercent = percent < 0 ? 0 : percent > 100 ? 100 : percent;
            float clampedFill = fill > 0f ? (fill < 1f ? fill : 1f) : 0f;
            if (Store(kind, weapon, 0, 0, 0, clampedPercent, clampedFill, string.IsNullOrEmpty(prompt) ? null : prompt, promptDanger))
                Bump();
        }

        /// <summary>No ammo row: <see cref="KindNone"/>, every number 0, no prompt.</summary>
        public static void ClearAmmo()
        {
            if (Store(KindNone, 0, 0, 0, 0, 0, 0f, null, false))
                Bump();
        }

        /// <summary>Whether the throwable row shows.</summary>
        public static void PublishThrowable(bool shown)
        {
            if (SetThrowable(shown))
                Bump();
        }

        /// <summary><see cref="ClearAmmo"/> and the throwable row hidden.</summary>
        public static void Clear()
        {
            bool changed = Store(KindNone, 0, 0, 0, 0, 0, 0f, null, false);
            changed |= SetThrowable(false);
            if (changed)
                Bump();
        }

        /// <summary>
        /// Claims the compact layout for <paramref name="owner"/>. A null or destroyed owner and the current owner
        /// change nothing; another live owner's claim refuses it with one warning per refused owner.
        /// </summary>
        public static void RequestCompact(UnityEngine.Object owner)
        {
            if (owner == null || ReferenceEquals(owner, _claimant))
                return;
            if (_claimant != null)
            {
                if (!ReferenceEquals(owner, _refused))
                {
                    _refused = owner;
                    Y4NGZCore.CoreDiagnostics.Log.LogWarning(
                        $"[Y4NGZCore.HudAmmoReadout] Compact ammo layout asked for by {owner} while {_claimant} holds it; refused, the first claim stays.");
                }

                return;
            }

            _claimant = owner;
            _refused = null;
            Bump();
        }

        /// <summary>Drops the claim when <paramref name="owner"/> holds it (by reference, destroyed or not).</summary>
        public static void ReleaseCompact(UnityEngine.Object owner)
        {
            if ((object)owner == null || !ReferenceEquals(owner, _claimant))
                return;
            _claimant = null;
            Bump();
        }

        /// <summary>
        /// True while a live owner holds the claim. A destroyed owner's claim is dropped here and reads false.
        /// Allocation-free.
        /// </summary>
        public static bool IsCompactRequested()
        {
            if ((object)_claimant == null)
                return false;
            if (_claimant != null)
                return true;
            _claimant = null;
            Bump();
            return false;
        }

        /// <summary>Everything, the claim included, back to its initial state. Tests only.</summary>
        internal static void ResetForTests()
        {
            _hasPublisher = false;
            _version = 0;
            Store(KindNone, 0, 0, 0, 0, 0, 0f, null, false);
            _throwableShown = false;
            _claimant = null;
            _refused = null;
        }

        private static bool Store(int kind, int weapon, int magazine, int size, int reserve, int percent, float fill, string prompt, bool promptDanger)
        {
            if (_kind == kind && _weapon == weapon && _magazine == magazine && _size == size && _reserve == reserve
                && _percent == percent && _fill == fill && string.Equals(_prompt, prompt) && _promptDanger == promptDanger)
            {
                return false;
            }

            _kind = kind;
            _weapon = weapon;
            _magazine = magazine;
            _size = size;
            _reserve = reserve;
            _percent = percent;
            _fill = fill;
            _prompt = prompt;
            _promptDanger = promptDanger;
            return true;
        }

        private static bool SetThrowable(bool shown)
        {
            if (_throwableShown == shown)
                return false;
            _throwableShown = shown;
            return true;
        }

        private static int Positive(int value) => value < 0 ? 0 : value;

        private static void Bump() => _version = unchecked(_version + 1);
    }
}
