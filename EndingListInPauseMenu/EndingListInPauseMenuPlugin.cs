using System;
using System.Collections.Generic;
using System.IO;
using AI2U.SharedUi;
using BepInEx;
using BepInEx.Unity.Mono;
using HarmonyLib;
using I2.Loc;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AI2U.EndingListInPauseMenu
{
    [BepInPlugin(Id, "AI2U Ending List in Pause Menu", ReleaseVersion.LoaderVersion)]
    public sealed class EndingListInPauseMenuPlugin : BaseUnityPlugin
    {
        private const string Id = "ai2u.endinglistinpausemenu";
        private static EndingListInPauseMenuPlugin instance;
        private Harmony harmony;
        private PauseMenuSlot slot;
        private NativeEndingSelectionSlot selection;
        private GameObject cacheRoot;
        private NativeImageStyle backgroundTemplate;
        private NativeImageStyle boardTemplate;
        private NativeImageStyle clipTemplate;
        private NativeUiReferences.ClipboardHeadingLayout headingLayout;
        private NativeButtonStyle actionStyle;
        private NativeTextStyle actionLabel;
        private RevealSettings settings;
        private PauseText text;
        private readonly RectTransform[] templates = new RectTransform[5];

        private void Awake()
        {
            instance = this;
            harmony = new Harmony(Id);
            try
            {
                text = new PauseText(Path.Combine(Path.GetDirectoryName(Info.Location), "AI2U.EndingListInPauseMenu", "Localization"));
                settings = new RevealSettings(Path.Combine(Paths.ConfigPath, Id + ".json"), message => Logger.LogWarning(message));
                harmony.Patch(AccessTools.Method(typeof(UIManager_HubWorld), "Start"),
                    postfix: new HarmonyMethod(typeof(EndingListInPauseMenuPlugin), nameof(AfterHubStart)));
                harmony.Patch(AccessTools.Method(typeof(UIManager_HubWorld), "SelectLevel"),
                    prefix: new HarmonyMethod(typeof(EndingListInPauseMenuPlugin), nameof(AfterHubStart)));
                slot = new PauseMenuSlot(harmony, CreateView, RefreshView, message => Logger.LogWarning(message));
                selection = new NativeEndingSelectionSlot(harmony, CreateSelectionToggle,
                    root => root.GetComponentInChildren<EndingTitleReveal>(true).RefreshSelection(),
                    message => Logger.LogWarning(message));
                // Also supports enabling the plugin while a Hub instance already exists.
                foreach (var hub in NativeUiReferences.ExistingHubs()) Capture(hub);
                Logger.LogInfo("Ending List in Pause Menu " + ReleaseVersion.Label + " loaded.");
            }
            catch (Exception error)
            {
                Logger.LogError(error);
                OnDestroy();
                enabled = false;
            }
        }

        private static void AfterHubStart(UIManager_HubWorld __instance) => instance?.Capture(__instance);

        private void Capture(UIManager_HubWorld hub)
        {
            if (cacheRoot || !hub) return;
            GameObject pending = null;
            try
            {
                var native = NativeUiReferences.Hub(hub);
                var icons = native.Icons;
                var properties = native.Catalogs;
                if (icons == null || icons.Length == 0 || !icons[0] || properties == null || properties.Count != 5)
                    throw new InvalidOperationException("Native ending catalog unavailable or schema changed.");
                var source = native.EndingPanel;
                if (!source)
                    throw new InvalidOperationException("Native ending panel anchor changed.");
                pending = UiContent.Cache(Id, "native-ending-templates");
                backgroundTemplate = native.Paper; boardTemplate = native.Board; clipTemplate = native.Clip;
                headingLayout = native.Heading;
                actionStyle = native.Action.Button; actionLabel = native.Action.Label;
                NativeAssetLease.Retain(pending, new[] { backgroundTemplate, boardTemplate, clipTemplate }, new[] { actionLabel }, actionStyle);
                for (int stage = 0; stage < templates.Length; stage++)
                {
                    var data = properties[stage];
                    if (data.sprites == null || data.descriptions == null || data.sprites.Count != data.descriptions.Count)
                        throw new InvalidOperationException("Native ending images/descriptions do not match.");
                    var panel = UiContent.Clone(source, pending.transform);
                    templates[stage] = panel;
                    panel.name = "NativeEndings_" + (stage == 4 ? 99 : stage + 1);
                    UiContent.SetVisible(panel.gameObject, false);
                    var clonedGrid = panel.Find("Ending Icons Container");
                    // Keep only the title and the exact grid referenced by UIManager_HubWorld.
                    foreach (Transform child in panel)
                        if (child != clonedGrid && child.name != "Ending_Title")
                        {
                            UiContent.SetVisible(child.gameObject, false);
                            UiContent.Destroy(child.gameObject);
                        }
                    var clonedIcons = clonedGrid.GetComponentsInChildren<EndingIcon>(true);
                    if (clonedIcons.Length != icons.Length)
                        throw new InvalidOperationException("Native ending clone is incomplete.");
                    var locked = new bool[data.sprites.Count];
                    foreach (var icon in clonedIcons)
                    {
                        int index = NativeUiReferences.Ending(UiContent.OwnedEnding(icon)).Id;
                        ValidateLocalReferences(icon, panel);
                        // Prepare every catalog while the persistent root is inactive. The actual
                        // Image fields retain all stage sprites across scene/unused-asset unloading.
                        if (index >= 0 && index < locked.Length)
                            icon.UpdateUI(data.sprites[index], data.descriptions[index] ?? "", locked, Vector2.zero, 0f);
                        else
                            UiContent.SetVisible(icon.gameObject, false);
                        icon.OnPointerExit(null);
                    }
                }
                cacheRoot = pending;
                pending = null;
                Logger.LogInfo("Captured native ending title/grid for L1,L2,L3,L4,L99; original IDs and hidden slots retained.");
            }
            catch (Exception error)
            {
                if (pending) UiContent.Destroy(pending);
                backgroundTemplate = null;
                boardTemplate = clipTemplate = null;
                Array.Clear(templates, 0, templates.Length);
                Logger.LogWarning("Ending List in Pause Menu: catalog capture failed; native UI is unchanged: " + error);
            }
        }

        private static void ValidateLocalReferences(EndingIcon icon, RectTransform panel)
        {
            var reference = NativeUiReferences.Ending(UiContent.OwnedEnding(icon));
            foreach (var component in new Component[] { reference.Icon, reference.Background, reference.Description })
            {
                if (!component || !component.transform.IsChildOf(panel))
                    throw new InvalidOperationException("Cloned icon has an external or missing catalog reference.");
            }
        }

        internal static int CatalogIndex(int level) => level >= 1 && level <= 4 ? level - 1 : level == 99 ? 4 : -1;

        private static bool[] CurrentUnlocks() => GameManager.CurrentLevel switch
        {
            1 => GlobalSettings.endingUnlock_L1,
            2 => GlobalSettings.endingUnlock_L2,
            3 => GlobalSettings.endingUnlock_L3,
            4 => GlobalSettings.endingUnlock_L4,
            99 => GlobalSettings.endingUnlock_L99,
            _ => null
        };

        private RectTransform CreateView(PauseMenuSlot.Anchor anchor)
        {
            var parent = anchor.Page;
            int index = CatalogIndex(GameManager.CurrentLevel);
            if (index < 0) return null;
            if (!cacheRoot || !templates[index])
            {
                Logger.LogWarning("Ending List in Pause Menu: native ending catalog unavailable; list is not shown.");
                return null;
            }
            var sourceButton = actionStyle;
            var sourceLabel = actionLabel;
            var sourceImage = actionStyle?.Image;
            if (backgroundTemplate == null || boardTemplate == null || clipTemplate == null || sourceButton == null || sourceLabel == null || sourceImage == null)
            {
                Logger.LogWarning("Native background/button template missing; leaving pause menu unchanged.");
                return null;
            }
            GameObject wrapper = null;
            GameObject lifecycle = null;
            PauseClipboardHost clipboard = null;
            try
            {
                var registration = UiContent.Root(Id, "current-stage-endings", anchor.RootCanvas);
                lifecycle = registration.gameObject;
                lifecycle.layer = parent.gameObject.layer;
                clipboard = PauseClipboardHost.Mount(anchor.Host, Id, "current-stage-endings", registration,
                    parent, anchor.PausePage,
                    () => anchor.Host && anchor.Host.isActiveAndEnabled && GameManager.gameStatus == GameStatus.Pause,
                    message => Logger.LogWarning(message), PauseClipboardHost.Mode.PauseRight, PauseClipboardHost.Region.Upper);
                clipboard.SetSkin(boardTemplate, backgroundTemplate, clipTemplate);
                wrapper = UiContent.Create(clipboard.ContentRoot, "AI2U.EndingListInPauseMenu.CurrentStage");
                wrapper.layer = parent.gameObject.layer;
                UiContent.SetVisible(wrapper, false);
                var view = UiContent.Rect((RectTransform)wrapper.transform);
                view.sizeDelta = new Vector2(268f, 226f);
                var content = UiContent.Rect(UiContent.Clone(templates[index], view));
                content.anchorMin = content.anchorMax = content.pivot = new Vector2(0f, 1f);
                content.anchoredPosition = NativeUiReferences.ClipboardHeadingOffset(content,
                    clipboard.UpperRegion.rect.width, view.rect.width, headingLayout, out var starScale);
                UiContent.Rect(content.Find("Ending_Title/BlueStar_Image") as RectTransform).localScale = starScale;
                content.localScale = Vector3.one;
                UiContent.SetVisible(content.gameObject, true);

                var button = CreateToggle(view, out var label,
                    PauseClipboardLayout.EndingFooterBottom(clipboard.UpperRegion.rect.width));
                UiContent.Add<EndingTitleReveal>(wrapper).Initialize(content, button, label,
                    settings.ShowLockedTitles, settings.TrySave, text, () => settings.ShowLockedTitles,
                    height => { var sizedView = UiContent.Rect(view); sizedView.sizeDelta = new Vector2(268f, height); clipboard.SetContentHeight(height); },
                    clipboard.UpperRegion.rect.width);
                var hover = new List<RectTransform>();
                foreach (var icon in content.Find("Ending Icons Container").GetComponentsInChildren<EndingIcon>(true))
                    hover.Add(NativeUiReferences.Ending(UiContent.OwnedEnding(icon)).Description.transform as RectTransform);
                clipboard.RegisterNativeHover(hover);
                UiContent.SetVisible(wrapper, true);
                return registration;
            }
            catch
            {
                clipboard?.Dispose();
                if (wrapper) UiContent.Destroy(wrapper);
                if (lifecycle) UiContent.Destroy(lifecycle);
                throw;
            }
        }

        private Button CreateToggle(RectTransform view, out TMP_Text label, float bottom = 0f)
        {
                // Keep the native game-start button style without cloning game-start actions.
                var buttonObject = UiContent.Create(view, "ToggleLockedEndingTitles", typeof(Image), typeof(Button));
                buttonObject.layer = view.gameObject.layer;
                var buttonRect = UiContent.Rect((RectTransform)buttonObject.transform);
                buttonRect.anchorMin = buttonRect.anchorMax = new Vector2(.5f, 0f);
                buttonRect.pivot = new Vector2(.5f, 0f);
                buttonRect.anchoredPosition = new Vector2(0f, bottom);
                buttonRect.sizeDelta = new Vector2(160f, PauseClipboardLayout.EndingFooterButtonHeight);
                var buttonImage = buttonObject.GetComponent<Image>();
                actionStyle.Image.Apply(buttonImage);
                buttonImage.raycastTarget = true;
                var button = buttonObject.GetComponent<Button>();
                actionStyle.Apply(button);
                if (buttonImage.type != Image.Type.Sliced || !buttonImage.sprite || buttonImage.sprite.border == Vector4.zero)
                    throw new InvalidOperationException("Adaptive action requires the native nine-slice button background.");
                // Preserve the native menu's keyboard selection routes.
                button.navigation = new Navigation { mode = Navigation.Mode.None };

                var labelObject = UiContent.Create(buttonRect, "Label", typeof(TextMeshProUGUI));
                labelObject.layer = view.gameObject.layer;
                var labelRect = UiContent.Rect((RectTransform)labelObject.transform);
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = new Vector2(10f, 2f);
                labelRect.offsetMax = new Vector2(-10f, -2f);
                label = labelObject.GetComponent<TextMeshProUGUI>();
                label.font = actionLabel.Font;
                label.fontSharedMaterial = actionLabel.Material;
                label.color = actionLabel.Color;
                label.alignment = TextAlignmentOptions.Center;
                label.richText = false;
                label.enableAutoSizing = false;
                label.raycastTarget = false;
            return button;
        }

        private void CreateSelectionToggle(RectTransform root, Action<bool> apply)
        {
            var body = UiContent.Rect((RectTransform)UiContent.Create(root, "Content").transform);
            body.anchorMin = Vector2.zero; body.anchorMax = Vector2.one;
            body.offsetMin = body.offsetMax = Vector2.zero;
            var button = CreateToggle(body, out var label);
            UiContent.Add<EndingTitleReveal>(body.gameObject).InitializeSelection(button, label,
                () => settings.ShowLockedTitles, settings.TrySave, apply, text);
        }

        private void RefreshView(RectTransform registration, PauseMenuSlot.Anchor anchor)
        {
            var clipboard = registration.GetComponent<PauseClipboardHost>();
            var controls = clipboard.ContentRoot.GetComponentInChildren<EndingTitleReveal>(true);
            controls.Refresh(CurrentUnlocks());
            foreach (var localize in clipboard.ContentRoot.GetComponentsInChildren<Localize>(true)) localize.OnLocalize(true);
            Logger.LogInfo("Showing native ending catalog for L" + GameManager.CurrentLevel +
                "; visible icons=" + controls.VisibleCount + "; show locked titles=" + settings.ShowLockedTitles);
        }

        private void OnDestroy()
        {
            harmony?.UnpatchSelf();
            slot?.Dispose();
            selection?.Dispose();
            if (cacheRoot) UiContent.Destroy(cacheRoot);
            cacheRoot = null;
            backgroundTemplate = null;
            boardTemplate = clipTemplate = null;
            Array.Clear(templates, 0, templates.Length);
            if (instance == this) instance = null;
        }
    }
}
