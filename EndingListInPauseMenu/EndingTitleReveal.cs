using System;
using System.Linq;
using AI2U.SharedUi;
using I2.Loc;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AI2U.EndingListInPauseMenu
{
    // Changes only the description term and bubble on Mod-owned clones. Unlock data and icon colors
    // always come from the real native array passed to UpdateUI; no fabricated "all unlocked" array.
    internal sealed class EndingTitleReveal : MonoBehaviour
    {
        private EndingIcon[] icons;
        private Button button;
        private TMP_Text label;
        private bool showLocked;
        private bool[] unlocks;
        private Func<bool, bool> changed;
        private PauseText text;
        private bool saveFailed;
        private Func<bool> read;
        private Action<bool> applySelection;
        private Action<float> resize;
        private GridLayoutGroup grid;
        private float footerSpace;
        private readonly AdaptiveActionLabel actionFit = new AdaptiveActionLabel();
        private bool fitFailed;

        internal int VisibleCount => icons.Count(icon => icon.gameObject.activeSelf);

        internal void Initialize(RectTransform content, Button button, TMP_Text label,
            bool showLocked, Func<bool, bool> changed, PauseText text, Func<bool> read = null, Action<float> resize = null,
            float paperWidth = 288f)
        {
            icons = content.Find("Ending Icons Container").GetComponentsInChildren<EndingIcon>(true);
            grid = content.Find("Ending Icons Container").GetComponent<GridLayoutGroup>();
            this.button = button;
            this.label = label;
            this.showLocked = showLocked;
            this.changed = changed;
            this.text = text;
            this.read = read;
            this.resize = resize;
            footerSpace = PauseClipboardLayout.EndingFooterSpace(paperWidth);
            button.onClick.AddListener(Toggle);
            RefreshLabel();
        }

        internal void Refresh(bool[] actualUnlocks)
        {
            if (read != null) showLocked = read();
            unlocks = actualUnlocks;
            foreach (var icon in icons)
            {
                icon.UpdateUI(actualUnlocks, Vector2.zero, 0f);
                icon.OnPointerExit(null);
                var native = NativeUiReferences.Ending(UiContent.OwnedEnding(icon));
                int index = native.Id;
                if (showLocked && icon.gameObject.activeSelf && actualUnlocks != null &&
                    index >= 0 && index < actualUnlocks.Length && !actualUnlocks[index])
                {
                    native.Description.SetTerm("MenuUI/" + native.Term);
                    native.Background.sprite = native.LongBubble;
                }
            }
            RefreshLabel();
        }

        internal void InitializeSelection(Button button, TMP_Text label, Func<bool> read,
            Func<bool, bool> changed, Action<bool> apply, PauseText text)
        {
            this.button = button; this.label = label; this.read = read;
            this.changed = changed; applySelection = apply; this.text = text;
            button.onClick.AddListener(Toggle);
            RefreshSelection();
        }

        internal void RefreshSelection()
        {
            showLocked = read();
            applySelection(showLocked);
            RefreshLabel();
        }

        private void Toggle()
        {
            bool next = !showLocked;
            saveFailed = changed != null && !changed(next);
            if (saveFailed) { RefreshLabel(); return; }
            showLocked = next;
            if (applySelection != null) RefreshSelection();
            else Refresh(unlocks);
        }

        private void OnEnable()
        {
            LocalizationManager.OnLocalizeEvent += RefreshLabel;
            Canvas.willRenderCanvases += FitVisibleRows;
            RefreshLabel();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLocalizeEvent -= RefreshLabel;
            Canvas.willRenderCanvases -= FitVisibleRows;
        }
        private void FitVisibleRows()
        {
            FitLabel();
            if (resize == null || icons == null) return;
            float bottom = float.PositiveInfinity;
            float top = float.NegativeInfinity;
            var points = new Vector3[4];
            foreach (var icon in icons)
            {
                if (!icon || !icon.gameObject.activeSelf) continue;
                ((RectTransform)icon.transform).GetWorldCorners(points);
                foreach (var point in points)
                {
                    float y = transform.InverseTransformPoint(point).y;
                    bottom = Mathf.Min(bottom, y);
                    top = Mathf.Max(top, y);
                }
            }
            if (grid && !float.IsInfinity(bottom))
            {
                float twoRows = Mathf.Abs(transform.InverseTransformVector(grid.transform.TransformVector(
                    new Vector3(0f, grid.cellSize.y * 2f + grid.spacing.y, 0f))).y);
                bottom = Mathf.Min(bottom, top - twoRows);
            }
            if (!float.IsInfinity(bottom)) resize(Mathf.Max(120f, ((RectTransform)transform).rect.yMax - bottom +
                footerSpace));
        }
        private void OnDestroy()
        {
            LocalizationManager.OnLocalizeEvent -= RefreshLabel;
            Canvas.willRenderCanvases -= FitVisibleRows;
            if (button) button.onClick.RemoveListener(Toggle);
            changed = null;
        }

        private void RefreshLabel()
        {
            if (!label) return;
            // Native Hub Auto_button uses 8.85 text and a ~22-high action.
            NativeUiReferences.LocalizeActionLabel(label, 9f);
            if (text == null) return;
            string value = text.Get(LocalizationManager.CurrentLanguageCode, saveFailed ? "settings_save_failed" :
                showLocked ? "hide_locked_titles" : "show_locked_titles");
            label.text = LocalizationManager.FixRTL_IfNeeded(value);
            FitLabel();
        }

        private void FitLabel()
        {
            if (!label || !button || !label.font) return;
            var parent = button.transform.parent as RectTransform;
            if (!parent || parent.rect.width <= 0f) return;
            var result = actionFit.Fit((RectTransform)button.transform, label, Mathf.Max(0f, parent.rect.width - 16f));
            bool failed = result == AdaptiveActionLabel.Stage.Failed;
            if (failed && !fitFailed) Debug.LogWarning("[AI2U Ending List in Pause Menu] Action label cannot fit its bounded footer: " + LocalizationManager.CurrentLanguageCode);
            fitFailed = failed;
        }
    }
}
