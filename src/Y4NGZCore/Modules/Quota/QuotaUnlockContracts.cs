using System;
using System.Collections.Generic;
using System.Linq;

namespace Y4NGZCore.Modules.Quota
{
    /// <summary>
    /// The stable category IDs a quota unlock gate is asked about.
    ///
    /// <para>A category names <em>what kind of thing is gated</em>, never who owns it. Together
    /// with a stable per-item ID it is the whole key: <c>("assignment", "ShadowRaid")</c>,
    /// <c>("ship_upgrade", "FuelRefinery")</c>. Both halves reach configuration files that
    /// players edit — the milestone config lists these IDs verbatim — so renaming one silently
    /// un-gates everything it used to gate. Add a new ID instead.</para>
    ///
    /// <para><b>Why strings and not the feature enums.</b> The gate lives with the quota
    /// milestone configuration, which is Monitor Takeover's; the enums
    /// (<c>MoonContractType</c>, <c>ShipUpgradeId</c>) live in Contracted and Ship Systems. A
    /// gate typed on either enum forces the milestone owner to reference the feature assembly,
    /// which is the exact edge the split has to cut. The enum member <em>name</em> is already
    /// the config-file identity, so projecting it to a string at the boundary loses
    /// nothing.</para>
    /// </summary>
    public static class QuotaUnlockCategories
    {
        /// <summary>
        /// Per-moon objective assignments that begin rolling at a milestone.
        ///
        /// <para>Named <c>assignment</c> rather than after the feature that supplies them: this
        /// layer must not carry a feature's vocabulary, and the objective contracts already call
        /// the per-moon table the assignment table. The stable IDs inside the category are the
        /// producing feature's own names, which is where its vocabulary belongs.</para>
        /// </summary>
        public const string Assignment = "assignment";

        /// <summary>Ship upgrades unlocked for purchase at a milestone.</summary>
        public const string ShipUpgrade = "ship_upgrade";

        /// <summary>Terminal constellations unlocked at a milestone.</summary>
        public const string Constellation = "constellation";

        /// <summary>Suit unlockables hidden from the rack until a milestone.</summary>
        public const string Suit = "suit";

        /// <summary>Store items unavailable for purchase until a milestone.</summary>
        public const string StoreItem = "store_item";

        /// <summary>
        /// Moons that cannot be routed to until a milestone (#862). The stable ID is the moon's
        /// name as the terminal shows it; the gate owner strips a vanilla "41-" style prefix, so
        /// <c>Experimentation</c> and <c>41-Experimentation</c> name the same moon.
        /// </summary>
        public const string Moon = "moon";
    }

    /// <summary>
    /// Published by whichever assembly owns the quota milestone configuration, under
    /// <see cref="ModuleCapabilities.QuotaUnlocks"/>.
    ///
    /// <para><b>Absent: everything is unlocked.</b> Not "locked", and not an error. A profile
    /// without the milestone owner installed has no progression system at all, so gating
    /// anything would hide content the player has no way to earn. <see cref="QuotaUnlockGates"/>
    /// returns true for every query when nothing is registered, and every consumer therefore
    /// behaves exactly as it did before quota progression existed.</para>
    /// </summary>
    public interface IQuotaUnlockGate
    {
        /// <summary>
        /// True when <paramref name="stableId"/> in <paramref name="category"/> is available at
        /// <paramref name="completedQuotas"/> completed quotas.
        ///
        /// <para>An ID the gate has never heard of is <b>unlocked</b>: the configuration lists
        /// what is <em>held back</em>, so silence means "not gated". A gate that failed closed
        /// on unknown IDs would hide every item added by a mod the milestone config predates.</para>
        /// </summary>
        bool IsFeatureUnlocked(string category, string stableId, int completedQuotas);

        /// <summary>
        /// The completed-quota count at which <paramref name="stableId"/> unlocks, for a
        /// consumer that wants to say <em>when</em> rather than merely <em>whether</em>.
        /// Returns false when the ID is not gated at all.
        /// </summary>
        bool TryGetUnlockQuota(string category, string stableId, out int quota);
    }

    /// <summary>
    /// The catalogue side of the same boundary: which stable IDs exist in a category at all.
    ///
    /// <para><b>Why the milestone owner cannot enumerate them itself.</b> To send an
    /// authoritative unlock snapshot to clients the milestone owner has to name every ship
    /// upgrade and every contract that exists — and those lists are <c>Enum.GetValues</c> over
    /// types in the feature assemblies. Each owning module registers its own catalogue here
    /// instead, so the milestone owner enumerates whatever is installed and nothing more.</para>
    ///
    /// <para><b>Absent category:</b> an empty list. A snapshot built from an empty catalogue
    /// simply gates nothing in that category, which matches the absent-gate doctrine above.</para>
    ///
    /// <para>This is a plain static registry rather than a capability because it is many-slot
    /// by nature — one entry per category, each from a different assembly — and
    /// <see cref="ModuleCapabilityRegistry"/> is deliberately one-slot last-writer-wins.</para>
    /// </summary>
    public static class QuotaUnlockCatalogs
    {
        private static readonly object Gate = new object();

