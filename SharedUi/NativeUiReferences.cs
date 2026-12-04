using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using I2.Loc;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AI2U.SharedUi
{
    // The reference catalog is the only provider-facing entry to native UI assets.
    // Appearance catalogs contain asset references and copied values, never source components.
    internal static class NativeUiReferences
    {
        private static readonly ConditionalWeakTable<UIManager_HubWorld, HubCatalog> hubs =
            new ConditionalWeakTable<UIManager_HubWorld, HubCatalog>();
        private static readonly ConditionalWeakTable<Component, ReferenceRole> cloneSources =
            new ConditionalWeakTable<Component, ReferenceRole>();
        private sealed class ReferenceRole { internal string Name; }

        internal sealed class HubCatalog
        {
            internal EndingIcon[] Icons;
            internal List<UIManager_HubWorld.EndingIconProperties> Catalogs;
            internal RectTransform EndingPanel;
            internal NativeImageStyle Board, Paper, Clip, Divider;
            internal ButtonCatalog Action;
            internal ClipboardHeadingLayout Heading;
        }

        internal readonly struct ClipboardHeadingLayout
        {
            internal readonly float PaperWidth;
            internal readonly Vector2 Inset, StarSize;
            internal ClipboardHeadingLayout(float width, Vector2 inset, Vector2 size)
            { PaperWidth = width; Inset = inset; StarSize = size; }
        }

        // Stay within the paper's local hierarchy: an inactive/animated outer Hub
        // must not turn these measurements into zero through a world-scale matrix.
        private static Vector3 PaperPoint(Transform node, Transform paper, Vector3 point, bool vector = false)
        {
            while (node && node != paper)
            {
                point = node.localRotation * Vector3.Scale(node.localScale, point);
                if (!vector) point += node.localPosition;
                node = node.parent;
            }
            if (!node) throw new InvalidOperationException("Native heading is outside its paper.");
            return point;
        }

        private static ClipboardHeadingLayout ReadClipboardHeading(RectTransform paper)
        {
            var star = paper.Find("Background_panel/Background_Title/BlueStar_Image") as RectTransform;
            if (!star || paper.rect.width <= 0f) throw new InvalidOperationException("Native paper heading contract changed.");
            var center = PaperPoint(star, paper, Vector3.zero);
            var size = PaperPoint(star, paper, new Vector3(star.rect.width, star.rect.height, 0f), true);
            return new ClipboardHeadingLayout(paper.rect.width,
                new Vector2(center.x - paper.rect.xMin, paper.rect.yMax - center.y),
                new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y)));
        }

        internal static Vector2 ClipboardHeadingOffset(RectTransform content, float paperWidth, float contentWidth,
            ClipboardHeadingLayout native, out Vector3 starScale)
        {
            UiContent.RequireOwned(content);
            var star = content.Find("Ending_Title/BlueStar_Image") as RectTransform;
            if (!star || native.PaperWidth <= 0f || star.rect.width <= 0f || star.rect.height <= 0f)
                throw new InvalidOperationException("Clipboard heading contract changed.");
            float scale = paperWidth / native.PaperWidth;
            var center = PaperPoint(star, content, Vector3.zero);
            starScale = new Vector3(native.StarSize.x * scale / star.rect.width,
                native.StarSize.y * scale / star.rect.height, star.localScale.z);
            return new Vector2(native.Inset.x * scale - (paperWidth - contentWidth) * .5f - center.x,
                -native.Inset.y * scale - center.y);
        }

        internal sealed class ProgressCatalog
        {
            internal NativeImageStyle Board, Paper, Clip, Blank, Divider;
            internal NativeButtonStyle Button;
            internal NativeTextStyle Heading, Body, ButtonLabel;
        }

        internal readonly struct ButtonCatalog
        {
            internal readonly NativeButtonStyle Button;
            internal readonly NativeImageStyle Image;
            internal readonly NativeTextStyle Label;
            internal ButtonCatalog(Button button)
            {
                var image = button ? button.targetGraphic as Image : null;
                var label = button ? button.GetComponentInChildren<TMP_Text>(true) : null;
                if (!button || !image || !label) throw new InvalidOperationException("Native UI button contract changed.");
                Button = NativeButtonStyle.Capture(button);
                Image = NativeImageStyle.Capture(image);
                Label = NativeTextStyle.Capture(label);
            }
        }

        internal sealed class EndingCatalog
        {
            internal int Id;
            internal Image Icon, Background;
            internal Localize Description;
            internal string Term;
            internal Sprite LongBubble;
        }

        internal static UIManager_HubWorld[] ExistingHubs() =>
            UnityEngine.Object.FindObjectsOfType<UIManager_HubWorld>(true);

        internal static HubCatalog Hub(UIManager_HubWorld host)
        {
            if (!host) throw new ArgumentException("A live Hub UI host is required.");
            return hubs.GetValue(host, ReadHub);
        }

        private static HubCatalog ReadHub(UIManager_HubWorld host)
        {
            var icons = Read<EndingIcon[]>(host, "m_endingIcons");
            var catalogs = Read<List<UIManager_HubWorld.EndingIconProperties>>(host, "endingIconProperties");
            var panel = icons?.FirstOrDefault(i => i)?.transform.parent?.parent as RectTransform;
            if (!panel || !panel.Find("Ending_Title") || catalogs == null || catalogs.Count != 5)
                throw new InvalidOperationException("Native ending catalog contract changed.");
            var paper = panel.parent?.GetComponent<Image>();
            var board = panel.parent?.parent?.GetComponent<Image>();
            var clip = panel.parent?.parent?.parent?.Find("Clip")?.GetComponent<Image>();
            if (!paper || !paper.sprite || !board || !board.sprite || !clip || !clip.sprite)
                throw new InvalidOperationException("Native clipboard image contract changed.");
            AllowClone(panel, "hub.endings");
            return new HubCatalog { Icons = icons, Catalogs = catalogs, EndingPanel = panel,
                Board = NativeImageStyle.Capture(board), Paper = NativeImageStyle.Capture(paper), Clip = NativeImageStyle.Capture(clip),
                Heading = ReadClipboardHeading((RectTransform)paper.transform),
                Divider = NativeImageStyle.Capture(paper.transform.Find("Dash")?.GetComponent<Image>()),
                Action = new ButtonCatalog(host.LevelContainer ? host.LevelContainer.transform.Find("Start Game Buttons Container/Start Game Button")?.GetComponent<Button>() : null) };
        }

        internal static ProgressCatalog Progress(UIManager_HubWorld host)
        {
            var ending = Hub(host);
            if (!host.LevelContainer) throw new InvalidOperationException("Native level detail page missing.");
            var level = host.LevelContainer.transform;
            var blank = level.Find("NameEditContainer_NPC 1st Name Process/NameEdit_PopUp_Frame/NameEdit_Background")?.GetComponent<Image>();
            var button = level.Find("Start Game Buttons Container/Start Game Button")?.GetComponent<Button>();
            var body = level.Find("Level Descriotion BG/Level Description Text")?.GetComponent<TMP_Text>();
            var title = ending.EndingPanel.Find("Ending_Title")?.GetComponent<TMP_Text>();
            var style = new ButtonCatalog(button);
            if (!blank || !blank.sprite || !body || !title)
                throw new InvalidOperationException("Native progress panel contract changed.");
            return new ProgressCatalog { Board = ending.Board, Paper = ending.Paper, Clip = ending.Clip,
                Blank = NativeImageStyle.Capture(blank), Divider = ending.Divider, Button = style.Button, Heading = NativeTextStyle.Capture(title), Body = NativeTextStyle.Capture(body), ButtonLabel = style.Label };
        }

        // Same authoritative character/Sprite mapping used by the native chat-history UI.
        internal static Sprite[] StageFaces(UIManager_HubWorld host)
        {
            var result = new Sprite[5];
            var reference = Read<LocalReference>(host, "reference");
            var communicator = reference ? reference.GetReference<Communicator>("Communicator") : null;
            if (!communicator) throw new InvalidOperationException("Native Communicator reference missing.");
            var names = new[] { "", "Catgirl_Circle Icon", "Witch_Circle Icon", "Hologram_Circle Icon", "Siren_Circle Icon" };
            var mapping = communicator.NpcThumbnailMapper;
            var entries = Read<List<CharacterMasterBehavior>>(communicator, "npcList");
            for (int stage = 1; stage <= 4; stage++)
            {
                Sprite sprite = null;
                if (mapping != null) mapping.TryGetValue((Character)stage, out sprite);
                if (!sprite && entries != null)
                    sprite = entries.Where(e => (int)e.character == stage).Select(e => e.chatHistoryNPCThumbnail).FirstOrDefault();
                if (!sprite || sprite.name != names[stage])
                    throw new InvalidOperationException("Native round portrait contract changed for stage " + stage);
                result[stage] = sprite;
            }
            return result;
        }

        internal static int SelectedLevel(UIManager_HubWorld host) => Read<int>(host, "currentSelectingLevel");

        // Keep native hearts/corners/shadow outside the center stretched by short pause cards.
        // Only the new Sprite metadata is owned here; the installed texture stays untouched.
        internal static NativeImageStyle ClipboardPaper(NativeImageStyle source, out Sprite ownedSlice)
        {
            ownedSlice = null;
            if (source == null) return null;
            var sprite = source.OverrideSprite ? source.OverrideSprite : source.Sprite;
            if (!sprite || sprite.name != "Top_NoteFrame" || source.Type == Image.Type.Sliced) return source;
            var rect = sprite.rect;
            if (sprite.packed || rect.width != 508f || rect.height != 515f)
                throw new InvalidOperationException("Native clipboard paper layout changed; cannot preserve its decorations.");
            // 80px top/left/right include hearts and stars; 24px bottom includes shadow.
            // The remaining 348x411 center is solid RGBA (251,252,253,255).
            ownedSlice = Sprite.Create(sprite.texture, rect,
                new Vector2(sprite.pivot.x / rect.width, sprite.pivot.y / rect.height),
                sprite.pixelsPerUnit, 0, SpriteMeshType.FullRect, new Vector4(80f, 24f, 80f, 80f));
            ownedSlice.name = "Top_NoteFrame (clipboard slice)";
            ownedSlice.hideFlags = HideFlags.HideAndDontSave;
            return source.WithSlice(ownedSlice);
        }

        internal static RectTransform SelectionPaper(RectTransform page) =>
            page ? page.Find("Background_Ending_Frame/Backgound_frame/Top_Frame") as RectTransform : null;

        internal static IEnumerable<RectTransform> SelectionHover(RectTransform page)
        {
            var paper = SelectionPaper(page);
            if (!paper) yield break;
            foreach (var icon in paper.GetComponentsInChildren<EndingIcon>(true))
            {
                var description = Read<Localize>(icon, "m_TxtDescriptionLocalize");
                if (description && description.transform is RectTransform rect) yield return rect;
            }
        }

        internal static GameObject PauseSettings(Behaviour host) =>
            host && host.GetType().Name == "UIManager_PauseMenu" ? Read<GameObject>(host, "settingTabs") : null;

        internal static ButtonCatalog PauseButton(RectTransform page) =>
            new ButtonCatalog(page ? page.Find("ButtonGroup/Button_Resume")?.GetComponent<Button>() : null);

        internal sealed class InteractionCatalog
        {
            internal NativeImageStyle Paper;
            internal NativeButtonStyle Action;
        }
        // Borrow the active scene's native pause paper/action assets, never a mutable native UI element.
        internal static InteractionCatalog Interaction(Behaviour host)
        {
            foreach (var pause in UnityEngine.Object.FindObjectsOfType<UIManager_PauseMenu>(true))
            {
                if (pause.gameObject.scene != host.gameObject.scene) continue;
                var page = Read<GameObject>(pause, "pauseMenu")?.transform.Find("PageBG");
                var paper = page ? page.GetComponent<Image>() : null;
                var button = page ? page.Find("ButtonGroup/Button_Resume")?.GetComponent<Button>() : null;
                if (paper && paper.sprite && button) return new InteractionCatalog { Paper = NativeImageStyle.Capture(paper), Action = NativeButtonStyle.Capture(button) };
            }
            var hub = ExistingHubs().FirstOrDefault(h => h.gameObject.scene == host.gameObject.scene);
            if (!hub) return null;
            var catalog = Hub(hub);
            return new InteractionCatalog { Paper = catalog.Paper, Action = catalog.Action.Button };
        }

        internal static bool NativePauseVisible(Behaviour host)
        {
            foreach (var pause in UnityEngine.Object.FindObjectsOfType<UIManager_PauseMenu>(true))
                if (pause.gameObject.scene == host.gameObject.scene && Read<GameObject>(pause, "pauseMenu") is GameObject page && page.activeInHierarchy && !(PauseSettings(pause)?.activeInHierarchy ?? false))
                    return true;
            foreach (var garden in UnityEngine.Object.FindObjectsOfType<UIManager_EscMenu>(true))
            {
                if (garden.gameObject.scene != host.gameObject.scene) continue;
                var group = garden.GetComponent<CanvasGroup>();
                if (group && group.alpha > .99f && group.interactable) return true;
            }
            return false;
        }

        internal static EndingCatalog Ending(UiContent.OwnedEndingIcon owned)
        {
            var icon = owned?.Icon;
            if (owned == null || UiContent.OwnedEnding(icon) != owned)
                throw new InvalidOperationException("Ending requires a factory-issued owned reference.");
            UiContent.RequireOwned(icon ? icon.transform : null);
            return ReadEnding(icon);
        }

        // Only the selection adapter borrows native descriptions, validated against the host catalog.
        internal static EndingCatalog SelectionEnding(UIManager_HubWorld host, EndingIcon icon)
        {
            var hub = Hub(host);
            if (!icon || !hub.Icons.Contains(icon) || !icon.transform.IsChildOf(hub.EndingPanel))
                throw new InvalidOperationException("Ending does not belong to this native selection page.");
            return ReadEnding(icon);
        }

        private static EndingCatalog ReadEnding(EndingIcon icon)
        {
            return new EndingCatalog
            {
                Id = Read<int>(icon, "m_endingID"), Icon = Read<Image>(icon, "m_ImgIcon"),
                Background = Read<Image>(icon, "m_ImgDescriptionContainer"),
                Description = Read<Localize>(icon, "m_TxtDescriptionLocalize"),
                Term = Read<string>(icon, "m_description"), LongBubble = Read<Sprite>(icon, "m_SpriteBubbleLong")
            };
        }

        internal static Sprite Check => Resources.Load<Sprite>("2d/check");
        internal static TMP_FontAsset LanguageFont()
        {
            // I2 resolves Source.Assets first and suppresses RTL processing for asset names.
            // Most native fonts are registered assets, not Resources paths.
            return LocalizationManager.GetTranslatedObjectByTermName<TMP_FontAsset>("_LocalizationFont");
        }

        internal static void LocalizeActionLabel(TMP_Text label, float size)
        {
            UiContent.RequireOwned(label.transform);
            var font = LanguageFont();
            if (font) { label.font = font; label.fontSharedMaterial = font.material; }
            label.isRightToLeftText = LocalizationManager.IsRight2Left;
            label.fontSize = size; label.enableAutoSizing = false;
            label.fontStyle = FontStyles.Normal;
        }

        internal static void AllowClone(Component source, string role)
        {
            if (!source) throw new InvalidOperationException("Native UI reference is missing: " + role);
            cloneSources.GetValue(source, _ => new ReferenceRole { Name = role });
        }

        internal static void RequireCloneSource(Component source)
        {
            if (!source || (!UiContent.IsOwned(source.transform) && !cloneSources.TryGetValue(source, out _)))
                throw new InvalidOperationException("Clone only owned templates or native catalog references.");
        }

        private static T Read<T>(object host, string field) =>
            (T)AccessTools.Field(host.GetType(), field).GetValue(host);
    }
    internal sealed class NativeImageStyle
    {
        internal readonly Sprite Sprite, OverrideSprite;
        internal readonly Material Material;
        internal readonly Color Color;
        internal readonly Image.Type Type;
        internal readonly bool PreserveAspect, FillCenter;
        internal readonly float PixelsPerUnit;
        private NativeImageStyle(Sprite sprite, Sprite overrideSprite, Material material, Color color,
            Image.Type type, bool preserveAspect, bool fillCenter, float pixelsPerUnit)
        {
            Sprite = sprite; OverrideSprite = overrideSprite; Material = material; Color = color;
            Type = type; PreserveAspect = preserveAspect; FillCenter = fillCenter; PixelsPerUnit = pixelsPerUnit;
        }
        internal static NativeImageStyle Capture(Image image) => !image ? null : new NativeImageStyle(
            image.sprite, image.overrideSprite, image.material, image.color, image.type,
            image.preserveAspect, image.fillCenter, image.pixelsPerUnitMultiplier);
        internal NativeImageStyle WithSlice(Sprite sprite) => new NativeImageStyle(sprite, null, Material, Color,
            Image.Type.Sliced, false, FillCenter, PixelsPerUnit);
        internal void Apply(Image target)
        {
            UiContent.RequireOwned(target.transform);
            target.sprite = Sprite; target.overrideSprite = OverrideSprite; target.material = Material;
            target.color = Color; target.type = Type; target.preserveAspect = PreserveAspect;
            target.fillCenter = FillCenter; target.pixelsPerUnitMultiplier = PixelsPerUnit; target.raycastTarget = false;
        }
        internal object[] Pack() => new object[] { Sprite, OverrideSprite, Material, Color, (int)Type, PreserveAspect, FillCenter, PixelsPerUnit };
        internal static NativeImageStyle Unpack(object payload)
        {
            var data = payload as object[];
            if (data == null || data.Length != 8) return null;
            return new NativeImageStyle(data[0] as Sprite, data[1] as Sprite, data[2] as Material,
                (Color)data[3], (Image.Type)(int)data[4], (bool)data[5], (bool)data[6], (float)data[7]);
        }
    }
    internal sealed class NativeTextStyle
    {
        internal readonly TMP_FontAsset Font;
        internal readonly Material Material;
        internal readonly FontStyles FontStyle;
        internal readonly Color Color;
        private NativeTextStyle(TMP_Text source)
        { Font = source.font; Material = source.fontSharedMaterial; FontStyle = source.fontStyle; Color = source.color; }
        internal static NativeTextStyle Capture(TMP_Text source) => source ? new NativeTextStyle(source) : null;
        internal void Apply(TMP_Text target)
        {
            UiContent.RequireOwned(target.transform);
            target.font = Font; target.fontSharedMaterial = Material; target.fontStyle = FontStyle; target.color = Color;
            target.raycastTarget = false; target.richText = false; target.enableWordWrapping = true;
        }
    }
    internal sealed class NativeButtonStyle
    {
        internal readonly NativeImageStyle Image;
        internal readonly ColorBlock Colors;
        internal readonly SpriteState Sprites;
        internal readonly Selectable.Transition Transition;
        private NativeButtonStyle(Button source)
        {
            Image = NativeImageStyle.Capture(source.targetGraphic as Image); Colors = source.colors; Sprites = source.spriteState;
            Transition = source.transition == Selectable.Transition.Animation ? Selectable.Transition.ColorTint : source.transition;
        }
        internal static NativeButtonStyle Capture(Button source) => source ? new NativeButtonStyle(source) : null;
        internal void Apply(Button target)
        {
            UiContent.RequireOwned(target.transform);
            var image = target.GetComponent<Image>(); Image.Apply(image); image.raycastTarget = true;
            target.targetGraphic = image; target.colors = Colors; target.spriteState = Sprites; target.transition = Transition;
        }
    }
    internal sealed class NativeAssetLease : MonoBehaviour
    {
        public Sprite[] Sprites;
        public Material[] Materials;
        public TMP_FontAsset[] Fonts;
        internal static void Retain(GameObject cache, NativeImageStyle[] images, NativeTextStyle[] texts, NativeButtonStyle button = null, Sprite extra = null)
        {
            var lease = UiContent.Add<NativeAssetLease>(cache);
            var sprites = new List<Sprite>(); var materials = new List<Material>();
            foreach (var image in images)
                if (image != null) { sprites.Add(image.Sprite); sprites.Add(image.OverrideSprite); materials.Add(image.Material); }
            if (extra) sprites.Add(extra);
            if (button != null)
            {
                sprites.Add(button.Image.Sprite); sprites.Add(button.Image.OverrideSprite); materials.Add(button.Image.Material);
                sprites.Add(button.Sprites.highlightedSprite); sprites.Add(button.Sprites.pressedSprite);
                sprites.Add(button.Sprites.selectedSprite); sprites.Add(button.Sprites.disabledSprite);
            }
            lease.Fonts = texts.Where(t => t != null).Select(t => t.Font).ToArray();
            materials.AddRange(texts.Where(t => t != null).Select(t => t.Material));
            lease.Sprites = sprites.ToArray(); lease.Materials = materials.ToArray();
        }
    }

}
