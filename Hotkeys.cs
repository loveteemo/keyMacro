using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal sealed class HotkeyCombo
{
    internal const uint ModAlt = 0x0001;
    internal const uint ModControl = 0x0002;
    internal const uint ModShift = 0x0004;
    internal const uint ModWin = 0x0008;
    internal const uint ModNoRepeat = 0x4000;

    internal uint Modifiers;
    internal int VirtualKey = 0x75;

    internal HotkeyCombo() { }

    internal HotkeyCombo(uint modifiers, int virtualKey)
    {
        Modifiers = modifiers;
        VirtualKey = virtualKey;
    }

    internal HotkeyCombo Clone()
    {
        return new HotkeyCombo(Modifiers, VirtualKey);
    }

    internal uint RegisterModifiers
    {
        get { return (Modifiers & (ModAlt | ModControl | ModShift | ModWin)) | ModNoRepeat; }
    }

    internal string ToDisplay()
    {
        StringBuilder sb = new StringBuilder();
        if ((Modifiers & ModControl) != 0) sb.Append("Ctrl+");
        if ((Modifiers & ModAlt) != 0) sb.Append("Alt+");
        if ((Modifiers & ModShift) != 0) sb.Append("Shift+");
        if ((Modifiers & ModWin) != 0) sb.Append("Win+");
        sb.Append(KeyName(VirtualKey));
        return sb.ToString();
    }

    internal bool SameAs(HotkeyCombo other)
    {
        if (other == null) return false;
        return VirtualKey == other.VirtualKey &&
            (Modifiers & (ModAlt | ModControl | ModShift | ModWin)) ==
            (other.Modifiers & (ModAlt | ModControl | ModShift | ModWin));
    }

    internal bool MatchesPhysical(int vk)
    {
        if (vk != VirtualKey) return false;
        bool needCtrl = (Modifiers & ModControl) != 0;
        bool needAlt = (Modifiers & ModAlt) != 0;
        bool needShift = (Modifiers & ModShift) != 0;
        bool needWin = (Modifiers & ModWin) != 0;
        bool ctrl = IsDown(0x11) || IsDown(0xA2) || IsDown(0xA3);
        bool alt = IsDown(0x12) || IsDown(0xA4) || IsDown(0xA5);
        bool shift = IsDown(0x10) || IsDown(0xA0) || IsDown(0xA1);
        bool win = IsDown(0x5B) || IsDown(0x5C);
        return ctrl == needCtrl && alt == needAlt && shift == needShift && win == needWin;
    }

    internal static HotkeyCombo Parse(string text, HotkeyCombo fallback)
    {
        HotkeyCombo parsed;
        if (TryParse(text, out parsed)) return parsed;
        return fallback != null ? fallback.Clone() : new HotkeyCombo(0, 0x75);
    }

    internal static bool TryParse(string text, out HotkeyCombo combo)
    {
        combo = null;
        if (string.IsNullOrEmpty(text)) return false;
        string[] parts = text.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        uint mods = 0;
        string keyPart = null;
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i].Trim();
            if (p.Length == 0) continue;
            if (string.Equals(p, "Ctrl", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, "Control", StringComparison.OrdinalIgnoreCase))
                mods |= ModControl;
            else if (string.Equals(p, "Alt", StringComparison.OrdinalIgnoreCase))
                mods |= ModAlt;
            else if (string.Equals(p, "Shift", StringComparison.OrdinalIgnoreCase))
                mods |= ModShift;
            else if (string.Equals(p, "Win", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(p, "Windows", StringComparison.OrdinalIgnoreCase))
                mods |= ModWin;
            else keyPart = p;
        }
        int vk;
        if (!TryParseKey(keyPart, out vk)) return false;
        combo = new HotkeyCombo(mods, vk);
        return true;
    }

    internal static HotkeyCombo FromKeyEvent(KeyEventArgs e)
    {
        Keys k = e.KeyCode;
        if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin)
            return null;
        int vk = (int)k;
        if (!IsSupportedKey(vk)) return null;
        uint mods = 0;
        if (e.Control) mods |= ModControl;
        if (e.Alt) mods |= ModAlt;
        if (e.Shift) mods |= ModShift;
        if (IsDown(0x5B) || IsDown(0x5C)) mods |= ModWin;
        return new HotkeyCombo(mods, vk);
    }

    private static bool IsSupportedKey(int vk)
    {
        if (vk >= 0x30 && vk <= 0x39) return true;
        if (vk >= 0x41 && vk <= 0x5A) return true;
        if (vk >= 0x70 && vk <= 0x87) return true; // F1-F24
        return false;
    }

    private static bool TryParseKey(string key, out int vk)
    {
        vk = 0;
        if (string.IsNullOrEmpty(key)) return false;
        if (key.Length == 1)
        {
            char c = char.ToUpperInvariant(key[0]);
            if (c >= 'A' && c <= 'Z') { vk = c; return true; }
            if (c >= '0' && c <= '9') { vk = c; return true; }
        }
        if (key.Length >= 2 && (key[0] == 'F' || key[0] == 'f'))
        {
            int n;
            if (int.TryParse(key.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) &&
                n >= 1 && n <= 24)
            {
                vk = 0x70 + (n - 1);
                return true;
            }
        }
        return false;
    }

    private static string KeyName(int vk)
    {
        if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
        if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
        return "VK_" + vk.ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsDown(int vk)
    {
        return (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
    }
}

internal sealed class HotkeyBox : TextBox
{
    internal event EventHandler ComboChanged;
    internal event EventHandler RecordingChanged;

    internal bool Recording { get; private set; }
    private string textOnFocus;
    private HotkeyCombo combo = new HotkeyCombo(0, 0x75);

    internal HotkeyCombo Combo
    {
        get { return combo.Clone(); }
        set
        {
            combo = value != null ? value.Clone() : new HotkeyCombo(0, 0x75);
            Text = combo.ToDisplay();
        }
    }

    internal HotkeyBox()
    {
        ReadOnly = true;
        BorderStyle = BorderStyle.FixedSingle;
        TextAlign = HorizontalAlignment.Center;
        Cursor = Cursors.Hand;
        BackColor = UiTheme.InputBg;
        ForeColor = UiTheme.Fg;
        Font = UiTheme.Body;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Recording = true;
        textOnFocus = Text;
        BackColor = UiTheme.AccentSoft;
        ForeColor = UiTheme.Accent;
        SelectAll();
        if (RecordingChanged != null) RecordingChanged(this, EventArgs.Empty);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        EndRecording();
    }

    internal void EndRecording()
    {
        if (!Recording) return;
        Recording = false;
        BackColor = UiTheme.InputBg;
        ForeColor = UiTheme.Fg;
        if (Text != textOnFocus && ComboChanged != null) ComboChanged(this, EventArgs.Empty);
        if (RecordingChanged != null) RecordingChanged(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        e.SuppressKeyPress = true;
        HotkeyCombo captured = HotkeyCombo.FromKeyEvent(e);
        if (captured == null) return;
        combo = captured;
        Text = combo.ToDisplay();
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        e.Handled = true;
    }
}