        private static readonly Dictionary<string, Func<IReadOnlyList<string>>> Sources =
            new Dictionary<string, Func<IReadOnlyList<string>>>(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] Empty = new string[0];

        /// <summary>
        /// Publishes the stable IDs that exist in <paramref name="category"/>. Last writer wins
        /// per category, matching the capability registry, so a module re-registering across a
        /// reload replaces its own entry. Returns false for a blank category or a null source.
        /// </summary>
        public static bool Register(string category, Func<IReadOnlyList<string>> source)
        {
            string key = ModuleCapabilityRegistry.Normalize(category);
            if (key.Length == 0 || source == null)
                return false;

            lock (Gate)
                Sources[key] = source;
            return true;
        }

        /// <summary>
        /// Removes <paramref name="category"/> only when <paramref name="source"/> is the
        /// registered delegate, so a late teardown cannot unpublish a newer catalogue.
        /// </summary>
        public static bool Unregister(string category, Func<IReadOnlyList<string>> source)
        {
            string key = ModuleCapabilityRegistry.Normalize(category);
            if (key.Length == 0 || source == null)
                return false;

            lock (Gate)
            {
                if (!Sources.TryGetValue(key, out Func<IReadOnlyList<string>> registered) ||
                    !ReferenceEquals(registered, source))
                {
                    return false;
                }

                Sources.Remove(key);
            }

            return true;
        }

        /// <summary>
        /// Every stable ID registered for <paramref name="category"/>, or an empty array when
        /// none is registered, the source returned null, or the source threw. Never null.
        /// </summary>
        public static IReadOnlyList<string> GetStableIds(string category)
        {
            string key = ModuleCapabilityRegistry.Normalize(category);
            if (key.Length == 0)
                return Empty;

            Func<IReadOnlyList<string>> source;
            lock (Gate)
            {
                if (!Sources.TryGetValue(key, out source))
                    return Empty;
            }

            try
            {
                return source() ?? (IReadOnlyList<string>)Empty;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "quota.catalog." + key,
                    $"[QuotaUnlocks] Catalogue for '{key}' failed: " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return Empty;
            }
        }

        /// <summary>Category IDs with a registered catalogue, ordinal-sorted. Diagnostics only.</summary>
        public static IReadOnlyList<string> RegisteredCategories
        {
            get
            {
                lock (Gate)
                    return Sources.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray();
            }
        }

        /// <summary>Drops every catalogue. Off-engine regression harnesses only.</summary>
        public static void ResetForTests()
        {
            lock (Gate)
                Sources.Clear();
        }
    }

    /// <summary>
    /// Consumer-side facade for <see cref="IQuotaUnlockGate"/>. Every member has the
    /// "everything is unlocked" answer built in, so no consumer writes the absence check and no
    /// consumer can accidentally fail closed.
    /// </summary>
    public static class QuotaUnlockGates
    {
        /// <summary>True when a gate is registered. Diagnostics only.</summary>
        public static bool IsAvailable =>
            ModuleCapabilityRegistry.IsAvailable(ModuleCapabilities.QuotaUnlocks);

        /// <summary>
        /// <see cref="IQuotaUnlockGate.IsFeatureUnlocked"/>, or <b>true</b> when no gate is
        /// registered, either ID is blank, or the gate threw. See the interface for why the
        /// absent answer is "unlocked".
        /// </summary>
        public static bool IsFeatureUnlocked(string category, string stableId, int completedQuotas)
        {
            string categoryKey = ModuleCapabilityRegistry.Normalize(category);
            string idKey = (stableId ?? string.Empty).Trim();
            if (categoryKey.Length == 0 || idKey.Length == 0)
                return true;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.QuotaUnlocks, out IQuotaUnlockGate gate))
            {
                return true;
            }

