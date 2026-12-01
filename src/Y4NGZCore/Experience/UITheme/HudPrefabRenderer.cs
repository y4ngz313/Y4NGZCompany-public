using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZCompany.Experience.UITheme
{
    /// <summary>
    /// A surface drawn by a Unity-authored prefab instead of code (#1523). <see cref="Attach"/> rents the
    /// prefab, instantiates it once under the theme canvas (or, #1523 S8, under the consumer's view root
    /// itself), binds every contract path and hides the stock view through <see cref="HudSuppressionRegistry"/>;
    /// the attachment's typed view (<see cref="IHudVitalsView"/>, <see cref="IHudHotbarView"/>,
    /// <see cref="IHudClockView"/>, and the group 2 views) is how the consumer writes values. A prefab missing
    /// a bind point logs each gap once, turns <see cref="IsComplete"/> false and leaves the stock view untouched
    /// for this renderer's lifetime. An optional point it leaves out is logged once and only its setters do
    /// nothing.
    /// </summary>
    public abstract class HudPrefabRenderer : HudSurfaceRenderer
    {
        private readonly IHudPrefabSource _source;
        // Null: the instance goes under the view root it attaches to (#1523 S8).
        private readonly Func<Transform> _parent;
        private readonly List<HudPrefabAttachment> _attachments = new List<HudPrefabAttachment>();
        private bool _absentLogged;

        /// <summary>Binds the renderer to a contract key, the theme's prefab source and the canvas the instance goes under.</summary>
        /// <exception cref="ArgumentException"><paramref name="key"/> is not a <see cref="HudPrefabContract.Keys"/> entry.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="parent"/> is null.</exception>
        protected HudPrefabRenderer(string key, IHudPrefabSource source, Func<Transform> parent)
            : this(key, source)
        {
            _parent = parent ?? throw new ArgumentNullException(nameof(parent));
        }

        /// <summary>
        /// Binds the renderer to a contract key and the theme's prefab source; the instance goes under the
        /// view root it attaches to, so it rides along with the consumer's own placement (#1523 S8).
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="key"/> is not a <see cref="HudPrefabContract.Keys"/> entry.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
        protected HudPrefabRenderer(string key, IHudPrefabSource source)
        {
            if (!HudPrefabContract.TryNormalizeKey(key, out string canonical))
                throw new ArgumentException($"No HUD prefab contract for '{key}'.", nameof(key));

            Key = canonical;
            _source = source ?? throw new ArgumentNullException(nameof(source));
        }

        /// <summary>The canonical <see cref="HudPrefabContract"/> key this renderer instantiates.</summary>
        public string Key { get; }

        /// <summary>False once an instance lacked a bind point; the renderer then never attaches again.</summary>
        public bool IsComplete { get; private set; } = true;

        /// <summary>
        /// True while an attachment this renderer made is adopted, not yet disposed, and its instance was
        /// not destroyed with its canvas. A surface the prefab carries (<see cref="HudHideOnlyRenderer"/>)
        /// hides its stock view only while this holds. Allocation-free; safe to read every frame.
        /// </summary>
        public bool HasLiveAttachment
        {
            get
            {
                for (int i = 0; i < _attachments.Count; i++)
                {
                    if (_attachments[i].Alive)
                        return true;
                }
                return false;
            }
        }

        /// <summary>
        /// Instantiates the prefab under the theme canvas (or under <paramref name="root"/> for a renderer built
        /// without a parent) and hides the stock view rooted at <paramref name="root"/>; null keeps the vanilla
        /// view (incomplete prefab, no canvas, nothing rented).
        /// </summary>
        public sealed override HudSurfaceAttachment Attach(Transform root)
        {
            if (!IsComplete || root == null)
                return null;

            Transform parent = _parent != null ? _parent() : root;
            if (parent == null)
                return null;

            IHudPrefabLease lease = _source.Rent();
            if (lease == null)
                return null;

            GameObject instance = null;
            HudPrefabAttachment adopted = null;
            try
            {
                GameObject prefab = lease.Prefab;
                if (prefab == null)
                    return null;

                instance = UnityEngine.Object.Instantiate(prefab, parent, false);
                var binding = new HudPrefabBinding(instance);
                HudPrefabAttachment attachment = CreateAttachment(binding);
                if (binding.Failures != null)
                {
                    RejectIncomplete(binding.Failures);
                    return null;
                }

                attachment.Adopt(root, lease, this);
                _attachments.Add(attachment);
                adopted = attachment;

                if (binding.Absent != null && !_absentLogged)
                {
                    _absentLogged = true;
                    Debug.Log($"[Y4NGZCore] HUD prefab {Key}: optional {string.Join(", ", binding.Absent)} absent; their setters do nothing.");
                }
            }
            finally
            {
                // Every exit that did not hand the instance to an attachment leaves the stock view as
                // it was: nothing was suppressed yet, so only the instance and the lease go. Immediate,
                // because the lease may close the bundle and Destroy waits for the end of the frame.
                if (adopted == null)
                {
                    if (instance != null)
                        UnityEngine.Object.DestroyImmediate(instance);
                    lease.Dispose();
                }
            }

            // #1523 (S3): a surface this prefab carries hides its stock view in the same call.
            HudPrefabAttachment.FollowCarriers();
            return adopted;
        }

        /// <summary>Resolves the concrete attachment's bind points from a fresh instance.</summary>
        internal abstract HudPrefabAttachment CreateAttachment(HudPrefabBinding binding);

        /// <summary>Drops a disposed attachment from <see cref="HasLiveAttachment"/>.</summary>
        internal void Forget(HudPrefabAttachment attachment) => _attachments.Remove(attachment);

        private void RejectIncomplete(List<string> failures)
        {
            IsComplete = false;
            for (int i = 0; i < failures.Count; i++)
                Debug.LogWarning($"[Y4NGZCore] HUD prefab {Key}: {failures[i]}; keeping vanilla.");
        }
    }

    /// <summary>
    /// One prefab instance's bind-point lookup (#1523): each <see cref="Require{T}"/> resolves a
    /// <see cref="HudPrefabContract"/> path once and records a gap as "<c>path lacks Component</c>";
    /// <see cref="Optional{T}"/> resolves an optional point the same way and records its absence instead.
    /// </summary>
    internal sealed class HudPrefabBinding
    {
        private readonly Transform _root;
        private string _path;
        private Transform _node;

        internal HudPrefabBinding(GameObject instance)
        {
            Instance = instance;
            _root = instance.transform;
        }

        /// <summary>The instance being bound.</summary>
        internal GameObject Instance { get; }

        /// <summary>Every gap found so far; null while the instance is complete.</summary>
        internal List<string> Failures { get; private set; }

        /// <summary>Every optional point found absent so far, as "<c>path Component</c>"; null while none is.</summary>
        internal List<string> Absent { get; private set; }

        /// <summary>The <typeparamref name="T"/> at <paramref name="path"/> ("" is the root), or null after recording the gap.</summary>
        internal T Require<T>(string path) where T : Component
        {
            T component = Find<T>(path);
            if (component != null)
                return component;

            if (Failures == null)
                Failures = new List<string>();
            Failures.Add(HudPrefabContract.DisplayPath(path) + " lacks " + typeof(T).Name);
            return null;
        }

        /// <summary>
        /// The <typeparamref name="T"/> at an optional <paramref name="path"/>, or null after recording its absence.
        /// Never a gap: the instance stays complete, and the <see cref="HudPrefabAttachment"/> setters skip a null target.
        /// </summary>
        internal T Optional<T>(string path) where T : Component
        {
            T component = Find<T>(path);
            if (component != null)
                return component;

            if (Absent == null)
                Absent = new List<string>();
            Absent.Add(HudPrefabContract.DisplayPath(path) + " " + typeof(T).Name);
            return null;
        }

        /// <summary>
        /// A required renderer-written label, with rich text enabled once at bind regardless of the bundle's
        /// authored setting, so vanilla and mod tags render rather than print literally (#1523).
        /// </summary>
        internal TextMeshProUGUI RequireText(string path)
        {
            TextMeshProUGUI text = Require<TextMeshProUGUI>(path);
            if (text != null)
                text.richText = true;
            return text;
        }

        /// <summary>An optional renderer-written label with the same bind-time rich text policy as <see cref="RequireText"/>.</summary>
        internal TextMeshProUGUI OptionalText(string path)
        {
            TextMeshProUGUI text = Optional<TextMeshProUGUI>(path);
            if (text != null)
                text.richText = true;
            return text;
        }

        private T Find<T>(string path) where T : Component
        {
            // Bind points with two components ask for the same path twice in a row.
            if (!string.Equals(path, _path, StringComparison.Ordinal))
            {
                _path = path;
                _node = path.Length == 0 ? _root : _root.Find(path);
            }

            return _node != null ? _node.GetComponent<T>() : null;
        }
    }

    /// <summary>
    /// A bound prefab instance and its hold on the stock view (#1523).
    ///
    /// <para><b>Stock claim.</b> The stock view's root <c>CanvasGroup</c> (one is added only when the root
    /// has none, and removed again on release) is suppressed under
    /// <see cref="HudSuppressionHolders.PrefabTheme"/> together with the vanilla <c>HUDElement</c> that owns
    /// it, so HUDManager's <c>targetAlpha</c> lerp cannot show it again. Release hands the first
    /// observer's snapshot back in the same call. A vanilla object is deactivated only through the refcounted
    /// <see cref="HudSuppressionRegistry.SuppressObject"/> (#1523 wave 1: the Vitals Mic hides vanilla's
    /// push-to-talk icon so), which restores its activity on release; never by a direct <c>SetActive(false)</c>.
    /// #1523 (S8): an attachment built with stock paths claims the <c>CanvasGroup</c> of each named child
    /// of the view root the same way instead, never the root's own; a child the consumer builds later is
    /// claimed by the next <see cref="Refresh"/>, and one <see cref="ClaimsStockNode"/> refuses never is.
    /// #1789: one built with child-group parents also claims every direct child of each, each child node itself
    /// (same-named siblings too), at adopt and again on every <see cref="Refresh"/>; <see cref="HoldStock"/> is the
    /// per-frame re-assert of what is already claimed.</para>
    ///
    /// <para><b>Setters.</b> Each caches its last value and writes only on a change, and is a no-op once the
    /// instance is destroyed or when its target is null (an optional point the prefab left out, see
    /// <see cref="HudPrefabBinding.Optional{T}"/>). CanvasGroup alpha is the exception: it compares the live
    /// alpha, and skips the write while another holder (a monitor takeover) suppresses the group, so a holder
    /// that hands back a stale snapshot is corrected by the consumer's next replay and nothing fights a live
    /// hold. <see cref="Play"/> drives the prefab Animator and returns 0, so the consumer's timing never waits
    /// on a theme clip.</para>
    ///
    /// <para><b>Hide only.</b> An attachment built without an instance (<see cref="HudHideOnlyRenderer"/>)
    /// holds the same stock claim, shares the claim bookkeeping below and draws nothing. It follows a
    /// carrier (the prefab that draws its surface): claimed while the carrier draws, handed back while it
    /// does not. Every <see cref="Refresh"/> re-checks the carrier, and a carrier prefab's attach or dispose
    /// moves every such claim in that same call (<see cref="FollowCarriers"/>).</para>
    /// </summary>
    internal abstract class HudPrefabAttachment : HudSurfaceAttachment
    {
        // #1789: Core's rule: an object whose name starts with this is Y4NGZ's own and never stock.
        private const string OwnPrefix = "Y4NGZ_";

        // Live stock claims across every prefab attachment: two attachments may hide one group, and
        // a claim on a group destroyed with the HUD can only be dropped holder-wide (see PurgeDeadClaims).
        private static readonly List<StockClaim> Claims = new List<StockClaim>();

        // #1523 (S3): every undisposed hide-only attachment, so a carrier's attach or dispose reaches them.
        private static readonly List<HudPrefabAttachment> Followers = new List<HudPrefabAttachment>();

        private readonly Animator _animator;
        private readonly Func<bool> _carrier;
        // One entry per stock CanvasGroup this attachment hides (#1523 S8): the root's own, or named children.
        private readonly StockClaim[] _stock;
        // #1789: the parents whose every direct child is claimed, and one claim per child node; the list grows only at
        // adopt and on Refresh.
        private readonly string[] _childParents;
        private readonly List<StockClaim> _childClaims = new List<StockClaim>();
        // #1789: the claim the last HoldStock re-asserted first and the alpha it found there, for the caller's diagnostic.
        private StockClaim _firstHeld;
        private float _firstHeldAlpha;
        private string[] _parameters;
        private GameObject _instance;
        private IHudPrefabLease _lease;
        private HudPrefabRenderer _owner;
        private Transform _root;
        private bool _disposed;

        protected HudPrefabAttachment(HudPrefabBinding binding)
            : this(binding, null)
        {
        }

        /// <summary>
        /// #1523 (S8): hides the <c>CanvasGroup</c> of each stock child at <paramref name="stockPaths"/>
        /// (relative to the view root; null or empty entries are ignored) instead of the root's own. Null
        /// claims the root's own, as every group 1 prefab does.
        /// </summary>
        protected HudPrefabAttachment(HudPrefabBinding binding, IReadOnlyList<string> stockPaths)
            : this(binding, stockPaths, null)
        {
        }

        /// <summary>
        /// #1789: also claims the <c>CanvasGroup</c> of every direct child of each node at
        /// <paramref name="childGroupParents"/> (relative to the view root; null or empty entries are ignored), each
        /// child node itself, so same-named siblings are each claimed. Null claims no children.
        /// </summary>
        protected HudPrefabAttachment(HudPrefabBinding binding, IReadOnlyList<string> stockPaths,
            IReadOnlyList<string> childGroupParents)
        {
            _instance = binding.Instance;
            _stock = StockClaims(stockPaths);
            _childParents = ChildParents(childGroupParents);
            binding.Require<RectTransform>(string.Empty);
            _animator = binding.Require<Animator>(string.Empty);
        }

        /// <summary>
        /// No instance and no Animator: <see cref="Alive"/> stays false, so only the stock claim acts, and only
        /// while <paramref name="carrier"/> reads true.
        /// </summary>
        protected HudPrefabAttachment(Func<bool> carrier)
        {
            _carrier = carrier;
            _stock = StockClaims(null);
            _childParents = Array.Empty<string>();
        }

        /// <summary>True while the instance exists and has not been released.</summary>
        internal bool Alive => _instance != null;

        /// <summary>
        /// False for a hide-only attachment whose carrier is not drawing: the consumer's view is stock until
        /// the carrier draws again. Always true for an attachment with an instance.
        /// </summary>
        internal bool Carried => _carrier == null || _carrier();

        /// <summary>The bound instance's root; null once released.</summary>
        protected GameObject Instance => _instance;

        public sealed override float Play(HudMotionCue cue)
        {
            if (Alive)
                Drive(cue);
            return 0f;
        }

        /// <summary>
        /// Re-asserts the stock claim when vanilla raised the stock view again; idempotent. A hide-only
        /// attachment first follows its carrier: it claims the stock view while the carrier draws and hands
        /// it back, in this call, while it does not. #1789: a claim whose group was destroyed since is claimed
        /// again, and every child-group parent's children are enumerated again, so a child built since is claimed.
        /// <see cref="ClaimOtherStock"/> re-asserts after the groups.
        /// </summary>
        public sealed override void Refresh()
        {
            if (_disposed)
                return;
            if (!Carried)
            {
                ReleaseStock();
                return;
            }

            // #1789: a destroyed group's claim is dropped and claimed again below, never skipped for the attachment's life.
            if (DropDeadClaims())
                PurgeDeadClaims();

            for (int i = 0; i < _stock.Length; i++)
            {
                StockClaim claim = _stock[i];
                if ((object)claim.Group == null)
                    Claim(claim);
                else
                    Reassert(claim, out _);
            }

            for (int i = 0; i < _childClaims.Count; i++)
            {
                StockClaim claim = _childClaims[i];
                if ((object)claim.Group != null)
                    Reassert(claim, out _);
                else if (claim.Child != null)
                    ClaimNode(claim, claim.Child);
            }
            ClaimChildren();

            ClaimOtherStock(_root);
        }

        /// <summary>
        /// #1789: the per-frame half of <see cref="Refresh"/>: suppresses again each claimed group something raised
        /// since (its alpha, or vanilla's target, above 0), then the subclass's own holds (<see cref="HoldOtherStock"/>).
        /// Never resolves a path or enumerates children; a group or node destroyed since is skipped until the next
        /// Refresh claims it again. Returns how many claims it re-asserted (<see cref="FirstHeldGroup"/> names the first
        /// group). Allocation-free while nothing was raised.
        /// </summary>
        internal int HoldStock()
        {
            _firstHeld = null;
            if (_disposed || !Carried)
                return 0;

            int held = 0;
            for (int i = 0; i < _stock.Length; i++)
                held += HoldClaim(_stock[i]);
            for (int i = 0; i < _childClaims.Count; i++)
                held += HoldClaim(_childClaims[i]);
            return held + HoldOtherStock();
        }

        /// <summary>
        /// Returns what the consumer lent the instance (<see cref="ReturnBorrowed"/>), hands the stock view
        /// back, then destroys the instance and returns the lease, once.
        /// </summary>
        public sealed override void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            HudPrefabRenderer owner = _owner;
            _owner = null;
            owner?.Forget(this);
            if (_carrier != null)
                Followers.Remove(this);

            try
            {
                try
                {
                    // #1523 (S8): nothing of the consumer's goes down with the instance.
                    if (_instance != null)
                        ReturnBorrowed(_root);
                }
                finally
                {
                    ReleaseStock();
                    _root = null;
                    GameObject instance = _instance;
                    _instance = null;
                    // Immediate, so nothing of the instance outlives the bundle the lease may close. A
                    // canvas that went down with a scene unload already took the instance with it.
                    if (instance != null)
                        UnityEngine.Object.DestroyImmediate(instance);
                }
            }
            finally
            {
                IHudPrefabLease lease = _lease;
                _lease = null;
                lease?.Dispose();
            }

            // #1523 (S3): the surfaces this prefab carried take their stock views back in the same call.
            if (owner != null)
                FollowCarriers();
        }

        /// <summary>
        /// Moves every hide-only claim to match its carrier now: a carrier prefab just attached or was
        /// disposed. Allocation-free; a follower's carrier must not throw.
        /// </summary>
        internal static void FollowCarriers()
        {
            for (int i = 0; i < Followers.Count; i++)
                Followers[i].Refresh();
        }

        /// <summary>Forwards <paramref name="cue"/> to the prefab Animator; the instance is alive.</summary>
        protected abstract void Drive(HudMotionCue cue);

        /// <summary>
        /// #1523 (S8): whether the named stock child <paramref name="node"/> may be hidden. Asked once per
        /// stock path, when the path first resolves; a refusal is final for this attachment.
        /// </summary>
        protected virtual bool ClaimsStockNode(Transform node) => true;

        /// <summary>
        /// #1789: whether <paramref name="child"/>, named <paramref name="name"/>, a direct child of the child-group
        /// parent at <paramref name="parent"/>, may be hidden. Asked at adopt and on each <see cref="Refresh"/> for a
        /// child not yet claimed. Never asked for a child whose name starts with <c>Y4NGZ_</c>: Core's rule is that a
        /// Y4NGZ object is never stock.
        /// </summary>
        protected virtual bool ClaimsStockChild(Transform child, string parent, string name) => ClaimsStockNode(child);

        /// <summary>
        /// #1523 wave 1: claims stock the CanvasGroup claim cannot express (a vanilla icon, an input field's
        /// visuals). Called after the CanvasGroup claims when the attachment is adopted and on every
        /// <see cref="Refresh"/> while carried, so it must be idempotent, allocation-free once held, and must not
        /// throw. <paramref name="root"/> is the view root.
        /// </summary>
        protected virtual void ClaimOtherStock(Transform root)
        {
        }

        /// <summary>
        /// #1789: the per-frame half of <see cref="ClaimOtherStock"/>, run by <see cref="HoldStock"/>: re-asserts only
        /// what it already holds, never resolving a path, and skips anything destroyed since. Returns how many holds it
        /// re-asserted. Must be allocation-free while nothing was raised, and must not throw.
        /// </summary>
        protected virtual int HoldOtherStock() => 0;

        /// <summary>
        /// #1789: the group the last <see cref="HoldStock"/> re-asserted first, as its path under the view root
        /// (<c>Text/PlayerSlot1(Clone)</c>; a root claim, the group's own name), with the alpha it found there; null when
        /// it re-asserted none. Builds the path: call it only on a frame that logs.
        /// </summary>
        protected string FirstHeldGroup(out float alpha)
        {
            StockClaim claim = _firstHeld;
            alpha = _firstHeldAlpha;
            if (claim == null)
                return null;
            if ((object)claim.Child != null)
                return claim.Child != null ? claim.Parent + "/" + claim.Child.name : claim.Parent;
            if (claim.Path != null)
                return claim.Path;
            CanvasGroup group = claim.Group;
            return group != null ? group.name : string.Empty;
        }

        /// <summary>
        /// True while this attachment holds its own claim on the stock child at <paramref name="path"/> (one of its stock
        /// paths): claimed, not refused, the group alive, and the attachment not disposed. Another holder's suppression of
        /// the same group does not count.
        /// </summary>
        protected bool HoldsStock(string path)
        {
            if (_disposed)
                return false;
            for (int i = 0; i < _stock.Length; i++)
            {
                StockClaim claim = _stock[i];
                if (string.Equals(claim.Path, path, StringComparison.Ordinal))
                    return !claim.Refused && claim.Group != null;
            }
            return false;
        }

        /// <summary>
        /// #1523 wave 1: hands back everything <see cref="ClaimOtherStock"/> holds, exactly as it found it. Called
        /// with the CanvasGroup release on <see cref="Dispose"/> (also when the instance already went down with its
        /// canvas) and whenever a hide-only attachment loses its carrier; must not throw.
        /// </summary>
        protected virtual void ReleaseOtherStock()
        {
        }

        /// <summary>
        /// #1523 (S8): called once from <see cref="Dispose"/> while the instance still exists, before the stock
        /// view is handed back. Moves anything of the consumer's that sits inside the instance back under
        /// <paramref name="root"/> (the view root), so destroying the instance cannot take it along.
        /// </summary>
        protected virtual void ReturnBorrowed(Transform root)
        {
        }

        /// <summary>
        /// Takes the lease and hides the stock view rooted at <paramref name="root"/>; a hide-only attachment
        /// (no <paramref name="owner"/>) hides it only while its carrier draws.
        /// </summary>
        internal void Adopt(Transform root, IHudPrefabLease lease, HudPrefabRenderer owner)
        {
            _lease = lease;
            _owner = owner;
            _root = root;
            if (_carrier != null)
                Followers.Add(this);
            if (Carried)
                ClaimStock();
        }

        private void ClaimStock()
        {
            for (int i = 0; i < _stock.Length; i++)
                Claim(_stock[i]);
            ClaimChildren();
            ClaimOtherStock(_root);
        }

        // Each claim re-reads its node, so a group this attachment added and handed to another claimer is
        // not destroyed by this one later.
        private void Claim(StockClaim claim)
        {
            Transform root = _root;
            if (root == null || claim.Refused)
                return;

            Transform node = root;
            if (claim.Path != null)
            {
                // #1523 (S8): a child the consumer has not built yet is claimed by a later Refresh.
                node = root.Find(claim.Path);
                if (node == null)
                    return;
                if (node == root || !ClaimsStockNode(node))
                {
                    claim.Refused = true;
                    return;
                }
            }

            ClaimNode(claim, node);
        }

        // Hides node's CanvasGroup under claim, adding one where there is none.
        private static void ClaimNode(StockClaim claim, Transform node)
        {
            CanvasGroup stock = node.GetComponent<CanvasGroup>();
            claim.Added = stock == null;
            if (claim.Added)
                stock = node.gameObject.AddComponent<CanvasGroup>();

            claim.Group = stock;
            claim.Element = claim.Added ? null : ElementFor(stock);
            Claims.Add(claim);
            HudSuppressionRegistry.Suppress(stock, HudSuppressionHolders.PrefabTheme, claim.Element);
        }

        // #1789: claims each direct child of every child-group parent that no claim of this attachment holds yet, the
        // child node itself, so same-named siblings (a player-count mod's cloned slots) are each claimed. At adopt and
        // on Refresh only: it enumerates and reads names.
        private void ClaimChildren()
        {
            Transform root = _root;
            if (_childParents.Length == 0 || root == null)
                return;

            for (int p = 0; p < _childParents.Length; p++)
            {
                string path = _childParents[p];
                Transform parent = root.Find(path);
                if (parent == null)
                    continue;
                for (int i = 0; i < parent.childCount; i++)
                {
                    Transform child = parent.GetChild(i);
                    if (HoldsNode(child))
                        continue;
                    string name = child.name;
                    if (name.StartsWith(OwnPrefix, StringComparison.Ordinal) || !ClaimsStockChild(child, path, name))
                        continue;
                    var claim = new StockClaim(path, child);
                    _childClaims.Add(claim);
                    ClaimNode(claim, child);
                }
            }
        }

        // #1789: whether a claim of this attachment already hides node's group.
        private bool HoldsNode(Transform node)
        {
            for (int i = 0; i < _childClaims.Count; i++)
            {
                if (_childClaims[i].Child == node)
                    return true;
            }
            for (int i = 0; i < _stock.Length; i++)
            {
                CanvasGroup group = _stock[i].Group;
                if (group != null && group.transform == node)
                    return true;
            }
            return false;
        }

        // #1789: releases every claim whose group was destroyed (its node went down, or the component alone); a child
        // claim whose node went down leaves the list. True when a registry entry was left for PurgeDeadClaims.
        private bool DropDeadClaims()
        {
            bool dead = false;
            for (int i = 0; i < _stock.Length; i++)
            {
                CanvasGroup stock = _stock[i].Group;
                if ((object)stock != null && stock == null)
                    dead |= Release(_stock[i]);
            }
            for (int i = _childClaims.Count - 1; i >= 0; i--)
            {
                StockClaim claim = _childClaims[i];
                CanvasGroup stock = claim.Group;
                if ((object)stock != null && stock == null)
                    dead |= Release(claim);
                if (claim.Child == null)
                    _childClaims.RemoveAt(i);
            }
            return dead;
        }

        // #1789: one claim's per-frame re-assert, remembering the first one this HoldStock raised.
        private int HoldClaim(StockClaim claim)
        {
            if (!Reassert(claim, out float alpha))
                return 0;
            if (_firstHeld == null)
            {
                _firstHeld = claim;
                _firstHeldAlpha = alpha;
            }
            return 1;
        }

        // Suppresses a live claimed group again when something raised it (its alpha, or vanilla's target, above 0); true
        // when it did, with the alpha it found. A group not claimed or destroyed since is left to Refresh. Allocation-free
        // while nothing was raised.
        private static bool Reassert(StockClaim claim, out float alpha)
        {
            alpha = 0f;
            CanvasGroup stock = claim.Group;
            if (stock == null)
                return false;
            alpha = stock.alpha;
            HUDElement element = claim.Element;
            if (alpha == 0f && (element == null || element.targetAlpha == 0f))
                return false;
            HudSuppressionRegistry.Suppress(stock, HudSuppressionHolders.PrefabTheme, element);
            return true;
        }

        /// <summary>
        /// Sets an Animator trigger the controller declares; absent ones are skipped. #1523 G3l: true when the trigger
        /// was set, false while the Animator cannot run or its controller lacks <paramref name="name"/>.
        /// </summary>
        protected bool Trigger(string name)
        {
            if (!CanDrive(_animator, ref _parameters, name))
                return false;
            _animator.SetTrigger(name);
            return true;
        }

        /// <summary>#1523 G3h: clears a set trigger the controller declares before a transition takes it; absent ones are skipped.</summary>
        protected void ResetTrigger(string name)
        {
            if (CanDrive(_animator, ref _parameters, name))
                _animator.ResetTrigger(name);
        }

        /// <summary>#1523 G3h: whether the live Animator's controller declares <paramref name="name"/>.</summary>
        protected bool Declares(string name) => CanDrive(_animator, ref _parameters, name);

        /// <summary>
        /// #1523 (S8): sets a trigger on a pooled child <paramref name="animator"/> under the guard
        /// <see cref="Trigger"/> uses: skipped once the instance is gone, while that Animator is inactive, or
        /// when its controller lacks <paramref name="name"/>. <paramref name="parameters"/> is that Animator's
        /// own name cache, null until it is first live.
        /// </summary>
        protected void TriggerPooled(Animator animator, ref string[] parameters, string name)
        {
            if ((object)animator != null && Alive && CanDrive(animator, ref parameters, name))
                animator.SetTrigger(name);
        }

        /// <summary>Sets an Animator bool the controller declares; false when it was not applied.</summary>
        protected bool SetBool(string name, bool value)
        {
            if (!CanDrive(_animator, ref _parameters, name))
                return false;
            _animator.SetBool(name, value);
            return true;
        }

        // Live, not cached: a suppression holder writes this alpha behind the attachment's back.
        protected void WriteAlpha(CanvasGroup group, float alpha)
        {
            alpha = Unit(alpha);
            if ((object)group == null || !Alive || group.alpha == alpha || HudSuppressionRegistry.IsSuppressed(group))
                return;
            group.alpha = alpha;
        }

        protected void WriteFill(Image image, ref float cache, float fill)
        {
            fill = Unit(fill);
            if ((object)image == null || fill == cache || !Alive)
                return;
            cache = fill;
            image.fillAmount = fill;
        }

        /// <summary>Writes a changed text; true when it wrote.</summary>
        protected bool WriteText(TMP_Text text, ref string cache, string value)
        {
            // Null reads as empty, so a first null still clears the authored placeholder.
            value = value ?? string.Empty;
            if ((object)text == null || string.Equals(value, cache, StringComparison.Ordinal) || !Alive)
                return false;
            cache = value;
            text.text = value;
            return true;
        }

        /// <summary>Writes a changed sprite, enabling the Image only while it has one; true when it wrote.</summary>
        protected bool WriteSprite(Image image, ref Sprite cache, ref bool known, Sprite sprite)
        {
            if ((object)image == null || (known && ReferenceEquals(sprite, cache)) || !Alive)
                return false;
            known = true;
            cache = sprite;
            image.sprite = sprite;
            image.enabled = sprite != null;
            return true;
        }

        /// <summary>
        /// #1523 (S8): activates one of the instance's own nodes (a pooled row or card; never a vanilla
        /// object). <paramref name="cache"/> holds 1 or 0 once written; start it unset (<see cref="UnsetStates"/>).
        /// True when it wrote.
        /// </summary>
        protected bool WriteActive(GameObject node, ref int cache, bool active)
        {
            int state = active ? 1 : 0;
            if ((object)node == null || state == cache || !Alive)
                return false;
            cache = state;
            node.SetActive(active);
            return true;
        }

        /// <summary>#1523 (S8): enables one of the instance's own components; <paramref name="cache"/> as <see cref="WriteActive"/>.</summary>
        protected void WriteEnabled(Behaviour behaviour, ref int cache, bool enabled)
        {
            int state = enabled ? 1 : 0;
            if ((object)behaviour == null || state == cache || !Alive)
                return;
            cache = state;
            behaviour.enabled = enabled;
        }

        /// <summary>
        /// #1523 wave 1: tints one of the instance's own graphics, compared exactly per channel; start
        /// <paramref name="cache"/> at <see cref="UnsetColor"/> so the first write lands.
        /// </summary>
        protected void WriteColor(Graphic graphic, ref Color cache, Color color)
        {
            if ((object)graphic == null || !Alive
                || (color.r == cache.r && color.g == cache.g && color.b == cache.b && color.a == cache.a))
                return;
            cache = color;
            graphic.color = color;
        }

        /// <summary>A colour cache value no colour equals (every channel NaN), so the first <see cref="WriteColor"/> lands.</summary>
        protected static Color UnsetColor => new Color(float.NaN, float.NaN, float.NaN, float.NaN);

        /// <summary>Clamps to 0..1, reading NaN as 0 so a bad reader value never reaches a Graphic.</summary>
        protected static float Unit(float value) => value > 0f ? (value < 1f ? value : 1f) : 0f;

        /// <summary>Fills a cache array with NaN so the first write always lands.</summary>
        protected static float[] UnsetCaches(int length)
        {
            var caches = new float[length];
            for (int i = 0; i < length; i++)
                caches[i] = float.NaN;
            return caches;
        }

        /// <summary>#1523 (S8): fills a state cache array with -1 (unset) so the first write always lands.</summary>
        protected static int[] UnsetStates(int length)
        {
            var states = new int[length];
            for (int i = 0; i < length; i++)
                states[i] = -1;
            return states;
        }

        // An inactive Animator warns on every write and reports no parameters, so the names are
        // read once, the first time it is live.
        private static bool CanDrive(Animator animator, ref string[] parameters, string name)
        {
            if (!animator.isActiveAndEnabled)
                return false;
            if (parameters == null)
                parameters = ParameterNames(animator);

            for (int i = 0; i < parameters.Length; i++)
            {
                if (string.Equals(parameters[i], name, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private void ReleaseStock()
        {
            bool dead = false;
            for (int i = 0; i < _stock.Length; i++)
                dead |= Release(_stock[i]);
            // #1789: the child claims go with the rest; a later claim enumerates the children again.
            for (int i = 0; i < _childClaims.Count; i++)
                dead |= Release(_childClaims[i]);
            _childClaims.Clear();
            if (dead)
                PurgeDeadClaims();
            ReleaseOtherStock();
        }

        // True when the group was destroyed: only a holder-wide purge can drop its registry entry.
        private static bool Release(StockClaim claim)
        {
            CanvasGroup stock = claim.Group;
            if ((object)stock == null)
                return false;
            claim.Group = null;
            Claims.Remove(claim);

            if (stock == null)
                return true;

            // Another prefab attachment still hides this group: it keeps the claim, and the group
            // if this one added it.
            for (int i = 0; i < Claims.Count; i++)
            {
                if (ReferenceEquals(Claims[i].Group, stock))
                {
                    Claims[i].Added |= claim.Added;
                    return false;
                }
            }

            HudSuppressionRegistry.Release(stock, HudSuppressionHolders.PrefabTheme);
            // Immediate, not deferred: a slot re-attaches in the same call, and a doomed group still
            // found by GetComponent would be adopted and then vanish at the end of the frame.
            if (claim.Added && !HudSuppressionRegistry.IsSuppressed(stock))
                UnityEngine.Object.DestroyImmediate(stock);
            return false;
        }

        // The registry's Release refuses a destroyed group, so its entry is dropped holder-wide and
        // every live claim is suppressed again in the same call, before anything renders. Another
        // holder's claim on a shared group is untouched throughout.
        private static void PurgeDeadClaims()
        {
            HudSuppressionRegistry.ReleaseAll(HudSuppressionHolders.PrefabTheme);
            for (int i = 0; i < Claims.Count; i++)
            {
                StockClaim claim = Claims[i];
                if (claim.Group != null)
                    HudSuppressionRegistry.Suppress(claim.Group, HudSuppressionHolders.PrefabTheme, claim.Element);
            }
        }

        // Null paths: the root's own group alone.
        private static StockClaim[] StockClaims(IReadOnlyList<string> paths)
        {
            if (paths == null)
                return new[] { new StockClaim(null) };

            int count = 0;
            for (int i = 0; i < paths.Count; i++)
            {
                if (!string.IsNullOrEmpty(paths[i]))
                    count++;
            }

            var claims = new StockClaim[count];
            count = 0;
            for (int i = 0; i < paths.Count; i++)
            {
                if (!string.IsNullOrEmpty(paths[i]))
                    claims[count++] = new StockClaim(paths[i]);
            }
            return claims;
        }

        // #1789: the non-empty child-group parents; none for null.
        private static string[] ChildParents(IReadOnlyList<string> paths)
        {
            if (paths == null)
                return Array.Empty<string>();

            var parents = new List<string>(paths.Count);
            for (int i = 0; i < paths.Count; i++)
            {
                if (!string.IsNullOrEmpty(paths[i]))
                    parents.Add(paths[i]);
            }
            return parents.ToArray();
        }

        // HUDElements is private, so the public element fields are matched by their group.
        private static HUDElement ElementFor(CanvasGroup group)
        {
            HUDManager hud = HUDManager.Instance;
            if (hud == null)
                return null;

            return Owns(hud.Inventory, group) ?? Owns(hud.Chat, group) ?? Owns(hud.PlayerInfo, group)
                ?? Owns(hud.Tooltips, group) ?? Owns(hud.InstabilityCounter, group) ?? Owns(hud.Clock, group)
                ?? Owns(hud.Compass, group);
        }

        private static HUDElement Owns(HUDElement element, CanvasGroup group) =>
            element != null && ReferenceEquals(element.canvasGroup, group) ? element : null;

        private static string[] ParameterNames(Animator animator)
        {
            if (animator == null)
                return Array.Empty<string>();

            AnimatorControllerParameter[] parameters = animator.parameters;
            if (parameters == null || parameters.Length == 0)
                return Array.Empty<string>();

            var names = new string[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
                names[i] = parameters[i].name;
            return names;
        }

        // One stock CanvasGroup an attachment hides: the view root's own, (#1523 S8) a named child's, or (#1789) one
        // child node of a child-group parent.
        private sealed class StockClaim
        {
            // Null: the view root itself, or a child claim.
            internal readonly string Path;
            // #1789: a child claim's parent path and its own node; null otherwise.
            internal readonly string Parent;
            internal readonly Transform Child;
            internal CanvasGroup Group;
            internal HUDElement Element;
            internal bool Added;
            // A named child ClaimsStockNode turned down: never claimed by this attachment.
            internal bool Refused;

            internal StockClaim(string path)
            {
                Path = path;
            }

            internal StockClaim(string parent, Transform child)
            {
                Parent = parent;
                Child = child;
            }
        }
    }
}
