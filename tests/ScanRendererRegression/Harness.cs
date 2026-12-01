using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Y4NGZCompany.Experience.UITheme;
using Y4NGZUI;

namespace ScanRendererRegression
{
    /// <summary>
    /// A vanilla v81 scan hierarchy in stubs: <c>ObjectScanner</c> holding N pooled ScanObjects
    /// with authored root, Circle and Text CanvasGroups, rings, boxes and TMP labels, plus
    /// <c>GlobalScanInfo/AnimContainer/Image/TotalNum</c> with the Animator on <c>AnimContainer</c>.
    /// Vanilla's writes run here; the production controller and view model run unchanged.
    /// </summary>
    internal sealed class HudFixture
    {
        internal readonly HUDManager Hud;
        internal readonly Transform Scanner;
        internal readonly RectTransform[] Elements;
        internal readonly Transform[] Roots;
        internal readonly CanvasGroup[] ElementGroups;
        internal readonly CanvasGroup[] CircleGroups;
        internal readonly Transform[][] Rings;
        internal readonly Transform[] HeaderBoxes;
        internal readonly Transform[] SubBoxes;
        internal readonly TextMeshProUGUI[] Headers;
        internal readonly TextMeshProUGUI[] Subtexts;
        internal readonly Transform TotalBranch;
        internal readonly TextMeshProUGUI Total;
        internal readonly Animator Info;

        internal HudFixture(int elementCount)
        {
            var canvas = new RectTransform();
            Hud = canvas.gameObject.AddComponent<HUDManager>();
            Scanner = Make<Transform>(canvas);

            Elements = new RectTransform[elementCount];
            Roots = new Transform[elementCount + 1];
            ElementGroups = new CanvasGroup[elementCount];
            CircleGroups = new CanvasGroup[elementCount];
            Rings = new Transform[elementCount][];
            HeaderBoxes = new Transform[elementCount];
            SubBoxes = new Transform[elementCount];
            Headers = new TextMeshProUGUI[elementCount];
            Subtexts = new TextMeshProUGUI[elementCount];
            for (int i = 0; i < elementCount; i++)
            {
                RectTransform element = Elements[i] = Make<RectTransform>(Scanner);
                Roots[i] = element;
                element.gameObject.SetActive(false);
                element.position = new Vector3(100f + i, 50f, 0f);
                ElementGroups[i] = AddGroup(element, 0.68f);
                element.gameObject.AddComponent<Animator>();
                Transform circle = Make<Transform>(element);
                CircleGroups[i] = AddGroup(circle, 1f);
                Rings[i] = new[] { Make<Transform>(circle), Make<Transform>(circle) };
                Transform textRoot = Make<Transform>(element);
                AddGroup(textRoot, 1f);
                HeaderBoxes[i] = Make<Transform>(textRoot);
                Headers[i] = Make<Transform>(textRoot).gameObject.AddComponent<TextMeshProUGUI>();
                SubBoxes[i] = Make<Transform>(textRoot);
                Subtexts[i] = Make<Transform>(textRoot).gameObject.AddComponent<TextMeshProUGUI>();
            }

            TotalBranch = Make<Transform>(Scanner);
            Roots[elementCount] = TotalBranch;
            Transform container = Make<Transform>(TotalBranch);
            Info = container.gameObject.AddComponent<Animator>();
            Total = Make<Transform>(Make<Transform>(container)).gameObject.AddComponent<TextMeshProUGUI>();
            Total.text = "$0";

            Hud.scanElements = Elements;
            Hud.totalValueText = Total;
            Hud.scanInfoAnimator = Info;
        }

        private static T Make<T>(Transform parent) where T : Transform, new()
        {
            var transform = new T();
            transform.parent = parent;
            return transform;
        }

        /// <summary>An authored CanvasGroup, or one supplied by another mod.</summary>
        internal static CanvasGroup AddGroup(Transform target, float alpha)
        {
            CanvasGroup group = target.gameObject.AddComponent<CanvasGroup>();
            group.alpha = alpha;
            return group;
        }