            try
            {
                return gate.IsFeatureUnlocked(categoryKey, idKey, completedQuotas);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "quota.isFeatureUnlocked",
                    $"[QuotaUnlocks] Gate failed for '{categoryKey}/{idKey}': " +
                    $"{ex.GetType().Name}: {ex.Message}. Treating it as unlocked.");
                return true;
            }
        }

        /// <summary>
        /// <see cref="IQuotaUnlockGate.TryGetUnlockQuota"/>, or false with
        /// <paramref name="quota"/> zero when no gate is registered or the gate threw — "not
        /// gated", which is the same answer the absent gate gives
        /// <see cref="IsFeatureUnlocked"/>.
        /// </summary>
        public static bool TryGetUnlockQuota(string category, string stableId, out int quota)
        {
            quota = 0;
            string categoryKey = ModuleCapabilityRegistry.Normalize(category);
            string idKey = (stableId ?? string.Empty).Trim();
            if (categoryKey.Length == 0 || idKey.Length == 0)
                return false;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.QuotaUnlocks, out IQuotaUnlockGate gate))
            {
                return false;
            }

            try
            {
                return gate.TryGetUnlockQuota(categoryKey, idKey, out quota);
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "quota.tryGetUnlockQuota",
                    $"[QuotaUnlocks] Gate failed for '{categoryKey}/{idKey}': " +
                    $"{ex.GetType().Name}: {ex.Message}");
                quota = 0;
                return false;
            }
        }
    }

    /// <summary>
    /// Unlocks that happen <em>outside</em> the quota milestone configuration but still land on
    /// a quota, published under <see cref="ModuleCapabilities.ExternalQuotaUnlocks"/>.
    ///
    /// <para><b>Why this exists as its own contract.</b> The quota reward screen lists what the
    /// crew just earned, and some of that is not in the milestone config at all: the terminal's
    /// own constellation rules — sourced from a companion mod's config file — can unlock a
    /// constellation at a quota the milestone owner has never heard of. The reward screen used
    /// to read those rules directly, which is the milestone owner reaching into the terminal's
    /// assembly for a list it cannot itself derive.</para>
    ///
    /// <para><b>Absent:</b> an empty list. The reward screen shows the milestone unlocks and
    /// nothing else, which is exactly right for a profile with no terminal-side rules.</para>
    /// </summary>
    public interface IExternalQuotaUnlockSource
    {
        /// <summary>
        /// Every stable ID in <paramref name="category"/> that is unlocked once
        /// <paramref name="completedQuotas"/> quotas are done. A <em>cumulative</em> set, not a
        /// delta: the caller asks twice and differences the answers, because only the caller
        /// knows which quota it is announcing. Never null.
        /// </summary>
        IReadOnlyList<string> GetUnlockedAtQuota(string category, int completedQuotas);
    }

    /// <summary>Consumer-side facade for <see cref="IExternalQuotaUnlockSource"/>.</summary>
    public static class ExternalQuotaUnlocks
    {
        private static readonly string[] Empty = new string[0];

        /// <summary>
        /// <see cref="IExternalQuotaUnlockSource.GetUnlockedAtQuota"/>, or an empty list when
        /// no source is registered, the category is blank, or the source threw. Never null.
        /// </summary>
        public static IReadOnlyList<string> GetUnlockedAtQuota(string category, int completedQuotas)
        {
            string key = ModuleCapabilityRegistry.Normalize(category);
            if (key.Length == 0)
                return Empty;

            if (!ModuleCapabilityRegistry.TryGet(
                    ModuleCapabilities.ExternalQuotaUnlocks, out IExternalQuotaUnlockSource source))
            {
                return Empty;
            }

            try
            {
                return source.GetUnlockedAtQuota(key, completedQuotas) ?? (IReadOnlyList<string>)Empty;
            }
            catch (Exception ex)
            {
                ModuleDiagnostics.WarnOnce(
                    "quota.externalUnlocks",
                    $"[QuotaUnlocks] External unlock source failed for '{key}': " +
                    $"{ex.GetType().Name}: {ex.Message}");
                return Empty;
            }
        }
    }

    /// <summary>
    /// The one presentation-policy read that crosses out of the quota milestone owner:
    /// whether the reward screen is presented as a typed ceremony or as a plain hold.
    ///
    /// <para>It is a policy, not a surface — the surface arbitration lives in
    /// <c>Y4NGZCore.Modules.Monitor</c>. The ship monitor row asks this to decide whether to
    /// run its ceremony ribbon, and it must not have to name the milestone owner's config to
    /// find out.</para>
    ///
    /// <para><b>Absent: false.</b> No milestone owner means no ceremony ever runs, so a
    /// consumer that skips its ceremony path is correct rather than degraded.</para>
    /// </summary>
    public interface IQuotaPresentationPolicy
    {
        /// <summary>True when the reward screen should be presented as a typed ceremony.</summary>
        bool RewardsCeremonyEnabled { get; }
    }

    /// <summary>Consumer-side facade for <see cref="IQuotaPresentationPolicy"/>.</summary>
    public static class QuotaPresentationPolicy
    {
        /// <summary>
        /// <see cref="IQuotaPresentationPolicy.RewardsCeremonyEnabled"/>, or false when no
        /// policy is registered or the policy threw.
        /// </summary>
        public static bool RewardsCeremonyEnabled
        {
            get
            {
                if (!ModuleCapabilityRegistry.TryGet(
                        ModuleCapabilities.QuotaPresentationPolicy,
                        out IQuotaPresentationPolicy policy))
                {
                    return false;
                }

                try
                {
                    return policy.RewardsCeremonyEnabled;
                }
                catch (Exception ex)
                {
                    ModuleDiagnostics.WarnOnce(
                        "quota.rewardsCeremonyEnabled",
                        "[QuotaUnlocks] Presentation policy failed: " +
                        $"{ex.GetType().Name}: {ex.Message}");
                    return false;
                }
            }
        }
    }
}
