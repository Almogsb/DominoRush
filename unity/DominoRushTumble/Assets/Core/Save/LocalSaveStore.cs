using System;
using System.IO;
using System.Text;
using System.Threading;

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
        public string BackupPath => FilePath + ".bak";
        private string saveBlock; // why the file on disk must not be overwritten

        public LocalSaveStore(string directoryPath, string fileName = "profile.json")
        {
            if (string.IsNullOrEmpty(directoryPath)) throw new ArgumentException("directoryPath is required");
            DirectoryPath = directoryPath;
            FilePath = Path.Combine(directoryPath, string.IsNullOrEmpty(fileName) ? "profile.json" : fileName);
        }

        public SaveLoadResult Load()
        {
            var result = new SaveLoadResult { path = FilePath };
            saveBlock = null;
            if (!File.Exists(FilePath))
            {
                // Some phones swap the files in two steps; a kill between them leaves only the previous save.
                SaveData previous;
                if (TryLoadBackup(out previous))
                {
                    result.data = previous;
                    result.warning = "The save file was missing; the previous save was restored.";
                    return result;
                }

                result.data = new SaveData();
                result.fresh = true;
                return result;
            }

            string text;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    text = File.ReadAllText(FilePath, Encoding.UTF8);
                    break;
                }
                catch (Exception) when (attempt < 3)
                {
                    Thread.Sleep(100); // antivirus and backup tools hold the file only briefly
                }
                catch (Exception error)
                {
                    saveBlock = "The saved game could not be read, so it will not be overwritten. Restart the game to try again.";
                    result.data = new SaveData();
                    result.fresh = true;
                    result.corrupt = true;
                    result.warning = "Could not read save: " + error.Message + ". " + saveBlock;
                    return result;
                }
            }

            SaveData decoded;
            string error2;
            if (SaveCodec.TryDecode(text, out decoded, out error2))
            {
                result.data = decoded;
                result.fresh = false;
                return result;
            }

            if (error2.StartsWith("save version ", StringComparison.Ordinal) && error2.Contains("newer"))
            {
                // Left in place, so it loads again once the game is updated.
                saveBlock = "This saved game is from a newer version, so it will not be overwritten. Update the game to continue it.";
            }
            else
            {
                Quarantine(".corrupt");
                if (TryLoadBackup(out decoded))
                {
                    result.data = decoded;
                    result.corrupt = true;
                    result.warning = "Save file was rejected (" + error2 + "); the previous save was restored.";
                    return result;
                }
            }

            result.data = new SaveData();
            result.fresh = true;
            result.corrupt = true;
            result.warning = "Save file was rejected (" + error2 + "); a fresh profile was started." + (saveBlock == null ? string.Empty : " " + saveBlock);
            return result;
        }

        public void Save(SaveData data)
        {
            if (data == null) throw new ArgumentNullException("data");
            if (saveBlock != null && File.Exists(FilePath)) throw new InvalidOperationException(saveBlock);

            if (!Directory.Exists(DirectoryPath)) Directory.CreateDirectory(DirectoryPath);
            var text = SaveCodec.Encode(data);
            var tempPath = FilePath + ".tmp";
            File.WriteAllText(tempPath, text, new UTF8Encoding(false));
            // Replace keeps the previous save beside the new one; Load falls back to it if a kill interrupts the swap.
            if (File.Exists(FilePath)) File.Replace(tempPath, FilePath, BackupPath);
            else File.Move(tempPath, FilePath);
        }

        private bool TryLoadBackup(out SaveData data)
        {
            data = null;
            try
            {
                string error;
                return File.Exists(BackupPath) && SaveCodec.TryDecode(File.ReadAllText(BackupPath, Encoding.UTF8), out data, out error);
            }
            catch (Exception)
            {
                return false;
            }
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
