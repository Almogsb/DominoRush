using System;
using System.IO;
using System.Text;

namespace DominoRush.Core.Save
{
    public sealed class SaveLoadResult
    {
        public SaveData data;
        public bool fresh;
        public bool corrupt;
        public string warning;
        public string path;
    }

    public sealed class LocalSaveStore
    {
        public readonly string DirectoryPath;
        public readonly string FilePath;
        private bool futureVersionSeen;

        public LocalSaveStore(string directoryPath, string fileName = "profile.json")
        {
            if (string.IsNullOrEmpty(directoryPath)) throw new ArgumentException("directoryPath is required");
            DirectoryPath = directoryPath;
            FilePath = Path.Combine(directoryPath, string.IsNullOrEmpty(fileName) ? "profile.json" : fileName);
        }

        public SaveLoadResult Load()
        {
            var result = new SaveLoadResult { path = FilePath };
            if (!File.Exists(FilePath))
            {
                result.data = new SaveData();
                result.fresh = true;
                return result;
            }

            string text;
            try
            {
                text = File.ReadAllText(FilePath, Encoding.UTF8);
            }
            catch (Exception error)
            {
                result.data = new SaveData();
                result.fresh = true;
                result.corrupt = true;
                result.warning = "Could not read save: " + error.Message + ". Starting a fresh profile.";
                return result;
            }

            SaveData decoded;
            string error2;
            if (SaveCodec.TryDecode(text, out decoded, out error2))
            {
                futureVersionSeen = false;
                result.data = decoded;
                result.fresh = false;
                return result;
            }

            if (error2.StartsWith("save version ", StringComparison.Ordinal) && error2.Contains("newer"))
            {
                futureVersionSeen = true;
                Quarantine(".future");
            }
            else
            {
                futureVersionSeen = false;
                Quarantine(".corrupt");
            }

            result.data = new SaveData();
            result.fresh = true;
            result.corrupt = true;
            result.warning = "Save file was rejected (" + error2 + "); a fresh profile was started.";
            return result;
        }

        public void Save(SaveData data)
        {
            if (data == null) throw new ArgumentNullException("data");
            if (futureVersionSeen)
            {
                throw new InvalidOperationException("A newer-version save was found; refusing to overwrite it.");
            }

            if (!Directory.Exists(DirectoryPath)) Directory.CreateDirectory(DirectoryPath);
            var text = SaveCodec.Encode(data);
            var tempPath = FilePath + ".tmp";
            File.WriteAllText(tempPath, text, new UTF8Encoding(false));
            // Replace swaps the files in one step, so a kill mid-save never leaves the player without a profile.
            if (File.Exists(FilePath)) File.Replace(tempPath, FilePath, null);
            else File.Move(tempPath, FilePath);
            futureVersionSeen = false;
        }

        private void Quarantine(string suffix)
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                var target = FilePath + suffix;
                if (File.Exists(target)) File.Delete(target);
                File.Move(FilePath, target);
            }
            catch
            {
            }
        }
    }
}
