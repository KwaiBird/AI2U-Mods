using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AI2U.SharedUi
{
    // Providers embed this source. One native-Canvas child owns the shared physical board.
    internal sealed class PauseClipboardHost : MonoBehaviour, IDisposable
    {
        internal enum Mode { PauseRight, GardenHeader, SelectionSummary }
        internal enum Region { Upper, Lower }
        internal const string Endpoint = "ApplyClipboardRequest";
        private RectTransform controllerRoot, claim, canvasRect, root, hoverOverlay, hoverBounds;
        private CanvasGroup viewGrant;
        private Func<bool> allowed;
        private Action<string> warn;
        private bool initialized, disposed, subscribed, ready;
        private int previousSibling = -1;
        private float requestedContentHeight = -1f;
        private readonly List<PopupMount> popups = new List<PopupMount>();
        private readonly Vector3[] corners = new Vector3[4];

        internal RectTransform Frame { get; private set; }
        internal RectTransform UpperRegion { get; private set; }
        internal RectTransform LowerRegion { get; private set; }
        internal RectTransform ContentRoot => claim;
        internal bool IsVisible { get; private set; }
        internal event Action<bool> VisibilityChanged;

        internal static PauseClipboardHost Mount(Behaviour host, string ownerId, string elementId,
            RectTransform viewRoot, RectTransform nativePage, GameObject visibilityPage,
            Func<bool> isAllowed, Action<string> warn, Mode mode = Mode.PauseRight, Region region = Region.Lower)
        {
            if (!host || !viewRoot || !nativePage || string.IsNullOrWhiteSpace(ownerId) ||
                string.IsNullOrWhiteSpace(elementId))
                throw new ArgumentException("Clipboard requires a host, native page, owner, element and lifecycle root.");
            var canvas = nativePage.GetComponentInParent<Canvas>()?.rootCanvas;
            if (!canvas || canvas.renderMode == RenderMode.WorldSpace || viewRoot.parent != canvas.transform)
                throw new InvalidOperationException("Register the lifecycle root directly under the full screen root Canvas.");
            if (viewRoot.GetComponent<PauseClipboardHost>())
                throw new InvalidOperationException("A lifecycle root can register one clipboard contribution.");

            UiContent.MountRoot(viewRoot, host);
            string containerName = "AI2U.SharedUi.Clipboard.v3." + host.GetInstanceID() + "." +
                nativePage.GetInstanceID() + "." + (int)mode;
            var containerParent = mode == Mode.SelectionSummary ? NativeUiReferences.SelectionPaper(nativePage) :
                mode == Mode.PauseRight ? nativePage.parent as RectTransform : canvas.transform as RectTransform;
            if (!containerParent) throw new InvalidOperationException("Native selection paper is missing; no detached fallback panel is created.");
            var container = containerParent.Find(containerName) as RectTransform;
            if (!container)
            {
                container = NewRect(containerName, containerParent);
                Stretch(container);
                container.gameObject.AddComponent<PauseClipboardController>()
                    .Initialize(host, nativePage, visibilityPage, canvas, mode, warn);
            }
            var lease = viewRoot.gameObject.AddComponent<PauseClipboardHost>();
            lease.root = viewRoot;
            lease.controllerRoot = container;
            lease.canvasRect = (RectTransform)canvas.transform;
            lease.Frame = container.Find(mode == Mode.SelectionSummary ? "Native details and registered progress/Clipboard frame" : "Clipboard frame") as RectTransform;
            lease.UpperRegion = lease.Frame.Find("Ending region") as RectTransform;
            lease.LowerRegion = lease.Frame.Find("Discoveries region") as RectTransform;
            lease.allowed = isAllowed;
            lease.warn = warn;
            Stretch(viewRoot);
            lease.viewGrant = viewRoot.GetComponent<CanvasGroup>() ?? viewRoot.gameObject.AddComponent<CanvasGroup>();
            lease.viewGrant.alpha = 0f;
            lease.viewGrant.interactable = lease.viewGrant.blocksRaycasts = false;
            string identity = Uri.EscapeDataString(ownerId) + "/" + Uri.EscapeDataString(elementId);
            lease.claim = NewRect("Contribution", region == Region.Upper ? lease.UpperRegion : lease.LowerRegion);
            Stretch(lease.claim);
            lease.claim.gameObject.AddComponent<CanvasGroup>();
            UiContent.MountContribution(lease.claim, ownerId + "/" + elementId, host);
            lease.initialized = true;
            lease.Send(0, identity, viewRoot, (int)region, lease.viewGrant);
            lease.SignalReady();
            if (mode == Mode.SelectionSummary)
            {
                lease.hoverBounds = containerParent;
                lease.RegisterNativeHover(NativeUiReferences.SelectionHover(nativePage));
            }
            return lease;
        }

        internal void SetReservedRects(IEnumerable<RectTransform> rects) =>
            Send(2, (object)new List<RectTransform>(rects).ToArray());
        internal void SetPriorityPages(IEnumerable<GameObject> pages) =>
            Send(3, (object)new List<GameObject>(pages).ToArray());
        internal void RefreshLayout() => Send(4);
        // Optional v3 extension: legacy providers retain their 226-unit Upper region.
        internal void SetContentHeight(float height)
        {
            if (float.IsNaN(height) || float.IsInfinity(height) || height < 80f || height > 600f)
                throw new ArgumentOutOfRangeException(nameof(height));
            if (Math.Abs(requestedContentHeight - height) < .05f) return;
            requestedContentHeight = height;
            Send(8, height);
        }
        internal void SetModalOpen(bool value) => Send(6, value);
        internal void SetSkin(NativeImageStyle board, NativeImageStyle paper, NativeImageStyle clip) => Send(7, board?.Pack(), paper?.Pack(), clip?.Pack());

        internal void RegisterNativeHover(IEnumerable<RectTransform> descriptions)
        {
            if (!hoverOverlay)
            {
                hoverOverlay = NewRect("Native hover", root);
                Stretch(hoverOverlay);
                hoverOverlay.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
            }
            foreach (var description in descriptions)
                if (description && !popups.Exists(p => p.Matches(description)))
                    popups.Add(new PopupMount(description));
        }

        private void Send(int command, params object[] arguments)
        {
            if (!controllerRoot || disposed) return;
            var request = new object[arguments.Length + 2];
            request[0] = command;
            request[1] = claim;
            Array.Copy(arguments, 0, request, 2, arguments.Length);
            controllerRoot.gameObject.SendMessage(Endpoint, request, SendMessageOptions.RequireReceiver);
        }

        private void OnEnable()
        {
            _ = CanvasUpdateRegistry.instance;
            Canvas.willRenderCanvases += Render;
            subscribed = true;
            if (initialized) SignalReady();
        }

        private void SignalReady()
        {
            bool value = isActiveAndEnabled && (allowed == null || allowed());
            if (value == ready) return;
            ready = value;
            Send(5, value);
        }

        private void Render()
        {
            if (!initialized || disposed) return;
            if (!controllerRoot || !claim) { Dispose(); Destroy(gameObject); return; }
            try
            {
                SignalReady();
                bool visible = viewGrant && viewGrant.alpha > .01f;
                if (visible != IsVisible)
                {
                    IsVisible = visible;
                    VisibilityChanged?.Invoke(visible);
                }
                bool hovering = false;
                bool hoverAllowed = visible && viewGrant.interactable;
                var area = BoundsOf(hoverBounds ? hoverBounds : Frame);
                foreach (var popup in popups)
                {
                    if (hoverAllowed) popup.Update(this, hoverOverlay, area);
                    else popup.Restore();
                    hovering |= hoverAllowed && popup.Active;
                }
                if (hovering)
                {
                    if (previousSibling < 0) previousSibling = root.GetSiblingIndex();
                    root.SetAsLastSibling();
                }
                if (!hovering && previousSibling >= 0)
                {
                    root.SetSiblingIndex(previousSibling);
                    previousSibling = -1;
                }
            }
            catch (Exception error)
            {
                ready = false;
                Send(5, false);
                warn?.Invoke("Clipboard contribution failed: " + error);
            }
        }

        private void OnDisable()
        {
            ready = false;
            Send(5, false);
            Send(6, false);
            foreach (var popup in popups) popup.Restore();
            if (subscribed) Canvas.willRenderCanvases -= Render;
            subscribed = false;
            if (viewGrant)
            {
                viewGrant.alpha = 0f;
                viewGrant.interactable = viewGrant.blocksRaycasts = false;
            }
            IsVisible = false;
            VisibilityChanged?.Invoke(false);
        }
        private void OnDestroy() => Dispose();

        public void Dispose()
        {
            if (disposed) return;
            foreach (var popup in popups) popup.Restore();
            Send(1);
            disposed = true;
            if (subscribed) Canvas.willRenderCanvases -= Render;
            subscribed = false;
            if (viewGrant)
            {
                viewGrant.alpha = 0f;
                viewGrant.interactable = viewGrant.blocksRaycasts = false;
            }
            IsVisible = false;
            VisibilityChanged?.Invoke(false);
            if (hoverOverlay) Destroy(hoverOverlay.gameObject);
        }

        private PauseClipboardLayout.Bounds BoundsOf(RectTransform rect) =>
            PauseClipboardController.BoundsOf(rect, canvasRect, corners);

        internal static RectTransform NewRect(string name, RectTransform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.gameObject.layer = parent.gameObject.layer;
            rect.SetParent(parent, false);
            return rect;
        }
        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
        }

        private sealed class PopupMount
        {
            private readonly RectTransform view, parent;
            private readonly RectTransform[] boundsRects;
            private readonly Vector2 anchorMin, anchorMax, pivot, size, anchoredPosition;
            private readonly Vector3 localPosition, localScale;
            private readonly Quaternion localRotation;
            private readonly int sibling;

            internal PopupMount(RectTransform view)
            {
                this.view = view;
                parent = (RectTransform)view.parent;
                sibling = view.GetSiblingIndex();
                anchorMin = view.anchorMin; anchorMax = view.anchorMax; pivot = view.pivot;
                size = view.sizeDelta; anchoredPosition = view.anchoredPosition;
                localPosition = view.localPosition; localScale = view.localScale;
                localRotation = view.localRotation;
                boundsRects = view.GetComponentsInChildren<RectTransform>(true);
            }

            internal bool Matches(RectTransform other) => view == other;
            internal bool Active => view && view.gameObject.activeInHierarchy && view.parent != parent;

            internal void Update(PauseClipboardHost owner, RectTransform overlay, PauseClipboardLayout.Bounds area)
            {
                if (!view || !parent || !overlay) return;
                if (!view.gameObject.activeSelf || !parent.gameObject.activeInHierarchy)
                {
                    Restore();
                    return;
                }
                if (view.parent != overlay) view.SetParent(overlay, true);
                view.position = parent.TransformPoint(localPosition);
                view.rotation = parent.rotation * localRotation;
                var nativeScale = Vector3.Scale(parent.lossyScale, localScale);
                var overlayScale = overlay.lossyScale;
                view.localScale = new Vector3(nativeScale.x / overlayScale.x,
                    nativeScale.y / overlayScale.y, nativeScale.z / overlayScale.z);

                // Preserve native bubble/text and hover events, while keeping the transient
                // description over its own board rather than the original menu or HUD.
                var bounds = DescriptionBounds(owner);
                float fit = Mathf.Min(1f, Mathf.Min(area.Width / Mathf.Max(1f, bounds.Width),
                    area.Height / Mathf.Max(1f, bounds.Height)));
                view.localScale *= fit;
                bounds = DescriptionBounds(owner);
                float x = Mathf.Clamp(bounds.Left, area.Left, area.Right - bounds.Width) - bounds.Left;
                float y = Mathf.Clamp(bounds.Bottom, area.Bottom, area.Top - bounds.Height) - bounds.Bottom;
                view.position += owner.canvasRect.TransformVector(new Vector3(x, y, 0f));
            }

            private PauseClipboardLayout.Bounds DescriptionBounds(PauseClipboardHost owner)
            {
                var bounds = owner.BoundsOf(view);
                foreach (var rect in boundsRects)
                {
                    if (!rect || !rect.gameObject.activeInHierarchy) continue;
                    var child = owner.BoundsOf(rect);
                    bounds = new PauseClipboardLayout.Bounds(Mathf.Min(bounds.Left, child.Left),
                        Mathf.Min(bounds.Bottom, child.Bottom), Mathf.Max(bounds.Right, child.Right),
                        Mathf.Max(bounds.Top, child.Top));
                }
                return bounds;
            }

            internal void Restore()
            {
                if (!view || !parent || view.parent == parent) return;
                view.SetParent(parent, false);
                view.SetSiblingIndex(sibling);
                view.anchorMin = anchorMin; view.anchorMax = anchorMax; view.pivot = pivot;
                view.sizeDelta = size; view.anchoredPosition = anchoredPosition;
                view.localScale = localScale; view.localRotation = localRotation;
            }
        }
    }


    // This component lives on the shared board, independently of any provider lifecycle root.
    internal sealed class PauseClipboardController : MonoBehaviour
    {
        private sealed class Claim
        {
            internal RectTransform Root, Owner;
            internal CanvasGroup ContentGrant, ViewGrant;
            internal string Identity;
            internal PauseClipboardHost.Region Region;
            internal bool Ready, Modal;
            internal float Height = 226f;
            internal NativeImageStyle Board, Paper, Clip;
            internal readonly List<ClipboardNativeNode> Reserved = new List<ClipboardNativeNode>();
            internal readonly List<ClipboardNativeNode> Priority = new List<ClipboardNativeNode>();
        }

        private static readonly List<PauseClipboardController> live = new List<PauseClipboardController>();
        private readonly PauseClipboardRegistrations<Claim> claims = new PauseClipboardRegistrations<Claim>();
        private readonly List<Claim> dead = new List<Claim>();
        private readonly List<ClipboardNativeNode> nativeReserved = new List<ClipboardNativeNode>();
        private readonly List<ClipboardNativeNode> nativePriority = new List<ClipboardNativeNode>();
        private readonly List<ClipboardNativeNode> nativeConfirmations = new List<ClipboardNativeNode>();
        private readonly List<PauseClipboardLayout.Bounds> obstacles = new List<PauseClipboardLayout.Bounds>();
        private readonly List<PauseClipboardLayout.Bounds> previousObstacles = new List<PauseClipboardLayout.Bounds>();
        private readonly Vector3[] corners = new Vector3[4];
        private Behaviour host;
        private Transform nativeLayer;
        private RectTransform root, canvasRect, page, frame, upper, lower;
        private Image boardImage, upperImage, lowerImage, clipImage;
        private Sprite ownedPaperSlice;
        private Canvas canvas;
        private CanvasGroup group;
        private ClipboardNativeNode visibility;
        private PauseClipboardHost.Mode mode;
        private Action<string> warn;
        private bool initialized, hasGeometry, valid, oldUpper, oldLower, noSpaceReported;
        private PauseClipboardLayout.Bounds previousSafe, previousMenu;
        private PauseClipboardLayout.Placement placement;
        private Claim previousSkin;
        private NativeSelectionScroll selectionScroll;
        private string hiddenReason;
        private int previousScreenWidth;
        private float upperHeight = 226f;

        private static void ApplySkin(NativeImageStyle style, Image target)
        {
            if (style == null) return;
            target.sprite = style.Sprite; target.overrideSprite = style.OverrideSprite; target.material = style.Material;
            target.color = style.Color; target.type = style.Type; target.preserveAspect = style.PreserveAspect;
            target.fillCenter = style.FillCenter; target.pixelsPerUnitMultiplier = style.PixelsPerUnit;
        }

        internal void Initialize(Behaviour host, RectTransform page, GameObject visibilityPage,
            Canvas canvas, PauseClipboardHost.Mode mode, Action<string> warn)
        {
            this.host = host;
            this.page = page;
            this.canvas = canvas;
            this.mode = mode;
            this.warn = warn;
            root = (RectTransform)transform;
            canvasRect = (RectTransform)canvas.transform;
            visibility = new ClipboardNativeNode(visibilityPage ? visibilityPage.transform : page);
            group = gameObject.AddComponent<CanvasGroup>();
            if (mode == PauseClipboardHost.Mode.SelectionSummary) selectionScroll = new NativeSelectionScroll(root);
            group.alpha = 0f;
            group.interactable = group.blocksRaycasts = false;
            frame = PauseClipboardHost.NewRect("Clipboard frame", selectionScroll != null ? selectionScroll.Content : root);
            boardImage = frame.gameObject.AddComponent<Image>();
            upper = PauseClipboardHost.NewRect("Ending region", frame);
            upperImage = upper.gameObject.AddComponent<Image>();
            lower = PauseClipboardHost.NewRect("Discoveries region", frame);
            lowerImage = lower.gameObject.AddComponent<Image>();
            var clip = PauseClipboardHost.NewRect("Native gold clip", frame);
            clipImage = clip.gameObject.AddComponent<Image>();
            foreach (var image in new[] { boardImage, upperImage, lowerImage, clipImage }) image.raycastTarget = false;
            // The visible panel receives pointer events before the native chapter cards beneath it.
            boardImage.raycastTarget = true;
            upperImage.enabled = lowerImage.enabled = mode == PauseClipboardHost.Mode.PauseRight;
            if (selectionScroll != null) boardImage.enabled = false;
            clip.anchorMin = clip.anchorMax = new Vector2(0f, 1f);
            clip.sizeDelta = new Vector2(30.0425f, 53.242f);
            clip.anchoredPosition = new Vector2(40.63227f, -12.423111f);
            ConfigureRegions(mode == PauseClipboardHost.Mode.PauseRight, true, mode == PauseClipboardHost.Mode.PauseRight ? 316f :
                mode == PauseClipboardHost.Mode.GardenHeader ? 500f : 480f,
                mode == PauseClipboardHost.Mode.PauseRight ? 480f :
                mode == PauseClipboardHost.Mode.GardenHeader ? 260f : 220f);
            CacheNativeLayout();
            var branch = (Transform)page;
            if (mode != PauseClipboardHost.Mode.PauseRight)
                while (branch.parent && branch.parent != canvasRect) branch = branch.parent;
            nativeLayer = branch;
            if (root.parent == branch.parent) root.SetSiblingIndex(branch.GetSiblingIndex() + 1);
            initialized = true;
            live.Add(this);
        }

        // Versioned protocol payloads contain only CLR primitives and Unity objects.
        private void ApplyClipboardRequest(object[] request)
        {
            int command = (int)request[0];
            var token = request[1] as RectTransform;
            if (command == 0)
            {
                string identity = (string)request[2];
                var contribution = new Claim
                {
                    Root = token,
                    Identity = identity,
                    Owner = (RectTransform)request[3],
                    Region = (PauseClipboardHost.Region)(int)request[4],
                    ContentGrant = token.GetComponent<CanvasGroup>(),
                    ViewGrant = (CanvasGroup)request[5]
                };
                var old = claims.Put(RegistrationKey(identity), contribution);
                if (old != null && old.Root != token)
                {
                    if (old.Root) { old.Root.gameObject.SetActive(false); Destroy(old.Root.gameObject); }
                    if (old.Owner) { old.Owner.gameObject.SetActive(false); Destroy(old.Owner.gameObject); }
                }
            }
            else
            {
                Claim claim = null;
                foreach (var current in claims.Values)
                    if (current.Root == token) { claim = current; break; }
                if (claim == null) return;
                switch (command)
                {
                    case 1:
                        claims.Remove(RegistrationKey(claim.Identity), claim);
                        if (claim.Root) { claim.Root.gameObject.SetActive(false); Destroy(claim.Root.gameObject); }
                        break;
                    case 2:
                        claim.Reserved.Clear();
                        foreach (var rect in (RectTransform[])request[2])
                            if (rect) claim.Reserved.Add(new ClipboardNativeNode(rect));
                        break;
                    case 3:
                        claim.Priority.Clear();
                        foreach (var item in (GameObject[])request[2])
                            if (item) claim.Priority.Add(new ClipboardNativeNode(item.transform));
                        break;
                    case 5:
                        claim.Ready = (bool)request[2];
                        break;
                    case 6:
                        claim.Modal = (bool)request[2];
                        break;
                    case 7:
                        claim.Board = NativeImageStyle.Unpack(request[2]);
                        claim.Paper = NativeImageStyle.Unpack(request[3]);
                        claim.Clip = NativeImageStyle.Unpack(request[4]);
                        previousSkin = null;
                        break;
                    case 8:
                        float height = (float)request[2];
                        if (!float.IsNaN(height) && !float.IsInfinity(height) && height >= 80f && height <= 600f)
                            claim.Height = height;
                        break;
                }
            }
            hasGeometry = false;
            if (claims.Count == 0) Retire();
        }

        private PauseClipboardKey RegistrationKey(string identity) =>
            new PauseClipboardKey(host.GetInstanceID(), identity, "");

        private void OnEnable()
        {
            _ = CanvasUpdateRegistry.instance;
            Canvas.willRenderCanvases += Place;
        }
        private void OnDisable() => Canvas.willRenderCanvases -= Place;
        private void OnDestroy()
        {
            selectionScroll?.Dispose(); live.Remove(this);
            if (ownedPaperSlice) Destroy(ownedPaperSlice);
        }

        private void Retire()
        {
            selectionScroll?.Dispose(); selectionScroll = null;
            gameObject.name += ".Released";
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void CacheNativeLayout()
        {
            // Native Page_Settings can stay active while its setting tabs are closed.
            // The serialized settingTabs object is the native pause manager's actual visibility gate.
            if (mode == PauseClipboardHost.Mode.PauseRight)
            {
                nativeReserved.Add(new ClipboardNativeNode(page));
                var settings = NativeUiReferences.PauseSettings(host);
                if (settings) nativePriority.Add(new ClipboardNativeNode(settings.transform));
            }
            foreach (var rect in canvasRect.GetComponentsInChildren<RectTransform>(true))
            {
                if (rect == root || rect.IsChildOf(root) || rect.name.StartsWith("AI2U.", StringComparison.Ordinal)) continue;
                string name = rect.name;
                if (mode != PauseClipboardHost.Mode.PauseRight && (name == "PageBG" || name == "BottomTab" || name == "Level Cards" ||
                    name == "Button_Close" || name == "Profile Icon" || name == "UI_Currency" || name == "ServerConditionIcon"))
                    nativeReserved.Add(new ClipboardNativeNode(rect));
                bool priority = name.StartsWith("Confirm", StringComparison.Ordinal) ||
                    name.StartsWith("NameEditContainer", StringComparison.Ordinal) ||
                    name == "Equip Item popup Window" || name == "Hide Setting Page Button" ||
                    name == "Page_Settings" || name == "Page_Audio" || name == "Page_Control" ||
                    name == "Page_Achievement" || name == "Page_Furniture";
                // Pause Page_Settings remains active after closing: use settingTabs above.
                if (mode == PauseClipboardHost.Mode.PauseRight)
                {
                    if (name.StartsWith("ConfirmPage_", StringComparison.Ordinal) && rect.parent == page.parent)
                        nativeConfirmations.Add(new ClipboardNativeNode(rect));
                    priority = false;
                }
                if (priority && rect != page && !page.IsChildOf(rect)) nativePriority.Add(new ClipboardNativeNode(rect));
            }
            if (mode == PauseClipboardHost.Mode.PauseRight && !nativeReserved.Exists(n => n.Rect == page))
                nativeReserved.Add(new ClipboardNativeNode(page));
        }

        private bool NativeAvailable()
        {
            if (!host || (mode != PauseClipboardHost.Mode.SelectionSummary && !host.isActiveAndEnabled) || !page || !canvas || !canvas.isActiveAndEnabled ||
                !visibility.Visible || (GameManager.isWarning && !ConfirmationOpen()) ||
                (mode != PauseClipboardHost.Mode.SelectionSummary && GameManager.gameStatus != GameStatus.Pause))
                return false;
            foreach (var node in nativePriority) if (node.Visible) return Hidden("native priority page: " + node.Transform.name);
            foreach (var claim in claims.Values)
                if (claim.Ready && claim.Owner && claim.Owner.gameObject.activeInHierarchy)
                    foreach (var node in claim.Priority) if (node.Visible) return Hidden("registered priority page: " + node.Transform.name);
            if (mode == PauseClipboardHost.Mode.GardenHeader)
                foreach (var other in live)
                    if (other && other != this && other.mode == PauseClipboardHost.Mode.SelectionSummary &&
                        other.HasReadyOwner() && other.NativeAvailable())
                        return false;
            hiddenReason = null;
            return true;
        }

        private bool Hidden(string reason)
        {
            if (hiddenReason != reason)
            {
                hiddenReason = reason;
                warn?.Invoke("Clipboard " + mode + " hidden by " + reason);
            }
            return false;
        }

        private bool ConfirmationOpen() => nativeConfirmations.Any(node => node.Visible);

        private void OrderBelowConfirmation()
        {
            // The container shares PageBG's parent, so the native dialog AND its BG
            // dimmer cover the board. Do not modify native siblings or copy their alpha.
            var confirmation = nativeConfirmations.Where(node => node.Visible && node.Transform.parent == root.parent)
                .OrderBy(node => node.Transform.GetSiblingIndex()).FirstOrDefault();
            if (confirmation != null)
            {
                if (root.GetSiblingIndex() > confirmation.Transform.GetSiblingIndex())
                    root.SetSiblingIndex(confirmation.Transform.GetSiblingIndex());
            }
            else if (nativeLayer && root.parent == nativeLayer.parent &&
                root.GetSiblingIndex() != nativeLayer.GetSiblingIndex() + 1)
                root.SetSiblingIndex(nativeLayer.GetSiblingIndex() + 1);
        }

        private bool HasReadyOwner()
        {
            foreach (var claim in claims.Values)
                if (claim.Ready && claim.Owner && claim.Owner.gameObject.activeInHierarchy) return true;
            return false;
        }

        private void Place()
        {
            if (!initialized) return;
            if (!host || !page) { Retire(); return; }
            dead.Clear();
            foreach (var claim in claims.Values)
                if (!claim.Root || !claim.Owner) dead.Add(claim);
            foreach (var deadClaim in dead)
            {
                if (deadClaim.Root) Destroy(deadClaim.Root.gameObject);
                claims.Remove(RegistrationKey(deadClaim.Identity), deadClaim);
                hasGeometry = false;
            }
            if (claims.Count == 0) { Retire(); return; }

            try
            {
                Claim upperOwner = null, lowerOwner = null, modalOwner = null;
                foreach (var claim in claims.Values)
                {
                    if (!claim.Ready || !claim.Owner.gameObject.activeInHierarchy) continue;
                    if (claim.Region == PauseClipboardHost.Region.Upper)
                    {
                        if (upperOwner == null || string.CompareOrdinal(claim.Identity, upperOwner.Identity) < 0)
                            upperOwner = claim;
                    }
                    else if (lowerOwner == null || string.CompareOrdinal(claim.Identity, lowerOwner.Identity) < 0)
                        lowerOwner = claim;
                }
                bool hasUpper = upperOwner != null, hasLower = lowerOwner != null;
                float requestedHeight = upperOwner?.Height ?? 226f;
                if (upperHeight != requestedHeight) { upperHeight = requestedHeight; hasGeometry = false; }
                if (upperOwner?.Modal == true) modalOwner = upperOwner;
                if (lowerOwner?.Modal == true) modalOwner = lowerOwner;
                bool available = NativeAvailable() && (hasUpper || hasLower);
                bool confirmationOpen = ConfirmationOpen();
                if (available)
                {
                    ComputePlacement(hasUpper, hasLower);
                    if (mode == PauseClipboardHost.Mode.PauseRight) OrderBelowConfirmation();
                    else if (root.parent == canvasRect && nativeLayer && nativeLayer.parent == canvasRect &&
                        root.GetSiblingIndex() < nativeLayer.GetSiblingIndex())
                        root.SetSiblingIndex(nativeLayer.GetSiblingIndex() + 1);
                }

                var skin = upperOwner?.Board != null ? upperOwner : lowerOwner;
                if (skin != null && skin != previousSkin)
                {
                    ApplySkin(skin.Board, boardImage);
                    if (ownedPaperSlice) Destroy(ownedPaperSlice);
                    var paper = mode == PauseClipboardHost.Mode.PauseRight
                        ? NativeUiReferences.ClipboardPaper(skin.Paper, out ownedPaperSlice) : skin.Paper;
                    ApplySkin(paper, upperImage);
                    ApplySkin(paper, lowerImage);
                    clipImage.gameObject.SetActive(skin.Clip != null);
                    ApplySkin(skin.Clip, clipImage);
                    previousSkin = skin;
                }
                FitPaperCorners(upperImage);
                FitPaperCorners(lowerImage);
                bool showFrame = available && valid && modalOwner == null;
                group.alpha = showFrame ? 1f : 0f;
                group.interactable = group.blocksRaycasts = showFrame && !confirmationOpen;
                foreach (var claim in claims.Values)
                {
                    bool winner = claim == upperOwner || claim == lowerOwner;
                    bool visible = available && winner && (modalOwner == null ? valid : claim == modalOwner);
                    if (claim.ViewGrant)
                    {
                        claim.ViewGrant.alpha = visible ? 1f : 0f;
                        claim.ViewGrant.interactable = claim.ViewGrant.blocksRaycasts = visible && !confirmationOpen;
                    }
                    if (claim.ContentGrant)
                    {
                        bool content = showFrame && winner;
                        claim.ContentGrant.alpha = content ? 1f : 0f;
                        claim.ContentGrant.interactable = claim.ContentGrant.blocksRaycasts = content && !confirmationOpen;
                    }
                }
                if (available && !valid && modalOwner == null && !noSpaceReported)
                {
                    noSpaceReported = true;
                    warn?.Invoke("Clipboard " + mode + ": no readable collision-free space; hidden.");
                }
                if (valid) noSpaceReported = false;
            }
            catch (Exception error)
            {
                group.alpha = 0f;
                group.interactable = group.blocksRaycasts = false;
                foreach (var claim in claims.Values)
                    if (claim.ViewGrant)
                    {
                        claim.ViewGrant.alpha = 0f;
                        claim.ViewGrant.interactable = claim.ViewGrant.blocksRaycasts = false;
                    }
                if (!noSpaceReported)
                {
                    noSpaceReported = true;
                    warn?.Invoke("Clipboard layout failed: " + error);
                }
            }
        }

        private void FitPaperCorners(Image image)
        {
            var sprite = image.overrideSprite ? image.overrideSprite : image.sprite;
            if (!sprite || image.type != Image.Type.Sliced ||
                !sprite.name.StartsWith("Top_NoteFrame", StringComparison.Ordinal)) return;
            // Use the paper's width to scale every fixed corner uniformly, irrespective
            // of its height. Account for Canvas reference PPU instead of assuming 100.
            float width = ((RectTransform)image.transform).rect.width;
            image.pixelsPerUnitMultiplier = sprite.rect.width / Mathf.Max(1f, width) *
                canvas.referencePixelsPerUnit / sprite.pixelsPerUnit;
        }

        private void ComputePlacement(bool hasUpper, bool hasLower)
        {
            if (selectionScroll != null)
            {
                valid = true;
                frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0, 1);
                frame.anchoredPosition = new Vector2(0, -selectionScroll.NativeHeight);
                frame.localScale = Vector3.one;
                ConfigureRegions(false, true, selectionScroll.Width, 220f);
                selectionScroll.Refresh();
                return;
            }
            var safe = SafeBounds();
            var menu = BoundsOf(page, canvasRect, corners);
            float paperTop = float.NaN;
            if (mode == PauseClipboardHost.Mode.PauseRight && page.GetComponent<Image>() is Image image &&
                image.sprite && image.sprite.name == "paused-screen_frame")
            {
                // Image.Simple + preserveAspect: map measured texture rows through
                // the actual rendered image rectangle, then into root-Canvas units.
                var r = image.GetPixelAdjustedRect();
                if (image.preserveAspect)
                {
                    float aspect = PauseClipboardLayout.PauseImageWidth / PauseClipboardLayout.PauseImageHeight;
                    if (r.width / r.height > aspect)
                    { float w = r.height * aspect; r.x += (r.width - w) * page.pivot.x; r.width = w; }
                    else
                    { float h = r.width / aspect; r.y += (r.height - h) * page.pivot.y; r.height = h; }
                }
                var shoulder = canvasRect.InverseTransformPoint(page.TransformPoint(new Vector3(r.center.x,
                    r.yMax - r.height * PauseClipboardLayout.PauseShoulderInset / PauseClipboardLayout.PauseImageHeight, 0f)));
                var paper = canvasRect.InverseTransformPoint(page.TransformPoint(new Vector3(r.center.x,
                    r.yMax - r.height * PauseClipboardLayout.PausePaperInset / PauseClipboardLayout.PauseImageHeight, 0f)));
                menu = new PauseClipboardLayout.Bounds(menu.Left, menu.Bottom, menu.Right, shoulder.y);
                paperTop = paper.y;
            }
            obstacles.Clear();
            foreach (var node in nativeReserved)
                if (node.Rect && node.Visible) obstacles.Add(BoundsOf(node.Rect, canvasRect, corners));
            foreach (var claim in claims.Values)
                if (claim.Ready && claim.Owner.gameObject.activeInHierarchy)
                    foreach (var node in claim.Reserved)
                        if (node.Rect && node.Visible) obstacles.Add(BoundsOf(node.Rect, canvasRect, corners));
            if (mode == PauseClipboardHost.Mode.PauseRight)
            {
                var viewport = canvasRect.rect;
                obstacles.Add(new PauseClipboardLayout.Bounds(viewport.xMin, viewport.yMin,
                    viewport.xMax, viewport.yMin + viewport.height * .17f));
                obstacles.Add(new PauseClipboardLayout.Bounds(viewport.xMin, viewport.yMax - viewport.height * .13f,
                    viewport.xMax, viewport.yMax));
            }
            if (SameGeometry(safe, menu, hasUpper, hasLower)) return;
            hasGeometry = true;
            oldUpper = hasUpper; oldLower = hasLower;
            previousSafe = safe; previousMenu = menu;
            previousScreenWidth = Screen.width;
            previousObstacles.Clear();
            previousObstacles.AddRange(obstacles);
            float reference = Mathf.Min(canvasRect.rect.width / 1920f, canvasRect.rect.height / 1080f);
            bool pause = mode == PauseClipboardHost.Mode.PauseRight;
            float width = pause ? 316f : mode == PauseClipboardHost.Mode.GardenHeader ? 500f : 480f;
            float height = pause ? (hasUpper && hasLower ? upperHeight + 254f : hasUpper ? upperHeight + 42f : 242f) :
                mode == PauseClipboardHost.Mode.GardenHeader ? 260f : 220f;
            float minimumHeight = pause ? (hasUpper && hasLower ? upperHeight + 174f : hasUpper ? upperHeight + 42f : 222f) :
                mode == PauseClipboardHost.Mode.GardenHeader ? 220f : 200f;
            float preferred = reference * (pause ? 1.45f : 1f);
            float minimum = Mathf.Max(reference * (pause ? .9f : .7f),
                240f * canvasRect.rect.width / Screen.width / width);
            var preference = pause ? PauseClipboardLayout.Preference.RightOfMenu : PauseClipboardLayout.Preference.TopRight;
            valid = PauseClipboardLayout.TryPlace(safe, obstacles, menu, preference, width, height, minimumHeight,
                preferred, minimum, 24f * reference, out placement, paperTop);
            if (!valid) return;
            frame.anchorMin = frame.anchorMax = frame.pivot = Vector2.zero;
            var local = root.InverseTransformPoint(canvasRect.TransformPoint(new Vector3(placement.Rect.Left, placement.Rect.Bottom, 0f)));
            frame.anchoredPosition = new Vector2(local.x - root.rect.xMin, local.y - root.rect.yMin);
            var canvasScale = canvasRect.lossyScale;
            var parentScale = root.lossyScale;
            frame.localScale = new Vector3(placement.Scale * canvasScale.x / parentScale.x,
                placement.Scale * canvasScale.y / parentScale.y, 1f);
            ConfigureRegions(hasUpper, hasLower, width, placement.Rect.Height / placement.Scale);
        }

        private void ConfigureRegions(bool hasUpper, bool hasLower, float width, float height)
        {
            frame.sizeDelta = new Vector2(width, height);
            upper.gameObject.SetActive(hasUpper);
            lower.gameObject.SetActive(hasLower);
            upper.anchorMin = upper.anchorMax = upper.pivot = new Vector2(0f, 1f);
            upper.anchoredPosition = new Vector2(14f, -PauseClipboardLayout.ClipboardPaperInset);
            upper.sizeDelta = new Vector2(width - 28f, upperHeight);
            lower.anchorMin = lower.anchorMax = lower.pivot = new Vector2(0f, 1f);
            float top = hasUpper ? upperHeight + 38f : 26f;
            lower.anchoredPosition = new Vector2(14f, -top);
            lower.sizeDelta = new Vector2(width - 28f, height - top - 16f);
        }

        private PauseClipboardLayout.Bounds SafeBounds()
        {
            var pixels = Screen.safeArea;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, pixels.min, camera, out var a) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, pixels.max, camera, out var b))
                return default;
            var viewport = canvasRect.rect;
            float margin = 24f * Mathf.Min(viewport.width / 1920f, viewport.height / 1080f);
            return new PauseClipboardLayout.Bounds(Mathf.Max(viewport.xMin, a.x), Mathf.Max(viewport.yMin, a.y),
                Mathf.Min(viewport.xMax, b.x), Mathf.Min(viewport.yMax, b.y)).Inset(margin);
        }

        internal static PauseClipboardLayout.Bounds BoundsOf(RectTransform rect, RectTransform canvas, Vector3[] corners)
        {
            rect.GetWorldCorners(corners);
            float left = float.PositiveInfinity, bottom = float.PositiveInfinity;
            float right = float.NegativeInfinity, top = float.NegativeInfinity;
            foreach (var corner in corners)
            {
                var point = canvas.InverseTransformPoint(corner);
                left = Mathf.Min(left, point.x); bottom = Mathf.Min(bottom, point.y);
                right = Mathf.Max(right, point.x); top = Mathf.Max(top, point.y);
            }
            return new PauseClipboardLayout.Bounds(left, bottom, right, top);
        }
        private bool SameGeometry(PauseClipboardLayout.Bounds safe, PauseClipboardLayout.Bounds menu, bool upper, bool lower)
        {
            if (!hasGeometry || previousScreenWidth != Screen.width || oldUpper != upper || oldLower != lower || !Same(safe, previousSafe) ||
                !Same(menu, previousMenu) || obstacles.Count != previousObstacles.Count) return false;
            for (int i = 0; i < obstacles.Count; i++)
                if (!Same(obstacles[i], previousObstacles[i])) return false;
            return true;
        }
        private static bool Same(PauseClipboardLayout.Bounds a, PauseClipboardLayout.Bounds b) =>
            a.Left == b.Left && a.Bottom == b.Bottom && a.Right == b.Right && a.Top == b.Top;
    }

    internal sealed class NativeSelectionScroll : IDisposable
    {
        private sealed class Saved
        {
            internal RectTransform Rect;
            internal int Sibling;
            internal Vector2 Min, Max, Pivot, Size, Position;
            internal float Height;
            internal Vector3 Scale;
            internal Quaternion Rotation;
        }
        private readonly RectTransform paper, viewport;
        private readonly List<Saved> originals = new List<Saved>();
        private readonly ScrollRect scroll;
        private bool disposed;
        internal RectTransform Content { get; }
        internal float Width => paper.rect.width;
        internal float NativeHeight { get; }
        internal NativeSelectionScroll(RectTransform viewport)
        {
            this.viewport = viewport;
            paper = (RectTransform)viewport.parent;
            NativeHeight = paper.rect.height;
            var background = viewport.gameObject.AddComponent<Image>();
            background.color = new Color(1, 1, 1, 0); background.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            Content = PauseClipboardHost.NewRect("Native details and registered progress", viewport);
            Content.anchorMin = new Vector2(0, 1); Content.anchorMax = Vector2.one;
            Content.pivot = new Vector2(.5f, 1); Content.anchoredPosition = Vector2.zero;
            Content.sizeDelta = new Vector2(0, NativeHeight + 220f);
            var children = new List<RectTransform>();
            foreach (Transform child in paper) if (child != viewport && child is RectTransform rect) children.Add(rect);
            // Capture all sibling indices before moving the first native child.
            foreach (var rect in children)
                originals.Add(new Saved { Rect = rect, Sibling = rect.GetSiblingIndex(), Min = rect.anchorMin, Max = rect.anchorMax,
                    Pivot = rect.pivot, Size = rect.sizeDelta, Position = rect.anchoredPosition, Height = rect.rect.height,
                    Scale = rect.localScale, Rotation = rect.localRotation });
            foreach (var saved in originals)
            {
                var rect = saved.Rect;
                float topY = saved.Position.y + NativeHeight * (saved.Min.y + (saved.Max.y - saved.Min.y) * saved.Pivot.y - 1);
                rect.SetParent(Content, false);
                rect.anchorMin = new Vector2(saved.Min.x, 1); rect.anchorMax = new Vector2(saved.Max.x, 1);
                rect.sizeDelta = new Vector2(saved.Size.x, saved.Height);
                rect.anchoredPosition = new Vector2(saved.Position.x, topY);
            }
            // Separate native endings and registered progress without changing the paper or equipment layout.
            var nativeDash = originals.FirstOrDefault(saved => saved.Rect.name == "Dash")?.Rect.GetComponent<Image>();
            if (nativeDash && nativeDash.sprite)
            {
                var separator = PauseClipboardHost.NewRect("Native endings-progress separator", Content);
                separator.anchorMin = separator.anchorMax = new Vector2(.5f, 1);
                separator.pivot = new Vector2(.5f, .5f); separator.anchoredPosition = new Vector2(0, -NativeHeight + 6);
                separator.sizeDelta = new Vector2(Mathf.Max(0, Width - 40), 2);
                var separatorImage = separator.gameObject.AddComponent<Image>();
                separatorImage.sprite = nativeDash.sprite; separatorImage.material = nativeDash.material; separatorImage.color = nativeDash.color; separatorImage.raycastTarget = false;
            }
            scroll.viewport = viewport; scroll.content = Content;
            scroll.horizontal = false; scroll.vertical = true; scroll.scrollSensitivity = 25;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            // A visible scrollbar makes the additional registered content discoverable.
            var track = PauseClipboardHost.NewRect("Native details scrollbar", viewport);
            track.anchorMin = new Vector2(1, 0); track.anchorMax = Vector2.one;
            track.pivot = new Vector2(1, .5f); track.offsetMin = new Vector2(-12, 12); track.offsetMax = new Vector2(-4, -12);
            var hit = track.gameObject.AddComponent<Image>(); hit.color = new Color(1, 1, 1, 0); hit.raycastTarget = true;
            var handle = PauseClipboardHost.NewRect("Native details scroll handle", track);
            PauseClipboardHost.Stretch(handle);
            var image = handle.gameObject.AddComponent<Image>();
            var board = paper.parent.GetComponent<Image>();
            if (board) { image.sprite = board.sprite; image.material = board.material; image.color = board.color; }
            image.raycastTarget = true;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop; scrollbar.handleRect = handle; scrollbar.targetGraphic = image;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalNormalizedPosition = 1f;
        }
        internal void Refresh() { Content.sizeDelta = new Vector2(0, NativeHeight + 220f); }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var saved in originals)
            {
                if (!saved.Rect || !paper) continue;
                saved.Rect.SetParent(paper, false); saved.Rect.SetSiblingIndex(saved.Sibling);
                saved.Rect.anchorMin = saved.Min; saved.Rect.anchorMax = saved.Max; saved.Rect.pivot = saved.Pivot;
                saved.Rect.sizeDelta = saved.Size; saved.Rect.anchoredPosition = saved.Position;
                saved.Rect.localScale = saved.Scale; saved.Rect.localRotation = saved.Rotation;
            }
        }
    }

    internal sealed class ClipboardNativeNode
    {
        internal readonly Transform Transform;
        internal RectTransform Rect => Transform as RectTransform;
        private readonly CanvasGroup[] groups;
        internal ClipboardNativeNode(Transform transform)
        {
            Transform = transform;
            groups = transform.GetComponentsInParent<CanvasGroup>(true);
        }
        internal bool Visible
        {
            get
            {
                if (!Transform || !Transform.gameObject.activeInHierarchy) return false;
                foreach (var group in groups)
                    if (group && group.enabled && group.alpha < .01f) return false;
                return true;
            }
        }
    }
}
