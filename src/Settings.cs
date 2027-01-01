using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Companian
{
    /// <summary>Simple key=value settings stored in %APPDATA%\Companian\settings.ini, with DPAPI secret helpers.</summary>
    internal sealed class Settings
    {
        private const string DpapiPrefix = "dpapi:";
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Companian.Settings.v1");

        private readonly Dictionary<string, string> values =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Companian"); }
        }

        private static string FilePath
        {
            get { return Path.Combine(Dir, "settings.ini"); }
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) s.values[line.Substring(0, i).Trim()] = line.Substring(i + 1);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, string> kv in values)
                    sb.Append(kv.Key).Append('=').Append(kv.Value.Replace("\r", " ").Replace("\n", " ")).Append("\r\n");
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public string Get(string key, string def)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : def;
        }

        public string GetRaw(string key)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : null;
        }

        public string GetSecret(string key, string def)
        {
            string raw = Get(key, null);
            if (string.IsNullOrEmpty(raw)) return def;
            if (!raw.StartsWith(DpapiPrefix, StringComparison.Ordinal)) return raw;
            try
            {
                byte[] encrypted = Convert.FromBase64String(raw.Substring(DpapiPrefix.Length));
                byte[] plain = UnprotectBytes(encrypted);
                return Encoding.UTF8.GetString(plain);
            }
            catch (FormatException) { return def; }
            catch (CryptographicException) { return def; }
        }

        public void SetSecret(string key, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                values[key] = "";
                return;
            }
            byte[] plain = Encoding.UTF8.GetBytes(value);
            byte[] encrypted = ProtectBytes(plain);
            values[key] = DpapiPrefix + Convert.ToBase64String(encrypted);
        }

        public static byte[] ProtectBytes(byte[] data)
        {
            return ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
        }

        public static byte[] UnprotectBytes(byte[] data)
        {
            return ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);
        }

        public int GetInt(string key, int def)
        {
            int v;
            return int.TryParse(Get(key, null), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        public bool GetBool(string key, bool def)
        {
            string v = Get(key, null);
            return v == null ? def : v == "1";
        }

        public void Set(string key, string value)
        {
            values[key] = value ?? "";
        }

        public void Set(string key, int value)
        {
            values[key] = value.ToString(CultureInfo.InvariantCulture);
        }

        public void Set(string key, decimal value)
        {
            values[key] = ((int)value).ToString(CultureInfo.InvariantCulture);
        }

        public void Set(string key, bool value)
        {
            values[key] = value ? "1" : "0";
        }
    }
}
