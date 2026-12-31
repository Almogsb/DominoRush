using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DominoRush.Core.Save
{
    public sealed class SaveData
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public readonly Dictionary<string, string> values = new Dictionary<string, string>();

        public int GetInt(string key, int fallback = 0)
        {
            string raw;
            int value;
            if (values.TryGetValue(key, out raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return value;
            return fallback;
        }

        public long GetLong(string key, long fallback = 0)
        {
            string raw;
            long value;
            if (values.TryGetValue(key, out raw) && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return value;
            return fallback;
        }

        public bool GetBool(string key, bool fallback = false)
        {
            string raw;
            if (!values.TryGetValue(key, out raw)) return fallback;
            if (raw == "1" || string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (raw == "0" || string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase)) return false;
            return fallback;
        }

        public float GetFloat(string key, float fallback = 0f)
        {
            string raw;
            float value;
            if (values.TryGetValue(key, out raw) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return value;
            return fallback;
        }

        public string GetString(string key, string fallback = null)
        {
            string raw;
            return values.TryGetValue(key, out raw) ? raw : fallback;
        }

        public void SetInt(string key, int value)
        {
            values[key] = value.ToString(CultureInfo.InvariantCulture);
        }

        public void SetLong(string key, long value)
        {
            values[key] = value.ToString(CultureInfo.InvariantCulture);
        }

        public void SetBool(string key, bool value)
        {
            values[key] = value ? "1" : "0";
        }

        public void SetFloat(string key, float value)
        {
            values[key] = value.ToString("R", CultureInfo.InvariantCulture);
        }

        public void SetString(string key, string value)
        {
            values[key] = value ?? string.Empty;
        }

        public SaveData Clone()
        {
            var copy = new SaveData { version = version };
            foreach (var pair in values) copy.values[pair.Key] = pair.Value;
            return copy;
        }
    }

    public static class SaveCodec
    {
        public const string Label = "DominoRushSave";

        public static string Checksum(string payload, int version)
        {
            var text = version.ToString(CultureInfo.InvariantCulture) + "|" + payload;
            return DominoRush.Features.Tumble.TumbleRunService.Fnv1aHex(text);
        }

        public static string Encode(SaveData data)
        {
            var keys = new List<string>(data.values.Keys);
            keys.Sort(StringComparer.Ordinal);
            var payload = new StringBuilder();
            foreach (var key in keys)
            {
                payload.Append(Sanitize(key)).Append('=').Append(Sanitize(data.values[key])).Append('\n');
            }

            var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.ToString()));
            var checksum = Checksum(base64, data.version);
            return "{\"label\":\"" + Label + "\",\"version\":" + data.version.ToString(CultureInfo.InvariantCulture) +
                   ",\"checksum\":\"" + checksum + "\",\"payload\":\"" + base64 + "\"}";
        }

        public static bool TryDecode(string text, out SaveData data, out string error)
        {
            data = null;
            error = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                error = "empty save";
                return false;
            }

            var version = ReadInt(text, "version");
            var checksum = ReadString(text, "checksum");
            var payload = ReadString(text, "payload");
            if (version < 0 || checksum == null || payload == null)
            {
                error = "save envelope is incomplete";
                return false;
            }

            if (Checksum(payload, version) != checksum)
            {
                error = "save checksum mismatch";
                return false;
            }

            if (version > SaveData.CurrentVersion)
            {
                error = "save version " + version + " is newer than supported " + SaveData.CurrentVersion;
                return false;
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(payload);
            }
            catch (FormatException)
            {
                error = "save payload is not valid base64";
                return false;
            }

            var decoded = Encoding.UTF8.GetString(bytes);
            var result = new SaveData { version = version };
            var lines = decoded.Split('\n');
            foreach (var line in lines)
            {
                if (line.Length == 0) continue;
                var split = line.IndexOf('=');
                if (split <= 0) continue;
                result.values[line.Substring(0, split)] = line.Substring(split + 1);
            }

            data = result;
            return true;
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var builder = new StringBuilder(value.Length);
            foreach (var ch in value)
            {
                if (ch == '\n' || ch == '\r' || ch == '=') continue;
                builder.Append(ch);
            }

            return builder.ToString();
        }

        private static int ReadInt(string text, string key)
        {
            var marker = "\"" + key + "\":";
            var index = text.IndexOf(marker, StringComparison.Ordinal);
            if (index < 0) return -1;
            index += marker.Length;
            var end = index;
            while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '-')) end++;
            int value;
            return int.TryParse(text.Substring(index, end - index), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : -1;
        }

        private static string ReadString(string text, string key)
        {
            var marker = "\"" + key + "\":\"";
            var index = text.IndexOf(marker, StringComparison.Ordinal);
            if (index < 0) return null;
            index += marker.Length;
            var end = text.IndexOf('"', index);
            if (end < 0) return null;
            return text.Substring(index, end - index);
        }
    }
}