        /// <summary>
        /// The stub model of Unity UI visibility: active ancestors, no enabled zero-alpha
        /// CanvasGroup, and no disabled Canvas anywhere between the node and the hierarchy root.
        /// </summary>
        internal static bool Rendered(Transform node)
        {
            if (node == null)
                return false;

            for (Transform current = node; current != null; current = current.parent)
            {
                if (!current.gameObject.activeSelf)
                    return false;

                foreach (Component component in current.gameObject.Components)
                {
                    if (component is CanvasGroup group && group.enabled && group.alpha <= 0f)
                        return false;
                    if (component is Canvas canvas && !canvas.enabled)
                        return false;
                }
            }

            return true;
        }

        internal Component[][] CaptureRootComponents()
        {
            var snapshot = new Component[Roots.Length][];
            for (int i = 0; i < Roots.Length; i++)
                snapshot[i] = Roots[i].gameObject.Components.ToArray();
            return snapshot;
        }

        internal bool HasRootComponents(Component[][] snapshot)
        {
            if (snapshot.Length != Roots.Length)
                return false;

            for (int i = 0; i < Roots.Length; i++)
            {
                List<Component> components = Roots[i].gameObject.Components;
                if (components.Count != snapshot[i].Length)
                    return false;
                for (int j = 0; j < components.Count; j++)
                {
                    if (!ReferenceEquals(components[j], snapshot[i][j]))
                        return false;
                }
            }

            return true;
        }

        internal static int ComponentCount<T>(Transform node) where T : Component
        {
            int count = 0;
            foreach (Component component in node.gameObject.Components)
            {
                if (component is T)
                    count++;
            }

            return count;
        }
    }

    /// <summary>The IScanOverlay contract: records calls and consumes changes exactly like the real overlay.</summary>
    internal sealed class FakeOverlay : IScanOverlay
    {
        internal int ShowCalls;
        internal int HideCalls;
        internal int DestroyCalls;
        internal int PresentCalls;
        internal int WaveCalls;
        internal bool ShowResult = true;

        /// <summary>#1523 (S10): what <see cref="DrawnSlotCount"/> reports; 16 plays a bound Scan prefab view.</summary>
        internal int DrawnSlots = int.MaxValue;
        internal readonly List<string> Log = new List<string>();

        /// <summary>The model of the last presentation; its change flags are already consumed.</summary>
        internal ScanViewModel Model;

        /// <summary>An attachment drawing from the model itself: presented the model, its change flags left, as ScanOverlay does.</summary>
        internal IScanModelView ModelView;

        /// <summary>The change flags each slot carried when it was last presented.</summary>
        internal ScanChanges[] SlotChanges = new ScanChanges[0];

        /// <summary>The change flags the total carried when it was last presented.</summary>
        internal ScanChanges TotalChanges;

        /// <summary>#1523 (H2): the NodeAppear edges each slot raised, taken as the real overlay takes them.</summary>
        internal int[] AppearEdges = new int[0];

        /// <summary>#1523 (H2): the Show edges the total raised, taken as the real overlay takes them.</summary>
        internal int TotalShowEdges;

        /// <summary>Every call the controller made, of any kind.</summary>
        internal int AllCalls => ShowCalls + HideCalls + DestroyCalls + PresentCalls + WaveCalls;

        public int DrawnSlotCount => DrawnSlots;

        public bool Show(HUDManager hud)
        {
            ShowCalls++;
            Log.Add("show");
            return ShowResult;
        }

        public void Present(ScanViewModel model)
        {
            PresentCalls++;
            Model = model;
            if (ModelView != null)
            {
                ModelView.Present(model);
                return;
            }

            if (SlotChanges.Length != model.SlotCount)
            {
                SlotChanges = new ScanChanges[model.SlotCount];
                Array.Resize(ref AppearEdges, model.SlotCount);
            }

            for (int i = 0; i < model.SlotCount; i++)
            {
                ScanSlot slot = model.Slot(i);
                SlotChanges[i] = slot.Changes;
                if (slot.Visible && slot.TakeAppeared())
                    AppearEdges[i]++;
                slot.Consume(slot.Visible ? ScanChanges.All : ScanChanges.Visibility);
            }

            ScanTotal total = model.Total;
            TotalChanges = total.Changes;
            if (total.Visible && total.TakeAppeared())
                TotalShowEdges++;
            total.Consume(total.Visible ? ScanChanges.All : ScanChanges.Visibility);
        }

        public void Hide()
        {
            HideCalls++;
            Log.Add("hide");
        }

