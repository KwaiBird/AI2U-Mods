using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AI2U.EndingListInPauseMenu
{
    // An independent, strictly validated Mod file. No native save/config APIs are used.
    internal sealed class RevealSettings
    {
        private readonly string file;
        private readonly Action<string> warn;
        private byte[] previousBytes;
        private bool blocked;
        internal bool ShowLockedTitles { get; private set; }
        internal bool IsReadOnly => blocked;

        internal RevealSettings(string file, Action<string> warn)
        {
            this.file = Path.GetFullPath(file);
            this.warn = warn;
            try
            {
                if (Directory.Exists(this.file)) throw new IOException("Settings path is a directory.");
                if (!File.Exists(this.file)) return;
                var bytes = File.ReadAllBytes(this.file);
                var text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
                var json = JObject.Parse(text, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (json.Properties().Count() != 2 || json["schemaVersion"]?.Type != JTokenType.Integer ||
                    (int)json["schemaVersion"] != 1 || json["showLockedTitles"]?.Type != JTokenType.Boolean)
                    throw new InvalidDataException("Unsupported settings schema or value type.");
                ShowLockedTitles = (bool)json["showLockedTitles"];
                previousBytes = bytes;
            }
            catch (Exception error)
            {
                blocked = true;
                warn?.Invoke("Ending List in Pause Menu settings could not be read; using hidden titles and preserving the file. " + error);
            }
        }

        internal bool TrySave(bool value)
        {
            if (blocked)
            {
                warn?.Invoke("Ending List in Pause Menu settings are read-only after a load/conflict error. Repair the Mod file and restart.");
                return false;
            }
            string temporary = null;
            try
            {
                bool exists = File.Exists(file);
                CheckUnchanged();
                var bytes = new UTF8Encoding(false).GetBytes(new JObject
                {
                    ["schemaVersion"] = 1,
                    ["showLockedTitles"] = value
                }.ToString(Formatting.Indented) + "\n");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                // Recheck after the temporary write/flush as well, so an edit during that I/O
                // is preserved. This is optimistic conflict detection, not an editor-wide lock.
                CheckUnchanged();
                if (exists) File.Replace(temporary, file, null);
                else File.Move(temporary, file);
                temporary = null;
                previousBytes = bytes;
                ShowLockedTitles = value;
                return true;
            }
            catch (Exception error)
            {
                warn?.Invoke("Ending List in Pause Menu settings save failed; the previous value is retained. " + error);
                return false;
            }
            finally
            {
                if (temporary != null)
                {
                    try { File.Delete(temporary); }
                    catch (Exception error) { warn?.Invoke("Ending List in Pause Menu could not remove its temporary settings file: " + error.Message); }
                }
            }
        }

        private void CheckUnchanged()
        {
            bool exists = File.Exists(file);
            if ((previousBytes == null && exists) || (previousBytes != null &&
                (!exists || !previousBytes.SequenceEqual(File.ReadAllBytes(file)))))
            {
                blocked = true;
                throw new IOException("Settings changed externally; refusing to overwrite them.");
            }
        }
    }
}
