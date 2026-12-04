using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AI2U.SharedUi
{
    // The native pause page owns visibility, draw order and input. No extra Escape action.
    internal sealed class PauseMenuSlot : IDisposable
    {
        internal sealed class Anchor
        {
            internal UIManager_PauseMenu Host;
            internal RectTransform Page;
            internal GameObject PausePage;
            internal RectTransform RootCanvas;
        }
        private static PauseMenuSlot registration;
        private readonly NativeUiSlot<UIManager_PauseMenu, Anchor> slot;
        private readonly Action<string> warn;

        internal PauseMenuSlot(Harmony harmony, Func<Anchor, RectTransform> create,
            Action<RectTransform, Anchor> refresh, Action<string> warn)
        {
            if (registration != null)
                throw new InvalidOperationException("Pause menu already registered in this plugin.");
            this.warn = warn;
            slot = new NativeUiSlot<UIManager_PauseMenu, Anchor>(create, (view, anchor) => { }, refresh, warn);
            foreach (var name in new[] { "PauseMenuStart", "HideSettingPage" })
                harmony.Patch(AccessTools.Method(typeof(UIManager_PauseMenu), name),
                    postfix: new HarmonyMethod(typeof(PauseMenuSlot), nameof(AfterOpen)));
            foreach (var name in new[] { "PauseMenuEnd", "ShowSettingPage", "Restart", "BackToMainMenu",
                "BackToHubworld", "QuitGame", "OnDisable" })
                harmony.Patch(AccessTools.Method(typeof(UIManager_PauseMenu), name),
                    prefix: new HarmonyMethod(typeof(PauseMenuSlot), nameof(BeforeClose)));
            registration = this;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private static void AfterOpen(UIManager_PauseMenu __instance, GameObject ___pauseMenu)
        {
            if (registration == null || !__instance.isActiveAndEnabled || !___pauseMenu ||
                !___pauseMenu.activeInHierarchy || GameManager.gameStatus != GameStatus.Pause)
                return;
            var page = ___pauseMenu.transform.Find("PageBG") as RectTransform;
            if (!page)
            {
                registration.warn("Ending List in Pause Menu: native PageBG anchor missing; leaving menu unchanged.");
                return;
            }
            var canvas = page.GetComponentInParent<Canvas>();
            if (!canvas || canvas.rootCanvas.renderMode == RenderMode.WorldSpace) return;
            var rootCanvas = canvas.rootCanvas.transform as RectTransform;
            if (!rootCanvas) return;
            registration.slot.Show(__instance, rootCanvas, new Anchor
            {
                Host = __instance, Page = page, PausePage = ___pauseMenu, RootCanvas = rootCanvas
            });
        }

        private static void BeforeClose(UIManager_PauseMenu __instance) => registration?.slot.Hide(__instance);
        private void OnSceneUnloaded(Scene scene) => slot.Dispose();

        public void Dispose()
        {
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            slot.Dispose();
            if (registration == this) registration = null;
        }
    }
}