        public void PlayWave()
        {
            WaveCalls++;
            Log.Add("wave");
        }

        public void Destroy()
        {
            DestroyCalls++;
        }
    }

    /// <summary>One controller on a fresh Core state, a fake overlay and a vanilla fixture.</summary>
    internal sealed class Scenario
    {

        internal HudFixture Fixture;
        internal readonly FakeOverlay Overlay = new FakeOverlay();
        internal readonly ScanSurfaceController Controller;
        internal readonly List<object[]> PresetTints = new List<object[]>();
        internal int TintRequests;

        /// <summary>Runs inside the requestStockTint delegate, to observe what has happened by then.</summary>
        internal Action OnTintRequested;

        /// <summary>The plugin ids the PluginLoadedProbe reports as loaded; add one, then Resolve, to flip an owner.</summary>
        internal readonly HashSet<string> Loaded;

        private Scenario(HudTheme theme, int elementCount, string[] loadedOwners)
        {
            ResetCoreState();
            Loaded = new HashSet<string>(loadedOwners, StringComparer.Ordinal);
            HudSurfaceOwnership.PluginLoadedProbe = id => Loaded.Contains(id);
            ScanKnownOwnerRegistration.RegisterKnownOwners();
            UiThemeState.PublishHudTheme(theme);

            Fixture = new HudFixture(elementCount);
            Controller = new ScanSurfaceController(Overlay, () =>
            {
                TintRequests++;
                Overlay.Log.Add("request");
                OnTintRequested?.Invoke();
            });
            Controller.Subscribe();
        }

        internal static Scenario Start(HudTheme theme, int elementCount = 13, params string[] loadedOwners)
        {
            return new Scenario(theme, elementCount, loadedOwners);
        }

        /// <summary>Forgets every piece of Core state a scenario touches, including suppressed groups.</summary>
        internal static void ResetCoreState()
        {
            HudSuppressionRegistry.ForceRestoreAll("ScanRendererRegression reset");
            ScanNodeLabelOverrides.ResetForTests();
            HudSurfaceOwnership.ResetForTests();
            UiThemeState.ResetForTests();
            StockHudHandback.PresetTint = null;
            UnityEngine.Object.FlushDestroyed();
        }

        internal static ScanNodeProperties NewNode(int nodeType)
        {
            return new ScanNodeProperties { nodeType = nodeType };
        }

        /// <summary>Vanilla's AssignNodeToUIElement for slot <paramref name="index"/>, then the text it writes next.</summary>
        internal void Assign(int index, ScanNodeProperties node, string header, string subtext)
        {
            HudFixture f = Fixture;
            f.Hud.scanNodes[f.Elements[index]] = node;
            f.Elements[index].gameObject.SetActive(true);
            f.Headers[index].text = header;
            f.Subtexts[index].text = subtext;
            Controller.OnNodeAssigned(f.Hud, node);
        }

        /// <summary>Vanilla frees the element: deactivates it and forgets the node.</summary>
        internal void Free(int index)
        {
            Fixture.Hud.scanNodes.Remove(Fixture.Elements[index]);
            Fixture.Elements[index].gameObject.SetActive(false);
        }

        internal void HandBackToVanilla()
        {
            UiThemeState.PublishHudTheme(HudTheme.Vanilla);
        }

        /// <summary>Better Armory's ScanNodeFade writes the authored root group on enable and update.</summary>
        internal void ForeignFade(int index, float alpha)
        {
            Fixture.Elements[index].GetComponent<CanvasGroup>().alpha = alpha;
        }

        /// <summary>The ScanObject clip drives Circle's authored CanvasGroup.</summary>
        internal void AnimatorCircle(int index)
        {
            Fixture.CircleGroups[index].alpha = 1f;
        }

        /// <summary>One frame: UpdateScanNodes postfix, overlay LateUpdate, then Unity's deferred destroys.</summary>
        internal ScanSurfaceRole Frame()
        {
            return Frame(Fixture);
        }

        internal ScanSurfaceRole Frame(HudFixture fixture)
        {
            ScanSurfaceRole role = Controller.OnUpdateScanNodes(fixture.Hud);
            Controller.LateTick();
            UnityEngine.Object.FlushDestroyed();
            return role;
        }

        internal ScanSlot Slot(int index) => Overlay.Model.Slot(index);
    }
}
