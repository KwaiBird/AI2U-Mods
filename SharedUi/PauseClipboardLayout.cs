using System;
using System.Collections.Generic;

namespace AI2U.SharedUi
{
    // Pure geometry, in root-Canvas coordinates. No Unity or scene state is read here.
    internal static class PauseClipboardLayout
    {
        internal readonly struct Bounds
        {
            internal readonly float Left, Bottom, Right, Top;
            internal Bounds(float left, float bottom, float right, float top)
            {
                Left = left; Bottom = bottom; Right = right; Top = top;
            }
            internal float Width => Right - Left;
            internal float Height => Top - Bottom;
            internal bool Valid => Width > 0f && Height > 0f;
            internal bool Intersects(Bounds other) =>
                Left < other.Right && Right > other.Left && Bottom < other.Top && Top > other.Bottom;
            internal bool Contains(Bounds other) =>
                Left <= other.Left && Right >= other.Right && Bottom <= other.Bottom && Top >= other.Top;
            internal Bounds Inset(float margin) =>
                new Bounds(Left + margin, Bottom + margin, Right - margin, Top - margin);
        }

        internal readonly struct Placement
        {
            internal readonly Bounds Rect;
            internal readonly float Scale;
            internal Placement(Bounds rect, float scale) { Rect = rect; Scale = scale; }
        }

        internal enum Preference { RightOfMenu, TopRight, BottomLeft }

        // Measured on the game's paused-screen_frame (407 x 512), not a screenshot guide.
        // The flat shoulder first crosses alpha 128 at row 23; the inner cream card
        // starts at row 57 after the pink band. Coordinates run down from the texture top.
        internal const float PauseImageWidth = 407f, PauseImageHeight = 512f;
        internal const float PauseShoulderInset = 23f, PausePaperInset = 57f;
        internal const float ClipboardPaperInset = 26f;
        // Local paper units. Gap/bottom are the selected design values; shadow is
        // measured on Top_NoteFrame (508px wide, last 8px below the white edge).
        internal const float EndingFooterGap = 24f, EndingFooterButtonHeight = 22f;
        internal static float EndingFooterBottom(float paperWidth) => 16f + 8f * paperWidth / 508f;
        internal static float EndingFooterSpace(float paperWidth) =>
            EndingFooterGap + EndingFooterButtonHeight + EndingFooterBottom(paperWidth);

        // Fit only the native information group; Close and Start remain fixed.
        internal static bool TryFitSelection(Bounds safe, Bounds body, Bounds close, Bounds start,
            float clipOutset, float margin, out Placement result)
        {
            result = default;
            if (!safe.Valid || !body.Valid || !close.Valid || !start.Valid) return false;
            float top = Math.Min(safe.Top - margin - clipOutset, close.Bottom - margin);
            float bottom = Math.Max(safe.Bottom + margin, start.Top + margin);
            float scale = Math.Min(1f, Math.Min((top - bottom) / body.Height,
                (safe.Width - margin * 2f) / body.Width));
            if (scale <= 0f) return false;
            float height = body.Height * scale, width = body.Width * scale;
            float actualTop = Math.Max(bottom + height, Math.Min(top, body.Top));
            float left = Math.Max(safe.Left + margin, Math.Min(safe.Right - margin - width, body.Left));
            result = new Placement(new Bounds(left, actualTop - height, left + width, actualTop), scale);
            return true;
        }
        internal static float PauseShoulderTop(Bounds image) => image.Top - image.Height * PauseShoulderInset / PauseImageHeight;
        internal static float PausePaperTop(Bounds image) => image.Top - image.Height * PausePaperInset / PauseImageHeight;

