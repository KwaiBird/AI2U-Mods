# Building from source

Requires .NET SDK 10, Python 3, PowerShell 7, and your own installed copy of AI2U with BepInEx 6 Unity Mono x64. Game and loader DLLs are referenced locally and are not distributed here.

Run from this repository's root. Set `$gameRoot` to the Game folder containing the game executable:

```powershell
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$gameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/AI2U/Game'
dotnet build EndingListInPauseMenu/AI2U.EndingListInPauseMenu.csproj -c Release -p:UseSharedCompilation=false "-p:GameRoot=$gameRoot"
pwsh -NoProfile -File EndingListInPauseMenu/Verify-Offline.ps1 -GameRoot $gameRoot
dotnet build EndingListInPauseMenu/Checks/Checks.csproj -c Release -p:UseSharedCompilation=false "-p:GameRoot=$gameRoot"
dotnet exec EndingListInPauseMenu/Checks/bin/Release/net10.0/AI2U.EndingListInPauseMenu.OfflineChecks.dll EndingListInPauseMenu/Localization
python EndingListInPauseMenu/Build-Release.py --game-root "$gameRoot" --output dist
```

Stop if a command fails. Output: `EndingListInPauseMenu/bin/Release/netstandard2.1/AI2U.EndingListInPauseMenu.dll`; package: `dist/AI2U.EndingListInPauseMenu-1.0.zip`.

The ordinary build includes the source UI policy analyzer and validates all nine localization files and their output copies. The offline checks inspect the compiled Mod's game contracts, metadata, UI integration, and settings/localization behavior. They do not launch the game. Optional inspection of extracted native assets is available through `Verify-Offline.ps1 -NativeAssetsDir <Assets-directory>`; extracted assets are not included.

`GameManagedDir` and `BepInExCoreDir` may be overridden separately if needed. The files under SharedUi are compiled into this Mod; there is no separate shared runtime DLL.

The source namespace, project directory, assembly and localization folder use `AI2U.EndingListInPauseMenu` / `EndingListInPauseMenu`. The plugin ID is `ai2u.endinglistinpausemenu` and its config filename is `ai2u.endinglistinpausemenu.json`.

The packaging command requires a clean committed checkout and runs the Release build, compiled contract checks, and settings/localization checks itself before creating the ZIP. It stops on failure and records the source commit. The release ZIP contains the Mod DLL, translations and user documents only.
