using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AI2U.SharedUi
{
    // The caller supplies a bounded slot, padding and language-shaped text. Never rescale
    // the whole control: sliced corners, pointer area and text use the same RectTransform.
    internal sealed class AdaptiveActionLabel
    {
        internal enum Stage { Original, Width, Wrap, Shrink, Failed }
        internal Stage Result { get; private set; }
        private string text;
        private TMP_FontAsset font;
        private bool rtl, valid, wrapped;
        private float available, height, width, size;
        private float baseWidth, baseSize, minSize, padX, padY;
        private TMP_Text target;
        private RectTransform control;
        private Material material;
        private int lines;
        private FontStyles style;
        private TextAlignmentOptions alignment;
        private Vector4 margin;
        private float characterSpacing, wordSpacing, lineSpacing, paragraphSpacing;
        private Sprite background;
        private float backgroundUnits;
        private bool backgroundSliced;

        internal void Invalidate() => valid = false;

        internal Stage Fit(RectTransform button, TMP_Text label, float maximumWidth,
            float fixedHeight = 22f, float originalWidth = 160f, float normalSize = 9f,
            float minimumSize = 7f, float horizontalPadding = 20f, float verticalPadding = 4f, int maximumLines = 2)
        {
            float limit = Mathf.Max(0f, maximumWidth);
            var image = button.GetComponent<Image>();
            var sprite = image ? (image.overrideSprite ? image.overrideSprite : image.sprite) : null;
            float units = image ? image.pixelsPerUnit * image.pixelsPerUnitMultiplier : 0f;
            bool sliced = image && image.type == Image.Type.Sliced && sprite && sprite.border != Vector4.zero && units > 0f;
            // RefreshLabel may restore normalSize before reaching this method. Restore the
            // cached result cheaply; invalidate when the parent slot or native font changes.
            if (valid && target == label && control == button && text == label.text && font == label.font && rtl == label.isRightToLeftText &&
                available == limit && height == fixedHeight && baseWidth == originalWidth && baseSize == normalSize &&
                minSize == minimumSize && padX == horizontalPadding && padY == verticalPadding && lines == maximumLines && material == label.fontSharedMaterial &&
                style == label.fontStyle && alignment == label.alignment && margin == label.margin &&
                characterSpacing == label.characterSpacing && wordSpacing == label.wordSpacing &&
                lineSpacing == label.lineSpacing && paragraphSpacing == label.paragraphSpacing)
            {
                if (backgroundSliced != sliced || background != sprite || backgroundUnits != units) valid = false;
                else
                {
                if (button.rect.width == width && button.rect.height == fixedHeight &&
                    label.fontSize == size && label.enableWordWrapping == wrapped && !label.enableAutoSizing &&
                    label.rectTransform.rect.width == width - horizontalPadding && label.rectTransform.rect.height == fixedHeight - verticalPadding &&
                    label.overflowMode == (Result == Stage.Failed ? TextOverflowModes.Truncate : TextOverflowModes.Overflow))
                    return Result;
                Apply(width, size, wrapped);
                return Result;
                }
            }
            text = label.text; font = label.font; rtl = label.isRightToLeftText;
            available = limit; height = fixedHeight; valid = true;
            target = label; control = button; baseWidth = originalWidth; baseSize = normalSize;
            minSize = minimumSize; padX = horizontalPadding; padY = verticalPadding;
            lines = maximumLines; material = label.fontSharedMaterial;
            style = label.fontStyle; alignment = label.alignment; margin = label.margin;
            characterSpacing = label.characterSpacing; wordSpacing = label.wordSpacing;
            lineSpacing = label.lineSpacing; paragraphSpacing = label.paragraphSpacing;
            background = sprite; backgroundUnits = units; backgroundSliced = sliced;
            label.enableAutoSizing = false;
            label.overflowMode = TextOverflowModes.Overflow;
            float initial = Mathf.Min(originalWidth, limit);
            if (Try(initial, normalSize, false)) return Finish(Stage.Original);

            // Measure one line at the design size before allowing wrapping or shrinking.
            var preferred = label.GetPreferredValues(label.text, float.PositiveInfinity, float.PositiveInfinity);
            float expanded = Mathf.Min(limit, Mathf.Max(initial, Mathf.Ceil(preferred.x + horizontalPadding + 1f)));
            if (Try(expanded, normalSize, false)) return Finish(Stage.Width);
            if (Try(limit, normalSize, true)) return Finish(Stage.Wrap);

            // Only the final stage reduces text size. At the minimum size try wrapped and
            // unwrapped text: a shallow footer may fit one small line but not two.
            bool useWrap = true;
            if (!Try(limit, minimumSize, true))
            {
                useWrap = false;
                if (!Try(limit, minimumSize, false))
                {
                    label.overflowMode = TextOverflowModes.Truncate;
                    label.ForceMeshUpdate(true, true);
                    return Finish(Stage.Failed);
                }
            }
            float low = minimumSize, high = normalSize;
            for (int i = 0; i < 10; i++)
            {
                float candidate = (low + high) * .5f;
                if (Try(limit, candidate, useWrap)) low = candidate; else high = candidate;
            }
            Try(limit, low, useWrap);
            // Vertical font metrics can require shrink even for a short label (Arabic).
            // Do not leave an unnecessary maximum-width button behind in that case.
            if (label.textInfo.lineCount <= 1)
            {
                var compact = label.GetPreferredValues(label.text, float.PositiveInfinity, float.PositiveInfinity);
                float compactWidth = Mathf.Min(limit, Mathf.Max(initial, Mathf.Ceil(compact.x + horizontalPadding + 1f)));
                if (!Try(compactWidth, low, useWrap)) Try(limit, low, useWrap);
            }
            return Finish(Stage.Shrink);

            void Apply(float newWidth, float newSize, bool wrap)
            {
                button.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, newWidth);
                button.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, fixedHeight);
                var rect = label.rectTransform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(horizontalPadding * .5f, verticalPadding * .5f);
                rect.offsetMax = -rect.offsetMin;
                label.enableAutoSizing = false; label.enableWordWrapping = wrap;
                label.fontSize = newSize;
                label.overflowMode = Result == Stage.Failed ? TextOverflowModes.Truncate : TextOverflowModes.Overflow;
            }
            bool Try(float newWidth, float newSize, bool wrap)
            {
                width = newWidth; size = newSize; wrapped = wrap;
                Apply(newWidth, newSize, wrap);
                label.overflowMode = TextOverflowModes.Overflow;
                label.ForceMeshUpdate(true, true);
                var bounds = label.textBounds.size;
                return sliced && newWidth >= (sprite.border.x + sprite.border.z) / units &&
                    fixedHeight >= (sprite.border.y + sprite.border.w) / units &&
                    newWidth > horizontalPadding && fixedHeight > verticalPadding &&
                    !label.isTextOverflowing && bounds.x <= label.rectTransform.rect.width + .05f &&
                    bounds.y <= label.rectTransform.rect.height + .05f && label.textInfo.lineCount <= (wrap ? maximumLines : 1);
            }
            Stage Finish(Stage stage) { Result = stage; return stage; }
        }
    }
}
