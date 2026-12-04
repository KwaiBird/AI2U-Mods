param(
    [Parameter(Mandatory=$true)][string]$GameRoot,
    [string]$NativeAssetsDir
)
$ErrorActionPreference = 'Stop'
$CecilPath = Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll'
Add-Type -Path $CecilPath
$gamePath = Join-Path $GameRoot 'AI2U - With you til the end_Data/Managed/Assembly-CSharp.dll'
$pluginPath = Join-Path $PSScriptRoot 'bin/Release/netstandard2.1/AI2U.EndingListInPauseMenu.dll'
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path $gamePath))
$plugin = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path $pluginPath))
try {
    $contracts = @{
        UIManager_HubWorld = @{ Fields = @('m_endingIcons','endingIconProperties'); Methods = @('Start','SelectLevel') }
        UIManager_PauseMenu = @{ Fields = @('pauseMenu'); Methods = @('PauseMenuStart','PauseMenuEnd','ShowSettingPage','HideSettingPage','Restart','BackToMainMenu','BackToHubworld','QuitGame','OnDisable') }
        EndingIcon = @{ Fields = @('m_endingID','m_ImgIcon','m_ImgDescriptionContainer','m_TxtDescriptionLocalize','m_description','m_SpriteBubbleLong'); Methods = @('UpdateUI','OnPointerExit') }
        GlobalSettings = @{ Fields = @('endingUnlock_L1','endingUnlock_L2','endingUnlock_L3','endingUnlock_L4','endingUnlock_L99'); Methods = @() }
    }
    foreach ($name in $contracts.Keys) {
        $type = $game.MainModule.Types | Where-Object FullName -EQ $name
        if (-not $type) { throw "Missing game type: $name" }
        foreach ($field in $contracts[$name].Fields) {
            if (-not ($type.Fields | Where-Object Name -EQ $field)) { throw "Missing field: $name.$field" }
        }
        foreach ($method in $contracts[$name].Methods) {
            if (-not ($type.Methods | Where-Object Name -EQ $method)) { throw "Missing method: $name.$method" }
        }
    }
    # Verify compiled mod never writes native game state and has no persistence/ending action calls.
    $instructions = @($plugin.MainModule.Types.Methods | Where-Object HasBody | ForEach-Object { $_.Body.Instructions })
    foreach ($i in $instructions) {
        if ($i.OpCode.Name -in 'stfld','stsfld' -and $i.Operand.DeclaringType.Scope.Name -eq 'Assembly-CSharp') {
            throw "Native game field write: $i"
        }
        if ($i.OpCode.Name -in 'call','callvirt') {
            if ($i.Operand.FullName -match 'SaveData|SaveAndUpload|UnlockEndingAchievement|OnEndingImplement|PlayerPrefs::Set|FieldInfo::SetValue') {
                throw "Unexpected persistence/game action: $i"
            }
        }
    }
    $pluginType = $plugin.MainModule.Types | Where-Object FullName -EQ 'AI2U.EndingListInPauseMenu.EndingListInPauseMenuPlugin'
    $identity = $pluginType.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'BepInPlugin' }
    if ($plugin.Name.Name -ne 'AI2U.EndingListInPauseMenu') { throw 'Public assembly name mismatch' }
    if ($identity.ConstructorArguments[0].Value -ne 'ai2u.endinglistinpausemenu') { throw 'Plugin ID mismatch' }
    if ($identity.ConstructorArguments[1].Value -ne 'AI2U Ending List in Pause Menu') { throw 'Plugin display name mismatch' }
    if ($identity.ConstructorArguments[2].Value -ne '1.0.0' -or $plugin.Name.Version.ToString() -ne '1.0.0.0') { throw 'Public 1.0 plugin version mismatch' }
    $information = $plugin.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'AssemblyInformationalVersionAttribute' }
    if ($information.ConstructorArguments[0].Value -ne '1.0') { throw 'Public informational version mismatch' }
    $strings = @($instructions | Where-Object { $_.OpCode.Name -eq 'ldstr' } | ForEach-Object { [string]$_.Operand })
    if ($strings -match '(?i)pause[ ._-]*endings' -or $plugin.MainModule.Types.FullName -match '(?i)pause[ ._-]*endings') { throw 'Obsolete Mod name remains in compiled code' }
    $awake = $pluginType.Methods | Where-Object Name -EQ 'Awake'
    $startupStrings = @($awake.Body.Instructions | Where-Object { $_.OpCode.Name -eq 'ldstr' } | ForEach-Object { [string]$_.Operand })
    foreach ($required in @('ai2u.endinglistinpausemenu', 'ai2u.endinglistinpausemenu.json', 'AI2U.EndingListInPauseMenu', 'Localization')) {
        if ($startupStrings -notcontains $required) { throw "Startup identity or path mismatch: $required" }
    }
    if (-not ($plugin.MainModule.Types.FullName -contains 'AI2U.SharedUi.UiEndingFocus')) { throw 'Native ending selection support missing' }
    if ($plugin.MainModule.Resources.Count -ne 0) { throw 'Unexpected bundled assets' }
    $foreign = @($plugin.AssemblyReferences | Where-Object { $_.Name -like 'AI2U.*' })
    if ($foreign.Count) { throw 'Unexpected runtime dependency on another AI2U mod' }
    $create = $pluginType.Methods | Where-Object Name -EQ 'CreateView'
    $createCalls = @($create.Body.Instructions | Where-Object { $_.OpCode.Name -in 'call','callvirt' } | ForEach-Object { $_.Operand.FullName })
    foreach ($required in @('PauseClipboardHost::Mount','PauseClipboardHost::SetSkin','PauseClipboardHost::RegisterNativeHover','PauseClipboardHost::get_ContentRoot')) {
        if (-not ($createCalls -match [regex]::Escape($required))) { throw "Shared clipboard registration missing: $required" }
    }
    if ($createCalls -match 'PrepareNativeRefresh|LegacyMount') { throw 'Temporary clipboard compatibility remains' }
    foreach ($required in @('UiContent::Root','UiContent::Create','UiContent::Clone','UiContent::Rect','UiContent::Add')) {
        if (-not ($createCalls -match [regex]::Escape($required))) { throw "Shared UI factory bypass: missing $required" }
    }
    $capture = $pluginType.Methods | Where-Object Name -EQ 'Capture'
    $captureCalls = @($capture.Body.Instructions | Where-Object { $_.OpCode.Name -in 'call','callvirt' } | ForEach-Object { $_.Operand.FullName })
    if (-not ($captureCalls -match 'NativeUiReferences::Hub') -or -not ($captureCalls -match 'UiContent::Cache')) { throw 'Native cache bypasses shared catalog/factory' }
    $providerTypes = $plugin.MainModule.Types | Where-Object { $_.Namespace -eq 'AI2U.EndingListInPauseMenu' }
    foreach ($i in @($providerTypes.Methods | Where-Object HasBody | ForEach-Object { $_.Body.Instructions })) {
        if ($i.OpCode.Name -in 'call','callvirt','newobj' -and $i.Operand.FullName -match 'UnityEngine.GameObject::\.ctor|UnityEngine.GameObject::AddComponent|UnityEngine.GameObject::SetActive|UnityEngine.Transform::SetParent|UnityEngine.Object::(Instantiate|Destroy|DontDestroyOnLoad)|UnityEngine.Resources::|UnityEngine.Sprite::Create') {
            throw "Raw provider UI operation: $i"
        }
    }
    $reveal = $plugin.MainModule.Types | Where-Object FullName -EQ 'AI2U.EndingListInPauseMenu.EndingTitleReveal'
    $refresh = $reveal.Methods | Where-Object Name -EQ 'Refresh'
    $calls = @($refresh.Body.Instructions | Where-Object { $_.OpCode.Name -in 'call','callvirt' } | ForEach-Object { $_.Operand.FullName })
    if (-not ($calls -match 'EndingIcon::UpdateUI')) { throw 'Reveal bypasses native unlock/color refresh' }
    if (-not ($calls -match 'Localize::SetTerm') -or -not ($calls -match 'Image::set_sprite')) { throw 'Reveal does not update native title and bubble' }
    if ($calls -match 'Image::set_color') { throw 'Reveal changes locked icon color' }
    foreach ($i in $refresh.Body.Instructions) {
        if ($i.OpCode.Name -like 'stelem*' -or $i.OpCode.Name -in 'stind.i1','stind.i4') { throw 'Reveal mutates unlock array' }
    }
    $label = $reveal.Methods | Where-Object Name -EQ 'RefreshLabel'
    $labelCalls = @($label.Body.Instructions | Where-Object { $_.OpCode.Name -in 'call','callvirt' } | ForEach-Object { $_.Operand.FullName })
    if (-not ($labelCalls -match 'LocalizeActionLabel') -or -not ($labelCalls -match 'FixRTL_IfNeeded')) { throw 'Native locale font or RTL route lost' }
    if (-not ($labelCalls -match 'FitLabel')) { throw 'Product label refresh bypasses shared adaptive layout' }
    $fit = $reveal.Methods | Where-Object Name -EQ 'FitLabel'
    if (-not ($fit.Body.Instructions.Operand.FullName -match 'AdaptiveActionLabel::Fit')) { throw 'Shared adaptive layout is not connected' }
    $references = $plugin.MainModule.Types | Where-Object FullName -EQ 'AI2U.SharedUi.NativeUiReferences'
    $languageFont = $references.Methods | Where-Object Name -EQ 'LanguageFont'
    $fontCalls = @($languageFont.Body.Instructions | Where-Object { $_.OpCode.Name -in 'call','callvirt' } | ForEach-Object { $_.Operand.FullName })
    if (-not ($fontCalls -match 'GetTranslatedObjectByTermName') -or $fontCalls -match 'GetTranslation\(') { throw 'Locale asset names must use I2 registered assets without RTL string transformation' }
    $actionLabel = $references.Methods | Where-Object Name -EQ 'LocalizeActionLabel'
    $actionCalls = @($actionLabel.Body.Instructions | Where-Object { $_.OpCode.Name -in 'call','callvirt' } | ForEach-Object { $_.Operand.FullName })
    $directionReads = @($actionLabel.Body.Instructions | Where-Object { $_.OpCode.Name -eq 'ldsfld' } | ForEach-Object { $_.Operand.FullName })
    if (-not ($directionReads -match 'LocalizationManager::IsRight2Left') -or -not ($actionCalls -match 'set_isRightToLeftText')) { throw 'TMP direction does not follow native I2 language state' }
    Write-Output "PASS: compiled native contracts, plugin identity, independent DLL, no native-state writes/persistence calls."
    Write-Output 'PASS: title reveal retains native UpdateUI, changes title/bubble only, no color/array writes.'
    Write-Output 'PASS: compiled shared clipboard mount/skin/content/hover registration.'
    Write-Output 'PASS: public assembly/name/ID/config/localization paths agree; no obsolete Mod name in compiled code.'
    Write-Output 'PASS: provider construction uses shared factory and native catalog; no raw UI lifecycle operations.'
} finally {
    $game.Dispose()
    $plugin.Dispose()
}
if ($NativeAssetsDir) {
    python (Join-Path $PSScriptRoot 'Verify-NativeAssets.py') $NativeAssetsDir
    if ($LASTEXITCODE -ne 0) { throw 'Native scene asset contract check failed.' }
} else {
    Write-Output 'SKIP: optional extracted native asset inspection (pass -NativeAssetsDir).'
}
