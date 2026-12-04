using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace AI2U.EndingListInPauseMenu
{
    // Only Mod-authored button text is distributed. Native ending names stay in the game.
    internal sealed class PauseText
    {
        internal static readonly string[] Languages = { "zh-CN", "en-US", "es-US", "ja", "de-DE", "ru", "ar-SA", "pl", "fr" };
        internal static readonly string[] RequiredKeys = { "show_locked_titles", "hide_locked_titles", "settings_save_failed" };
        private readonly Dictionary<string, Dictionary<string, string>> catalogs = new Dictionary<string, Dictionary<string, string>>();

        internal PauseText(string directory)
        {
            foreach (var language in Languages)
            {
                var json = JObject.Parse(File.ReadAllText(Path.Combine(directory, language + ".json")),
                    new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (json.Properties().Count() != RequiredKeys.Length)
                    throw new InvalidDataException("Unexpected localization keys: " + language);
                var values = new Dictionary<string, string>();
                foreach (var key in RequiredKeys)
                {
                    if (json[key]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)json[key]))
                        throw new InvalidDataException("Missing localization: " + language + "/" + key);
                    values.Add(key, (string)json[key]);
                }
                catalogs.Add(language, values);
            }
        }

        internal static string Normalize(string language)
        {
            switch ((language ?? "en").Replace('_', '-').Split('-')[0].ToLowerInvariant())
            {
                case "zh": return "zh-CN";
                case "es": return "es-US";
                case "ja": return "ja";
                case "de": return "de-DE";
                case "ru": return "ru";
                case "ar": return "ar-SA";
                case "pl": return "pl";
                case "fr": return "fr";
                default: return "en-US";
            }
        }

        internal string Get(string language, string key) => catalogs[Normalize(language)][key];
    }
}
