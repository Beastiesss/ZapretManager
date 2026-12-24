using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ZapretManager
{
    public sealed class CustomThemePreset
    {
        public string Name { get; set; } = "";
        public string Mode { get; set; } = "Dark";
        public string AccentHex { get; set; } = "";
        public string BgHex { get; set; } = "";
        public int NeuralCount { get; set; } = 38;
        public int NeuralOpacity { get; set; } = 55;
        public int NeuralRadius { get; set; } = 135;
    }

    public static class CustomThemePresetStore
    {
        static readonly object gate = new object();

        public static string DefaultFilePath
        {
            get { return Path.Combine(Zapret.ManagerDataDir, "theme-presets.json"); }
        }

        public static List<CustomThemePreset> Load(string filePath = null)
        {
            string path = string.IsNullOrWhiteSpace(filePath) ? DefaultFilePath : filePath;
            lock (gate)
            {
                if (!File.Exists(path)) return new List<CustomThemePreset>();
                try
                {
                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    List<CustomThemePreset> list = JsonSerializer.Deserialize<List<CustomThemePreset>>(raw);
                    if (list == null) return new List<CustomThemePreset>();
                    List<CustomThemePreset> clean = new List<CustomThemePreset>(list.Count);
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] != null && !string.IsNullOrWhiteSpace(list[i].Name))
                            clean.Add(list[i]);
                    }
                    return clean;
                }
                catch
                {
                    return new List<CustomThemePreset>();
                }
            }
        }

        public static void Save(List<CustomThemePreset> presets, string filePath = null)
        {
            string path = string.IsNullOrWhiteSpace(filePath) ? DefaultFilePath : filePath;
            lock (gate)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    string json = JsonSerializer.Serialize(
                        presets ?? new List<CustomThemePreset>(),
                        new JsonSerializerOptions
                        {
                            WriteIndented = true,
                            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                        });
                    File.WriteAllText(path, json, Encoding.UTF8);
                }
                catch { }
            }
        }

        public static string ColorToHex(Color? color)
        {
            if (!color.HasValue) return "";
            Color c = color.Value;
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static Color? TryParseHex(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return null;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return null;
            try
            {
                int r = Convert.ToInt32(s.Substring(0, 2), 16);
                int g = Convert.ToInt32(s.Substring(2, 2), 16);
                int b = Convert.ToInt32(s.Substring(4, 2), 16);
                return Color.FromArgb(r, g, b);
            }
            catch { return null; }
        }

        static int GetIntSetting(string key, int fallback)
        {
            int v;
            return int.TryParse(Settings.Get(key, ""), out v) ? v : fallback;
        }

        public static CustomThemePreset CaptureCurrent(string name)
        {
            ThemePalette cur = Theme.Current;
            return new CustomThemePreset
            {
                Name = (name ?? "").Trim(),
                Mode = cur.Mode.ToString(),
                AccentHex = ColorToHex(Theme.CustomAccent),
                BgHex = ColorToHex(Theme.CustomBackground),
                NeuralCount = GetIntSetting("NeuralCount", 38),
                NeuralOpacity = GetIntSetting("NeuralOpacity", 55),
                NeuralRadius = GetIntSetting("NeuralRadius", 135)
            };
        }

        public static AppThemeMode ParseMode(string modeName)
        {
            AppThemeMode parsed;
            if (!string.IsNullOrWhiteSpace(modeName) && Enum.TryParse<AppThemeMode>(modeName, true, out parsed))
                return parsed;
            return AppThemeMode.Dark;
        }
    }
}
