# AI2U Ending List in Pause Menu

[日本語](README_JA.md)

A mod for the Steam version of **[AI2U: With You 'Til The End](https://store.steampowered.com/app/2880730/)** that **adds the current chapter's ending list to the pause menu**. Check your ending collection and descriptions without leaving the stage.

As an additional feature, it adds a button to show or hide locked ending titles on both the new pause-menu list and the existing stage-entrance list.

Both buttons control the same display setting. Locked titles are hidden as “???” by default. Showing them reveals spoilers, so leave them hidden if you prefer to discover endings yourself.

## Requirements

Requires the full Steam AI2U game installed on Windows 10/11 64-bit, and BepInEx 6 Unity Mono x64. Tested with game Build 25238544 and BepInEx 6.0.0-be.791.

## Installation and updates

### Install BepInEx (if not already installed)

1. Close the game.
2. Open the [official BepInEx Bleeding Edge downloads](https://builds.bepinex.dev/projects/bepinex_be) and download the ZIP labeled **BepInEx Unity (Mono) for Windows (x64) games**. Look for `Unity.Mono-win-x64` in the filename.
3. In your Steam library, open AI2U's **Manage → Browse local files**, then open the **Game** folder inside it. This is the folder containing `AI2U - With you til the end.exe`.
4. Extract the downloaded ZIP and copy **all of its contents** into the Game folder. The `BepInEx` folder, `winhttp.dll`, `doorstop_config.ini` and other included files should be alongside the game executable.
5. Launch the full AI2U game from Steam once, then close it. Check that `Game/BepInEx/config` has been created.

For details, see the [official BepInEx Unity Mono installation guide](https://docs.bepinex.dev/master/articles/user_guide/installation/unity_mono.html).

### Install this mod

1. Close the game.
2. In your Steam library, open AI2U's **Manage → Browse local files**, then open the **Game** folder inside it.
3. Extract the release ZIP and copy its **BepInEx** folder into the Game folder. Merge folders when prompted.
4. Launch the full AI2U game from Steam.

The installed files should be at:

```text
Game/BepInEx/plugins/AI2U.EndingListInPauseMenu.dll
Game/BepInEx/plugins/AI2U.EndingListInPauseMenu/Localization/*.json
```

To update, close the game and replace this mod's DLL and language files. Do not leave renamed copies of the old DLL inside plugins. All nine language files are required. You can keep your settings file.

## Usage and settings

Open the pause menu during a stage to see the ending list and the button to show or hide locked titles on the right. This button also appears below the stage entrance's ending list when you select a chapter from the Mind Garden. Hover over an icon to read its description.

Click **Show locked titles** to reveal locked ending titles. The button changes to **Hide locked titles**; click it to hide them again. Use the mouse to operate the toggle button. The choice is shared between the stage entrance and pause menu.

Your existing ending unlock history is used immediately; you do not need to replay endings after installation. Toggling title visibility does not change ending unlocks, icon colors or achievements.

The choice is stored in `Game/BepInEx/config/ai2u.endinglistinpausemenu.json` and restored on the next launch. The file is created when you first toggle title visibility. Normally, you only need the in-game button to change it.

If the settings cannot be read, the original file is preserved and locked titles are hidden. If saving fails, the previous display choice is retained and the button shows an error. To reset the setting, close the game and move or delete this mod-specific file. Titles will be hidden on the next launch.

The button follows the game's display language. Translations are included for Chinese, English, Spanish, Japanese, German, Russian, Arabic, Polish and French. Ending names and descriptions use the game's own translations.

## If the list does not appear

Check that the mod is installed in BepInEx inside the Game folder, with the DLL and all nine language files at the paths shown above. Error details are recorded in `Game/BepInEx/LogOutput.log`.

## Uninstall

Close the game and remove the following file and folder:

- `Game/BepInEx/plugins/AI2U.EndingListInPauseMenu.dll`
- `Game/BepInEx/plugins/AI2U.EndingListInPauseMenu/`

To remove the display setting as well, delete `Game/BepInEx/config/ai2u.endinglistinpausemenu.json`.

## Development and verification

OpenAI Codex assisted development. The mod author verified the mod in-game.

## License

Copyright 2026 KwaiBird

PolyForm Noncommercial License 1.0.0. See the included `LICENSE.txt` and `NOTICE.txt` for the terms of use.

All rights in the game and its content remain with their respective rights holders. Third-party components remain the property of their respective owners.
