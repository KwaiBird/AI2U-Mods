using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UI;

namespace AI2U.SharedUi
{
    // All provider-created UI is scoped to an inactive bootstrap root, a retained template
    // cache, or a root mounted by a native adapter. Providers cannot activate/reposition roots.
    internal static class UiContent
    {
        private static readonly ConditionalWeakTable<EndingIcon, OwnedEndingIcon> endingClones = new ConditionalWeakTable<EndingIcon, OwnedEndingIcon>();
        internal sealed class OwnedEndingIcon
        {
            internal readonly EndingIcon Icon;
            internal readonly UiOwnedRoot Scope;
            internal OwnedEndingIcon(EndingIcon icon, UiOwnedRoot scope) { Icon = icon; Scope = scope; }
        }
        private static void RegisterEndingClones(Component clone)
        {
            foreach (var icon in clone.GetComponentsInChildren<EndingIcon>(true))
                endingClones.Add(icon, new OwnedEndingIcon(icon, RequireOwned(icon.transform)));
        }
        internal static OwnedEndingIcon OwnedEnding(EndingIcon icon)
        {
            if (!icon || !endingClones.TryGetValue(icon, out var owned) || !owned.Scope || RequireOwned(icon.transform) != owned.Scope)
                throw new InvalidOperationException("Ending reference requires a live factory-registered clone in its original ownership scope.");
            return owned;
        }
        internal static RectTransform Root(string owner, string element, Transform parent = null, params Type[] components)
        {
            if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(element))
                throw new ArgumentException("UI ownership requires owner and element IDs.");
            foreach (var type in components) ValidateComponent(type);
            var go = new GameObject(owner + "." + element, typeof(RectTransform));
            go.SetActive(false);
            var rect = (RectTransform)go.transform;
            if (parent) { rect.SetParent(parent, false); go.layer = parent.gameObject.layer; }
            var scope = go.AddComponent<UiOwnedRoot>();
            scope.Owner = owner; scope.Element = element;
            foreach (var type in components)
                if (type != typeof(RectTransform)) { ValidateComponent(type); go.AddComponent(type); }
            return rect;
        }

        internal static GameObject Cache(string owner, string element)
        {
            var rect = Root(owner, element);
            rect.GetComponent<UiOwnedRoot>().IsCache = true;
            UnityEngine.Object.DontDestroyOnLoad(rect.gameObject);
            return rect.gameObject;
        }

        internal static GameObject Create(Transform parent, string name, params Type[] components)
        {
            RequireOwned(parent);
            foreach (var type in components) ValidateComponent(type);
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            foreach (var type in components)
                if (type != typeof(RectTransform)) { ValidateComponent(type); go.AddComponent(type); }
            return go;
        }

        internal static T Add<T>(GameObject node) where T : Component
        {
            RequireOwned(node.transform);
            ValidateComponent(typeof(T));
            return node.AddComponent<T>();
        }

        private static void ValidateComponent(Type type)
        {
            if (!typeof(Component).IsAssignableFrom(type))
                throw new ArgumentException("UI factory components must derive from Unity Component.");
            if (typeof(Camera).IsAssignableFrom(type) || typeof(Renderer).IsAssignableFrom(type) ||
                type.FullName.StartsWith("UnityEngine.UIElements.", StringComparison.Ordinal) ||
                typeof(Canvas).IsAssignableFrom(type) || typeof(CanvasGroup).IsAssignableFrom(type) ||
                typeof(UiOwnedRoot).IsAssignableFrom(type))
                throw new InvalidOperationException("The shared UI layer owns canvases, display gates and ownership markers.");
        }

        internal static T Clone<T>(T source, Transform parent) where T : Component
        {
            RequireOwned(parent);
            NativeUiReferences.RequireCloneSource(source);
            var clone = UnityEngine.Object.Instantiate(source, parent, false);
            RegisterEndingClones(clone);
            foreach (var icon in clone.GetComponentsInChildren<EndingIcon>(true))
            {
                if (icon.GetComponent<UiEndingFocus>()) continue;
                var selectable = icon.GetComponent<Selectable>() ?? icon.gameObject.AddComponent<Selectable>();
                selectable.targetGraphic = NativeUiReferences.Ending(OwnedEnding(icon)).Icon;
                icon.gameObject.AddComponent<UiEndingFocus>();
            }
            return clone;
        }

