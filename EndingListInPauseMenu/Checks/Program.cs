using AI2U.EndingListInPauseMenu;

try
{
    if (args.SequenceEqual(new[] { "--self-test-exception" }))
        throw new InvalidOperationException("AI2U.EndingListInPauseMenu.OfflineChecks intentional managed failure.");
    if (args.Length != 1) throw new ArgumentException("Pass the source localization directory.");
    int checks = 0;
    void Check(bool valid, string detail)
    {
        if (!valid) throw new InvalidOperationException(detail);
        checks++;
    }
    var directory = Path.Combine(Path.GetTempPath(), "ai2u-endinglistinpausemenu-settings-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory);
    var path = Path.Combine(directory, "BepInEx", "config", "ai2u.endinglistinpausemenu.json");
    var save = Path.Combine(directory, "original-save-sentinel.dat");
    File.WriteAllBytes(save, new byte[] { 0, 4, 9, 17, 255 });
    var saveBefore = File.ReadAllBytes(save);
    var logs = new List<string>();
    var settings = new RevealSettings(path, logs.Add);
    Check(!settings.ShowLockedTitles && !settings.IsReadOnly, "Missing settings use hidden titles.");
    Check(!File.Exists(path), "Loading defaults does not write files.");
    Check(settings.TrySave(true) && settings.ShowLockedTitles, "First toggle is saved.");
    Check(new RevealSettings(path, logs.Add).ShowLockedTitles, "Enabled state survives restart.");
    Check(settings.TrySave(false), "Disable replaces settings atomically.");
    Check(!new RevealSettings(path, logs.Add).ShowLockedTitles, "Disabled state survives restart.");
    foreach (var broken in new[] { "{", "null", "[]", "{\"schemaVersion\":1,\"showLockedTitles\":\"true\"}",
        "{\"schemaVersion\":2,\"showLockedTitles\":true}", "{\"schemaVersion\":1,\"showLockedTitles\":true,\"unknown\":4}",
        "{\"schemaVersion\":1,\"showLockedTitles\":true,\"showLockedTitles\":false}" })
    {
        File.WriteAllText(path, broken);
        var bad = new RevealSettings(path, logs.Add);
        Check(!bad.ShowLockedTitles && bad.IsReadOnly, "Bad input uses safe defaults.");
        Check(!bad.TrySave(true) && File.ReadAllText(path) == broken, "Bad input is never overwritten.");
    }
    File.WriteAllText(path, "{\"schemaVersion\":1,\"showLockedTitles\":false}");
    settings = new RevealSettings(path, logs.Add);
    using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        var unreadable = new RevealSettings(path, logs.Add);
        Check(unreadable.IsReadOnly && !unreadable.TrySave(true), "Read failure blocks writes.");
        Check(!settings.TrySave(true) && !settings.ShowLockedTitles, "Save failure retains live value.");
    }
    Check(!new RevealSettings(path, logs.Add).ShowLockedTitles, "Save failure retains disk value.");
    Check(settings.TrySave(true), "Transient I/O failure can be retried.");
    File.WriteAllText(path, "{\"schemaVersion\":1,\"showLockedTitles\":false}");
    var external = File.ReadAllBytes(path);
    Check(!settings.TrySave(false) && settings.ShowLockedTitles, "External edits retain last live state.");
    Check(File.ReadAllBytes(path).SequenceEqual(external), "External edits are preserved.");
    Check(!Directory.GetFiles(Path.GetDirectoryName(path), "*.tmp").Any(), "No settings temp files leaked.");
    Check(File.ReadAllBytes(save).SequenceEqual(saveBefore), "Settings did not touch save sentinel.");
    Check(logs.Count > 0, "Failures produce diagnostics.");
    var directoryAsFile = new RevealSettings(directory, logs.Add);
    Check(directoryAsFile.IsReadOnly && !directoryAsFile.TrySave(true), "A directory is not a settings file.");
    var parentFile = Path.Combine(directory, "parent-is-a-file");
    File.WriteAllText(parentFile, "preserve parent");
    var badParent = new RevealSettings(Path.Combine(parentFile, "settings.json"), logs.Add);
    Check(!badParent.TrySave(true) && !badParent.ShowLockedTitles && File.ReadAllText(parentFile) == "preserve parent", "Invalid parent is preserved after save failure.");
    var absent = Path.Combine(directory, "external-settings.json");
    var initiallyMissing = new RevealSettings(absent, logs.Add);
    File.WriteAllText(absent, "external data");
    Check(!initiallyMissing.TrySave(true) && File.ReadAllText(absent) == "external data", "New external file is preserved.");
    var text = new PauseText(args[0]);
    foreach (var language in PauseText.Languages)
        foreach (var key in PauseText.RequiredKeys)
            Check(!string.IsNullOrWhiteSpace(text.Get(language, key)), "All languages have all labels.");
    Check(text.Get("ja-JP", "show_locked_titles") == text.Get("ja", "show_locked_titles"), "Japanese locale.");
    Check(text.Get("fr-FR", "hide_locked_titles") == text.Get("fr", "hide_locked_titles"), "French locale.");
    Check(text.Get("unknown", "settings_save_failed") == text.Get("en-US", "settings_save_failed"), "Unknown locale fallback.");
    Check(text.Get(null, "show_locked_titles") == text.Get("en-US", "show_locked_titles"), "Unset locale fallback.");
    Check(text.Get("ar-SA", "show_locked_titles").Any(c => c >= '\u0600' && c <= '\u06ff'), "Arabic included.");
    bool missing = false;
    try { _ = new PauseText(directory); } catch (FileNotFoundException) { missing = true; }
    Check(missing, "Incomplete packages fail explicitly.");
    var invalidText = Path.Combine(directory, "invalid-localization");
    Directory.CreateDirectory(invalidText);
    foreach (var source in Directory.GetFiles(args[0], "*.json")) File.Copy(source, Path.Combine(invalidText, Path.GetFileName(source)));
    foreach (var invalid in new[] {
        "{\"show_locked_titles\":\"a\",\"hide_locked_titles\":\"b\",\"settings_save_failed\":\" \"}",
        "{\"show_locked_titles\":1,\"hide_locked_titles\":\"b\",\"settings_save_failed\":\"c\"}",
        "{\"show_locked_titles\":\"a\",\"hide_locked_titles\":\"b\",\"settings_save_failed\":\"c\",\"extra\":\"d\"}",
        "{\"show_locked_titles\":\"a\",\"show_locked_titles\":\"d\",\"hide_locked_titles\":\"b\",\"settings_save_failed\":\"c\"}" })
    {
        File.WriteAllText(Path.Combine(invalidText, "ja.json"), invalid);
        bool rejected = false;
        try { _ = new PauseText(invalidText); }
        catch (Exception) { rejected = true; }
        Check(rejected, "Invalid translation cannot silently pass validation.");
    }
    Console.WriteLine($"PASS: {checks} pure-managed settings/localization checks. Fixture retained: {directory}");
    return 0;
}
catch (Exception error) { Console.Error.WriteLine(error.ToString()); return 1; }
