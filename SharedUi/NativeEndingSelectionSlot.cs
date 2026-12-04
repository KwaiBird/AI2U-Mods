using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace AI2U.SharedUi
{
    // A small contribution inside the existing native ending section, without a second paper.
    internal sealed class NativeEndingSelectionSlot : IDisposable
    {
        private static NativeEndingSelectionSlot active;
        private readonly Action<RectTransform, Action<bool>> create;
        private readonly Action<RectTransform> refresh;
        private readonly Action<string> warn;
        private readonly Dictionary<UIManager_HubWorld, Entry> entries = new Dictionary<UIManager_HubWorld, Entry>();
        private sealed class Saved
        {
            internal NativeUiReferences.EndingCatalog Native;
            internal string Term;
            internal Sprite Bubble;
        }
        private sealed class Entry
        {
            internal RectTransform Root;
            internal RectTransform Panel, Grid, Paper;
            internal Vector2 GridPosition;
            internal RectTransform Board, Equip, Group, Close, Start, Clip, CanvasRect;
            internal Canvas Canvas;
            internal Vector2 PaperSize, BoardSize, PanelPosition, EquipPosition, GroupPosition;
            internal Vector3 GroupScale;
            internal NativeImageStyle PaperStyle;
            internal Image PaperImage;
            internal Sprite Slice;
            internal GridLayoutGroup Layout;
            internal bool TwoRows;
            internal readonly Vector3[] Corners = new Vector3[4];
            internal EndingIcon[] Icons;
            internal readonly List<Saved> Saved = new List<Saved>();
        }
        internal NativeEndingSelectionSlot(Harmony harmony, Action<RectTransform, Action<bool>> create,
            Action<RectTransform> refresh, Action<string> warn)
        {
            if (active != null) throw new InvalidOperationException("Ending selection slot already registered.");
            active = this; this.create = create; this.refresh = refresh; this.warn = warn;
            Canvas.willRenderCanvases += Place;
            Patch(typeof(UIManager_HubWorld), "SelectLevel", nameof(BeforeSelect), true);
            Patch(typeof(UIManager_HubWorld), "SelectLevel", nameof(Selected));
            Patch(typeof(HubWorldState_Level), "EnterState", nameof(Entered));
            Patch(typeof(HubWorldState_Level), "ExitState", nameof(Exited));
            Patch(typeof(UIManager_HubWorld), "OnDisable", nameof(Disabled));
            void Patch(Type type, string name, string callback, bool prefix = false)
            {
                var method = new HarmonyMethod(typeof(NativeEndingSelectionSlot), callback);
                harmony.Patch(AccessTools.Method(type, name), prefix: prefix ? method : null, postfix: prefix ? null : method);
            }
        }
        private static void BeforeSelect(UIManager_HubWorld __instance) => active?.Hide(__instance);
        private static void Selected(UIManager_HubWorld __instance) => active?.Show(__instance);
        private static void Entered(StateMachine stateMachineContext)
        {
            if (stateMachineContext is HubWorldStateMachine machine) active?.Show(machine.UI_hubworld);
        }
        private static void Exited(StateMachine stateMachineContext)
        {
            if (stateMachineContext is HubWorldStateMachine machine) active?.Hide(machine.UI_hubworld);
        }
        private static void Disabled(UIManager_HubWorld __instance) => active?.Hide(__instance);
        private void Show(UIManager_HubWorld host)
        {
            if (!host || !host.LevelContainer || !host.LevelContainer.activeInHierarchy || entries.ContainsKey(host)) return;
            Entry entry = null;
            try
            {
                var catalog = NativeUiReferences.Hub(host);
                var panel = catalog.EndingPanel;
                var root = UiContent.Root("ai2u.endinglistinpausemenu", "selection-title-toggle", panel);
                UiContent.MountRoot(root, host);
                entry = new Entry { Root = root, Panel = panel, Icons = catalog.Icons,
                    Paper = NativeUiReferences.SelectionPaper(host.LevelContainer.transform as RectTransform),
                    Grid = panel.Find("Ending Icons Container") as RectTransform }; entries.Add(host, entry);
                entry.GridPosition = entry.Grid.anchoredPosition;
                var level = host.LevelContainer.transform;
                entry.Board = entry.Paper.parent as RectTransform;
                entry.Group = entry.Board.parent as RectTransform;
                entry.Equip = entry.Board.Find("Equip_panel") as RectTransform;
                entry.Clip = entry.Group.Find("Clip") as RectTransform;
                entry.Close = level.Find("Back Button") as RectTransform;
                // The scene also contains an obsolete container with the same name.
                foreach (var candidate in level.GetComponentsInChildren<Button>(true))
                    if (candidate.name == "Start Game Button" && candidate.transform.parent.parent == level &&
                        candidate.transform.parent is RectTransform startContainer && startContainer.anchorMin.x == 1f && startContainer.anchorMax.x == 1f)
                        entry.Start = candidate.transform as RectTransform;
                entry.Canvas = entry.Paper.GetComponentInParent<Canvas>().rootCanvas;
                entry.CanvasRect = entry.Canvas.transform as RectTransform;
                if (!entry.Equip || !entry.Clip || !entry.Close || !entry.Start)
                    throw new InvalidOperationException("Native selection footer geometry changed.");
                entry.PaperSize = entry.Paper.sizeDelta; entry.BoardSize = entry.Board.sizeDelta;
                entry.PanelPosition = panel.anchoredPosition; entry.EquipPosition = entry.Equip.anchoredPosition;
                entry.GroupPosition = entry.Group.anchoredPosition; entry.GroupScale = entry.Group.localScale;
                entry.Layout = entry.Grid.GetComponent<GridLayoutGroup>();
                entry.PaperImage = entry.Paper.GetComponent<Image>();
                entry.PaperStyle = NativeImageStyle.Capture(entry.PaperImage);
                var sliced = NativeUiReferences.ClipboardPaper(entry.PaperStyle, out entry.Slice);
                entry.PaperImage.sprite = sliced.Sprite; entry.PaperImage.overrideSprite = sliced.OverrideSprite;
                entry.PaperImage.type = sliced.Type; entry.PaperImage.preserveAspect = sliced.PreserveAspect;
                entry.PaperImage.pixelsPerUnitMultiplier = sliced.Sprite.rect.width / entry.Paper.rect.width *
                    entry.Canvas.referencePixelsPerUnit / sliced.Sprite.pixelsPerUnit;
                int visibleIcons = 0;
                foreach (var icon in entry.Icons) if (icon && icon.gameObject.activeSelf) visibleIcons++;
                // Build25238544: fixed six-column grid, 18.8 units between heading and icons.
                // Use 16 of those units for two rows, retaining the original heading/separator.
                entry.TwoRows = visibleIcons > 6;
                if (entry.TwoRows) entry.Grid.anchoredPosition = entry.GridPosition + new Vector2(0f, 16f);
                foreach (var icon in catalog.Icons)
                {
                    if (!icon) continue;
                    var native = NativeUiReferences.SelectionEnding(host, icon);
                    entry.Saved.Add(new Saved { Native = native, Term = native.Description.mTerm, Bubble = native.Background.sprite });
                }
                create(root, value => Apply(entry, value));
                refresh(root);
                root.gameObject.SetActive(true);
            }
            catch (Exception error) { Hide(host); warn?.Invoke("Native ending selection registration failed: " + error); }
        }
        private void Place()
        {
            foreach (var entry in entries.Values)
            {
                if (!entry.Root || !entry.Panel || !entry.Paper) continue;
                var panel = entry.Panel;
                var paper = entry.Paper;
                ResetGeometry(entry);
                float top = float.NegativeInfinity, bottom = float.PositiveInfinity;
                foreach (var icon in entry.Icons)
                {
                    if (!icon || !icon.gameObject.activeSelf) continue;
                    ((RectTransform)icon.transform).GetWorldCorners(entry.Corners);
                    foreach (var point in entry.Corners)
                    {
                        float y = paper.InverseTransformPoint(point).y;
                        top = Mathf.Max(top, y); bottom = Mathf.Min(bottom, y);
                    }
                }
                if (float.IsInfinity(bottom) || !entry.Layout) continue;
                float unit = Mathf.Abs(paper.InverseTransformVector(entry.Grid.TransformVector(Vector3.up)).y);
                // Reserve the native two-row position even when only one row is visible.
                float reserved = top + (entry.TwoRows ? 0f : 16f * unit) -
                    (entry.Layout.cellSize.y * 2f + entry.Layout.spacing.y) * unit;
                bottom = Mathf.Min(bottom, reserved);
                float height = Mathf.Max(entry.PaperSize.y,
                    paper.rect.yMax - bottom + PauseClipboardLayout.EndingFooterSpace(paper.rect.width));
                float growth = height - entry.PaperSize.y;
                paper.sizeDelta = new Vector2(entry.PaperSize.x, height);
                // Ending is bottom-anchored; retain its accepted position from the paper top.
                panel.anchoredPosition = entry.PanelPosition + new Vector2(0f, growth);
                entry.Equip.anchoredPosition = entry.EquipPosition - new Vector2(0f, growth);
                entry.Board.sizeDelta = entry.BoardSize + new Vector2(0f, growth);
                if (!FitSelection(entry))
                {
                    ResetGeometry(entry);
                    entry.Root.gameObject.SetActive(false);
                    continue;
                }
                entry.Root.gameObject.SetActive(true);
                var footerTop = panel.InverseTransformPoint(paper.TransformPoint(
                    new Vector3(paper.rect.center.x, paper.rect.yMin +
                        PauseClipboardLayout.EndingFooterBottom(paper.rect.width) + PauseClipboardLayout.EndingFooterButtonHeight, 0f)));
                var root = entry.Root;
                root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, 1f);
                root.sizeDelta = new Vector2(Mathf.Max(100f, panel.rect.width - 16f), PauseClipboardLayout.EndingFooterButtonHeight);
                root.anchoredPosition = new Vector2(footerTop.x - panel.rect.center.x, footerTop.y - panel.rect.yMax);
            }
        }
        private static void ResetGeometry(Entry entry)
        {
            entry.Paper.sizeDelta = entry.PaperSize; entry.Board.sizeDelta = entry.BoardSize;
            entry.Panel.anchoredPosition = entry.PanelPosition; entry.Equip.anchoredPosition = entry.EquipPosition;
            entry.Group.anchoredPosition = entry.GroupPosition; entry.Group.localScale = entry.GroupScale;
        }
        private static bool FitSelection(Entry entry)
        {
            var canvas = entry.CanvasRect;
            var camera = entry.Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : entry.Canvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, Screen.safeArea.min, camera, out var a) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, Screen.safeArea.max, camera, out var b))
                return false;
            var viewport = canvas.rect;
            var safe = new PauseClipboardLayout.Bounds(Mathf.Max(a.x, viewport.xMin), Mathf.Max(a.y, viewport.yMin),
                Mathf.Min(b.x, viewport.xMax), Mathf.Min(b.y, viewport.yMax));
            var body = PauseClipboardController.BoundsOf(entry.Board, canvas, entry.Corners);
            if (!body.Valid) return false; // Outer page animation has not reached a measurable scale yet.
            var clip = PauseClipboardController.BoundsOf(entry.Clip, canvas, entry.Corners);
            var close = PauseClipboardController.BoundsOf(entry.Close, canvas, entry.Corners);
            var start = PauseClipboardController.BoundsOf(entry.Start, canvas, entry.Corners);
            float margin = 8f * body.Width / entry.Board.rect.width;
            if (!PauseClipboardLayout.TryFitSelection(safe, body, close, start,
                Mathf.Max(0f, clip.Top - body.Top), margin, out var fit))
                return false;
            entry.Group.localScale = entry.GroupScale * fit.Scale;
            var actual = PauseClipboardController.BoundsOf(entry.Board, canvas, entry.Corners);
            var delta = canvas.TransformVector(new Vector3(fit.Rect.Left - actual.Left, fit.Rect.Top - actual.Top, 0f));
            var local = entry.Group.parent.InverseTransformVector(delta);
            entry.Group.anchoredPosition += new Vector2(local.x, local.y);
            return true;
        }
        private static void Apply(Entry entry, bool reveal)
        {
            foreach (var saved in entry.Saved)
            {
                var native = saved.Native;
                if (!native.Description || !native.Background) continue;
                native.Description.SetTerm(reveal && saved.Term == "MenuUI/???" ? "MenuUI/" + native.Term : saved.Term);
                native.Background.sprite = reveal && saved.Term == "MenuUI/???" ? native.LongBubble : saved.Bubble;
            }
        }
        private void Hide(UIManager_HubWorld host)
        {
            if (!entries.TryGetValue(host, out var entry)) return;
            Apply(entry, false); entries.Remove(host);
            if (entry.PaperStyle != null)
            {
                ResetGeometry(entry);
                entry.PaperImage.sprite = entry.PaperStyle.Sprite; entry.PaperImage.overrideSprite = entry.PaperStyle.OverrideSprite;
                entry.PaperImage.type = entry.PaperStyle.Type; entry.PaperImage.preserveAspect = entry.PaperStyle.PreserveAspect;
                entry.PaperImage.pixelsPerUnitMultiplier = entry.PaperStyle.PixelsPerUnit;
            }
            if (entry.Slice) UnityEngine.Object.Destroy(entry.Slice);
            if (entry.Grid) entry.Grid.anchoredPosition = entry.GridPosition;
            if (entry.Root) { entry.Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(entry.Root.gameObject); }
        }
        public void Dispose()
        {
            Canvas.willRenderCanvases -= Place;
            foreach (var host in new List<UIManager_HubWorld>(entries.Keys)) Hide(host);
            if (active == this) active = null;
        }
    }
}