        internal static bool TryPlace(Bounds safe, IReadOnlyList<Bounds> obstacles, Bounds menu,
            Preference preference, float width, float height, float minimumHeight,
            float preferredScale, float minimumScale, float gap, out Placement result,
            float paperTop = float.NaN)
        {
            result = default;
            if (!safe.Valid || width <= 0f || height < minimumHeight || minimumHeight <= 0f ||
                minimumScale <= 0f || preferredScale < minimumScale)
                return false;

            if (preference == Preference.RightOfMenu)
            {
                if (!menu.Valid) return false;
                safe = new Bounds(Math.Max(safe.Left, menu.Right + gap), safe.Bottom, safe.Right, safe.Top);
                if (!safe.Valid) return false;
            }

            var spaces = new List<Bounds> { safe };
            foreach (var obstacle in obstacles)
            {
                if (!obstacle.Valid) continue;
                var blocked = obstacle.Inset(-gap);
                for (int i = spaces.Count - 1; i >= 0; i--)
                {
                    var space = spaces[i];
                    if (!space.Intersects(blocked)) continue;
                    spaces.RemoveAt(i);
                    Add(new Bounds(space.Left, space.Bottom, Math.Min(space.Right, blocked.Left), space.Top));
                    Add(new Bounds(Math.Max(space.Left, blocked.Right), space.Bottom, space.Right, space.Top));
                    Add(new Bounds(space.Left, space.Bottom, space.Right, Math.Min(space.Top, blocked.Bottom)));
                    Add(new Bounds(space.Left, Math.Max(space.Bottom, blocked.Top), space.Right, space.Top));
                }

                // Keep maximal empty rectangles so repeated/overlapping reservations stay bounded.
                for (int i = spaces.Count - 1; i >= 0; i--)
                    for (int j = 0; j < spaces.Count; j++)
                        if (i != j && spaces[j].Contains(spaces[i]))
                        {
                            spaces.RemoveAt(i);
                            break;
                        }
            }

            float bestScore = float.NegativeInfinity;
            foreach (var space in spaces)
            {
                float scale = Math.Min(preferredScale, Math.Min(space.Width / width, space.Height / minimumHeight));
                if (scale < minimumScale) continue;
                float actualHeight = Math.Min(height, space.Height / scale);
                float w = width * scale, h = actualHeight * scale;
                float left = preference == Preference.TopRight ? space.Right - w : space.Left;
                float bottom = preference == Preference.BottomLeft ? space.Bottom : space.Top - h;
                float targetTop = float.IsNaN(paperTop) ? menu.Top : paperTop + ClipboardPaperInset * scale;
                if (preference == Preference.RightOfMenu)
                    bottom = Math.Max(space.Bottom, Math.Min(space.Top - h, targetTop - h));

                var candidate = new Bounds(left, bottom, left + w, bottom + h);
                float distance = preference == Preference.BottomLeft
                    ? (left - safe.Left) + (bottom - safe.Bottom)
                    : preference == Preference.TopRight
                        ? (safe.Right - candidate.Right) + (safe.Top - candidate.Top)
                        : (left - safe.Left) + Math.Abs(candidate.Top - targetTop);
                float score = 1000f * scale / preferredScale + 150f * actualHeight / height -
                    distance / Math.Max(1f, safe.Width + safe.Height);
                if (score <= bestScore) continue;
                bestScore = score;
                result = new Placement(candidate, scale);
            }
            return bestScore > float.NegativeInfinity;

            void Add(Bounds bounds) { if (bounds.Valid) spaces.Add(bounds); }
        }
    }

    internal readonly struct PauseClipboardKey : IEquatable<PauseClipboardKey>
    {
        private readonly int host;
        private readonly string owner, element;
        internal PauseClipboardKey(int host, string owner, string element)
        {
            this.host = host; this.owner = owner; this.element = element;
        }
        public bool Equals(PauseClipboardKey other) =>
            host == other.host && owner == other.owner && element == other.element;
        public override bool Equals(object obj) => obj is PauseClipboardKey other && Equals(other);
        public override int GetHashCode()
        {
            unchecked { return ((host * 397) ^ (owner?.GetHashCode() ?? 0)) * 397 ^ (element?.GetHashCode() ?? 0); }
        }
    }

    internal sealed class PauseClipboardRegistrations<T> where T : class
    {
        private readonly Dictionary<PauseClipboardKey, T> entries = new Dictionary<PauseClipboardKey, T>();
        internal IEnumerable<T> Values => entries.Values;
        internal int Count => entries.Count;
        internal T Put(PauseClipboardKey key, T value)
        {
            entries.TryGetValue(key, out var previous);
            entries[key] = value;
            return ReferenceEquals(previous, value) ? null : previous;
        }
        internal void Remove(PauseClipboardKey key, T value)
        {
            if (entries.TryGetValue(key, out var current) && ReferenceEquals(current, value))
                entries.Remove(key);
        }
    }
}
