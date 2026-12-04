using System;
using System.Collections.Generic;
using UnityEngine;

namespace AI2U.SharedUi
{
    // One source copy per plugin. Native callbacks drive attachment, never a scene scan.
    internal sealed class NativeUiSlot<THost, TAnchor> : IDisposable where THost : Behaviour
    {
        private readonly Func<TAnchor, RectTransform> create;
        private readonly Action<RectTransform, TAnchor> initialize;
        private readonly Action<RectTransform, TAnchor> refresh;
        private readonly Action<string> warn;
        private readonly Action<RectTransform, TAnchor> prepare;
        private readonly Dictionary<THost, RectTransform> views = new Dictionary<THost, RectTransform>();

        internal NativeUiSlot(Func<TAnchor, RectTransform> create, Action<RectTransform, TAnchor> initialize,
            Action<RectTransform, TAnchor> refresh,
            Action<string> warn, Action<RectTransform, TAnchor> prepare = null)
        {
            this.create = create;
            this.initialize = initialize;
            this.refresh = refresh;
            this.warn = warn;
            this.prepare = prepare;
        }

        internal RectTransform Show(THost host, RectTransform parent, TAnchor anchor)
        {
            if (!host || !parent)
                return null;

            try
            {
                if (!views.TryGetValue(host, out var view) || !view || view.parent != parent)
                {
                    Hide(host);
                    view = create(anchor);
                    if (!view)
                        return null;
                    views.Add(host, view);
                    UiContent.MountRoot(view, host);
                    view.gameObject.SetActive(false);
                    view.SetParent(parent, false);
                    prepare?.Invoke(view, anchor);
                    initialize(view, anchor);
                }

                refresh?.Invoke(view, anchor);
                view.gameObject.SetActive(true);
                return view;
            }
            catch (Exception error)
            {
                Hide(host);
                warn(error.ToString());
                return null;
            }
        }

        internal void Hide(THost host)
        {
            if (!views.TryGetValue(host, out var view))
                return;

            views.Remove(host);
            if (view)
            {
                view.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(view.gameObject);
            }
        }

        public void Dispose()
        {
            foreach (var host in new List<THost>(views.Keys))
                Hide(host);
        }

        internal void PruneDestroyed()
        {
            foreach (var host in new List<THost>(views.Keys))
                if (!host || !views[host]) Hide(host);
        }
    }
}