        internal static RectTransform CloneRoot(RectTransform source, string owner, string element)
        {
            NativeUiReferences.RequireCloneSource(source);
            var staging = Root(owner, element + ".bootstrap");
            var view = UnityEngine.Object.Instantiate(source, staging, false);
            view.gameObject.SetActive(false);
            view.SetParent(null, false);
            UnityEngine.Object.Destroy(staging.gameObject);
            view.name = owner + "." + element;
            var marker = view.gameObject.AddComponent<UiOwnedRoot>();
            marker.Owner = owner; marker.Element = element;
            RegisterEndingClones(view);
            return view;
        }

        internal static RectTransform Rect(RectTransform rect)
        {
            var scope = RequireOwned(rect);
            if (scope.transform == rect)
                throw new InvalidOperationException("Native adapters own root geometry. Lay out content inside the root.");
            return rect;
        }

        internal static void SetVisible(GameObject node, bool visible)
        {
            var scope = RequireOwned(node.transform);
            if (scope.gameObject == node)
                throw new InvalidOperationException("Only the registered native adapter may change root visibility.");
            node.SetActive(visible);
        }

        internal static void MoveFirst(Transform node)
        {
            RequireOwned(node);
            RequireOwned(node.parent);
            node.SetAsFirstSibling();
        }

        internal static void Destroy(UnityEngine.Object node)
        {
            if (!node) return;
            var component = node as Component;
            var gameObject = node as GameObject;
            RequireOwned(component ? component.transform : gameObject ? gameObject.transform : null);
            UnityEngine.Object.Destroy(node);
        }

        internal static UiOwnedRoot RequireOwned(Transform node)
        {
            if (!node) throw new InvalidOperationException("UI content requires a live owned parent.");
            var scope = node.GetComponentInParent<UiOwnedRoot>(true);
            if (!scope) throw new InvalidOperationException("UI content cannot attach to an unregistered native hierarchy.");
            return scope;
        }

        internal static bool IsOwned(Transform node) => node && node.GetComponentInParent<UiOwnedRoot>(true);

        // Called by shared native adapters, never by provider code.
        internal static void MountRoot(RectTransform root, Behaviour host)
        {
            var scope = root.GetComponent<UiOwnedRoot>();
            if (!scope || scope.IsCache)
                throw new InvalidOperationException("Register a factory bootstrap root with the native adapter.");
            scope.Host = host;
            scope.Mounted = true;
        }

        internal static void MountContribution(RectTransform root, string identity, Behaviour host)
        {
            root.gameObject.SetActive(false);
            var scope = root.gameObject.AddComponent<UiOwnedRoot>();
            scope.Owner = identity; scope.Element = "contribution"; scope.Host = host; scope.Mounted = true;
            root.gameObject.SetActive(true);
        }
    }

    internal sealed class UiOwnedRoot : MonoBehaviour
    {
        internal string Owner, Element;
        internal bool IsCache, Mounted;
        internal Behaviour Host;
        private void OnEnable()
        {
            if (!Mounted || IsCache || !Host)
                gameObject.SetActive(false);
        }
    }
    // The native EndingIcon only exposes pointer handlers. Mod-owned clones also expose focus inspection.
    internal sealed class UiEndingFocus : MonoBehaviour, UnityEngine.EventSystems.ISelectHandler,
        UnityEngine.EventSystems.IDeselectHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        private bool focused;
        public void OnSelect(UnityEngine.EventSystems.BaseEventData data) { focused = true; GetComponent<EndingIcon>().OnPointerEnter(null); }
        public void OnDeselect(UnityEngine.EventSystems.BaseEventData data) { focused = false; GetComponent<EndingIcon>().OnPointerExit(null); }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData data) { if (focused) GetComponent<EndingIcon>().OnPointerEnter(null); }
        private void OnDisable() { focused = false; var icon = GetComponent<EndingIcon>(); if (icon) icon.OnPointerExit(null); }
    }
}
