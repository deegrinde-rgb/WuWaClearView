using System.IO;
using System.Text;

namespace WuWaClearViewStudio.Services;

/// <summary>
/// 保留原始注释、空行与节顺序的无损 INI 读写服务。
/// 兼容 WuWaClearView.ini、ReShade.ini、ReShadePreset.ini、Engine.ini。
/// </summary>
public static class IniFileService
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    public static string ReadValue(string path, string section, string key, string fallback = "")
    {
        if (!File.Exists(path)) return fallback;
        string? currentSection = null;
        foreach (var rawLine in File.ReadAllLines(path, Encoding.UTF8))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#'))
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                currentSection = line.Substring(1, line.Length - 2).Trim();
                continue;
            }
            if (!string.Equals(currentSection, section, StringComparison.OrdinalIgnoreCase))
                continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var k = line.Substring(0, eq).Trim();
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
            {
                return line.Substring(eq + 1).Trim();
            }
        }
        return fallback;
    }

    public static bool ReadBool(string path, string section, string key, bool fallback)
    {
        var raw = ReadValue(path, section, key, "");
        if (string.IsNullOrEmpty(raw)) return fallback;
        return raw == "1" || raw.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    public static int ReadInt(string path, string section, string key, int fallback)
    {
        var raw = ReadValue(path, section, key, "");
        return int.TryParse(raw, out int parsed) ? parsed : fallback;
    }

    public static double ReadDouble(string path, string section, string key, double fallback)
    {
        var raw = ReadValue(path, section, key, "");
        return double.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double parsed)
            ? parsed
            : fallback;
    }

    public static void WriteValue(string path, string section, string key, string value)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var lines = File.Exists(path)
            ? new List<string>(File.ReadAllLines(path, Encoding.UTF8))
            : new List<string>();

        int sectionStart = -1;
        int sectionEnd = lines.Count;
        string? currentSection = null;

        for (int i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                if (sectionStart >= 0)
                {
                    sectionEnd = i;
                    break;
                }
                currentSection = trimmed.Substring(1, trimmed.Length - 2).Trim();
                if (string.Equals(currentSection, section, StringComparison.OrdinalIgnoreCase))
                {
                    sectionStart = i;
                }
            }
        }

        if (sectionStart < 0)
        {
            if (lines.Count > 0 && !string.IsNullOrWhiteSpace(lines[^1]))
                lines.Add("");
            lines.Add($"[{section}]");
            lines.Add($"{key}={value}");
        }
        else
        {
            bool replaced = false;
            for (int i = sectionStart + 1; i < sectionEnd; i++)
            {
                var trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith(';') || trimmed.StartsWith('#'))
                    continue;
                int eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;
                var k = trimmed.Substring(0, eq).Trim();
                if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = $"{key}={value}";
                    replaced = true;
                    break;
                }
            }
            if (!replaced)
            {
                int insertAt = sectionEnd;
                while (insertAt > sectionStart + 1 && string.IsNullOrWhiteSpace(lines[insertAt - 1]))
                    insertAt--;
                lines.Insert(insertAt, $"{key}={value}");
            }
        }

        File.WriteAllLines(path, lines, Utf8NoBom);
    }

    public static void RemoveKey(string path, string section, string key)
    {
        if (!File.Exists(path)) return;
        var lines = new List<string>(File.ReadAllLines(path, Encoding.UTF8));
        string? currentSection = null;
        bool changed = false;
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                currentSection = null;
                continue;
            }
        }
        // 正向扫描删除指定节下的键
        currentSection = null;
        var kept = new List<string>(lines.Count);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                currentSection = trimmed.Substring(1, trimmed.Length - 2).Trim();
                kept.Add(line);
                continue;
            }
            if (string.Equals(currentSection, section, StringComparison.OrdinalIgnoreCase))
            {
                int eq = trimmed.IndexOf('=');
                if (eq > 0 && string.Equals(trimmed.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
                {
                    changed = true;
                    continue;
                }
            }
            kept.Add(line);
        }
        if (changed) File.WriteAllLines(path, kept, Utf8NoBom);
    }
}
