using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal static class AppSettings
{
    internal static string ConfigPath
    {
        get { return Path.Combine(AppDirectory, "KeyMacro.ini"); }
    }

    private static string lastScriptName = "";

    internal static string LastScriptName
    {
        get { return lastScriptName ?? ""; }
        set { lastScriptName = value ?? ""; }
    }

    // 运行参数，与热键共用同一个 ini；SpeedTenths=10 就是 1.0 倍速。
    internal static int Loops = 1;
    internal static int SpeedTenths = 10;
    internal static int CountdownSeconds = 0;
    internal static int LoopDelayMs = 0;
    internal static int MaxMinutes = 0;
    internal static int LockWindow = 0;
    internal static int RecordMoves = 1;

    // 逐行读 ini；未知键忽略，所以旧版配置（只有热键）照样能用。
    // 缺键时保留当前值（首次加载时就是上面声明的默认值），所以重复加载不会把参数抹回默认。
    private static void ApplyLine(string key, string value, ref HotkeyCombo record, ref HotkeyCombo stop,
        ref HotkeyCombo play, ref HotkeyCombo panic)
    {
        if (string.Equals(key, "Record", StringComparison.OrdinalIgnoreCase))
            record = HotkeyCombo.Parse(value, record);
        else if (string.Equals(key, "Stop", StringComparison.OrdinalIgnoreCase))
            stop = HotkeyCombo.Parse(value, stop);
        else if (string.Equals(key, "Play", StringComparison.OrdinalIgnoreCase))
            play = HotkeyCombo.Parse(value, play);
        else if (string.Equals(key, "Panic", StringComparison.OrdinalIgnoreCase))
            panic = HotkeyCombo.Parse(value, panic);
        else if (string.Equals(key, "LastScript", StringComparison.OrdinalIgnoreCase))
            lastScriptName = value;
        else if (string.Equals(key, "Loops", StringComparison.OrdinalIgnoreCase))
            Loops = ParseInt(value, Loops, 0, 9999);
        else if (string.Equals(key, "SpeedTenths", StringComparison.OrdinalIgnoreCase))
            SpeedTenths = ParseInt(value, SpeedTenths, 5, 50);
        else if (string.Equals(key, "CountdownSeconds", StringComparison.OrdinalIgnoreCase))
            CountdownSeconds = ParseInt(value, CountdownSeconds, 0, 60);
        else if (string.Equals(key, "LoopDelayMs", StringComparison.OrdinalIgnoreCase))
            LoopDelayMs = ParseInt(value, LoopDelayMs, 0, 3600000);
        else if (string.Equals(key, "MaxMinutes", StringComparison.OrdinalIgnoreCase))
            MaxMinutes = ParseInt(value, MaxMinutes, 0, 14400);
        else if (string.Equals(key, "LockWindow", StringComparison.OrdinalIgnoreCase))
            LockWindow = ParseInt(value, LockWindow, 0, 1);
        else if (string.Equals(key, "RecordMoves", StringComparison.OrdinalIgnoreCase))
            RecordMoves = ParseInt(value, RecordMoves, 0, 1);
    }

    private static int ParseInt(string value, int fallback, int min, int max)
    {
        int parsed;
        if (!int.TryParse((value ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            return fallback;
        if (parsed < min) parsed = min;
        if (parsed > max) parsed = max;
        return parsed;
    }

    internal static void LoadHotkeys(
        out HotkeyCombo record, out HotkeyCombo stop, out HotkeyCombo play, out HotkeyCombo panic)
    {
        record = new HotkeyCombo(HotkeyCombo.ModControl, 0x75); // Ctrl+F6
        stop = new HotkeyCombo(HotkeyCombo.ModControl, 0x76);   // Ctrl+F7
        play = new HotkeyCombo(HotkeyCombo.ModControl, 0x77);   // Ctrl+F8
        panic = new HotkeyCombo(HotkeyCombo.ModControl, 0x78);  // Ctrl+F9
        string path = ConfigPath;
        if (!File.Exists(path)) return;
        try
        {
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                ApplyLine(key, value, ref record, ref stop, ref play, ref panic);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void SaveHotkeys(HotkeyCombo record, HotkeyCombo stop, HotkeyCombo play, HotkeyCombo panic)
    {
        string text =
            "# KeyMacro hotkeys\r\n" +
            "Record=" + record.ToDisplay() + "\r\n" +
            "Stop=" + stop.ToDisplay() + "\r\n" +
            "Play=" + play.ToDisplay() + "\r\n" +
            "Panic=" + panic.ToDisplay() + "\r\n" +
            "LastScript=" + (lastScriptName ?? "") + "\r\n" +
            "# 运行参数\r\n" +
            "Loops=" + Loops.ToString(CultureInfo.InvariantCulture) + "\r\n" +
            "SpeedTenths=" + SpeedTenths.ToString(CultureInfo.InvariantCulture) + "\r\n" +
            "CountdownSeconds=" + CountdownSeconds.ToString(CultureInfo.InvariantCulture) + "\r\n" +
            "LoopDelayMs=" + LoopDelayMs.ToString(CultureInfo.InvariantCulture) + "\r\n" +
            "MaxMinutes=" + MaxMinutes.ToString(CultureInfo.InvariantCulture) + "\r\n" +
            "LockWindow=" + LockWindow.ToString(CultureInfo.InvariantCulture) + "\r\n" +
            "RecordMoves=" + RecordMoves.ToString(CultureInfo.InvariantCulture) + "\r\n";
        File.WriteAllText(ConfigPath, text, new UTF8Encoding(false));
    }

    internal static void SaveLastScript(string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            name = Path.GetFileNameWithoutExtension(name);
        lastScriptName = name;
        try
        {
            HotkeyCombo record, stop, play, panic;
            LoadHotkeys(out record, out stop, out play, out panic);
            lastScriptName = name; // 读盘会把 LastScript 改回旧值
            SaveHotkeys(record, stop, play, panic);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static string AppDirectory
    {
        get
        {
            string dir = null;
            try { dir = Path.GetDirectoryName(Application.ExecutablePath); }
            catch (ArgumentException) { }
            if (string.IsNullOrEmpty(dir))
                dir = AppDomain.CurrentDomain.BaseDirectory;
            return dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    internal static string ScriptsDirectory
    {
        get { return Path.Combine(AppDirectory, "scripts"); }
    }

    internal static void EnsureScriptsDirectory()
    {
        string dir = ScriptsDirectory;
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
    }

    internal static string[] ListScriptFiles()
    {
        EnsureScriptsDirectory();
        string[] files = Directory.GetFiles(ScriptsDirectory, "*.json");
        // 保存用的 .tmp 与旧版 .bak 不是脚本（Windows 通配符对长后缀有历史怪癖，这里再按扩展名筛一道）
        List<string> kept = new List<string>(files.Length);
        for (int i = 0; i < files.Length; i++)
        {
            if (string.Equals(Path.GetExtension(files[i]), ".json", StringComparison.OrdinalIgnoreCase))
                kept.Add(files[i]);
        }
        files = kept.ToArray();
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        return files;
    }

    internal static string ScriptPath(string name)
    {
        if (string.IsNullOrEmpty(name)) name = "untitled";
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            name = Path.GetFileNameWithoutExtension(name);
        foreach (char c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return Path.Combine(ScriptsDirectory, name + ".json");
    }
}
