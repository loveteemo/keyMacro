using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal enum AppState
{
    Idle,
    Recording,
    Playing
}

internal sealed partial class MainForm : Form
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Recorder recorder = new Recorder();
    private readonly Player player;
    private MacroScript script = new MacroScript();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly Native.HookProc keyboardHookProc;
    private readonly Native.HookProc mouseHookProc;

    private readonly Label status = new Label();
    private readonly TextBox nameBox = new TextBox();
    private readonly ComboBox coordBox = new ComboBox();
    private readonly NumericUpDown loopsBox = new NumericUpDown();
    private readonly NumericUpDown speedBox = new NumericUpDown();
    private readonly ListView stepList = new ListView();
    private readonly ComboBox typeFilterBox = new ComboBox();
    private readonly TextBox searchBox = new TextBox();
    private readonly Label filterCountLabel = new Label();
    private readonly NumericUpDown delayBox = new NumericUpDown();
    private readonly TextBox delayEdit = new TextBox();
    private readonly Label delayHint = new Label();
    private int delayEditIndex = -1;
    private int dragSelectAnchor = -1;
    private readonly Button recordButton = new Button();
    private readonly Button stopButton = new Button();
    private readonly Button playButton = new Button();
    private readonly Button panicButton = new Button();
    private readonly Button editButton = new Button();
    private readonly Button aboutButton = new Button();
    private readonly Label cursorLabel = new Label();
    private Action<int, int> pickHandler;
    private bool pickSwallowUp;
    private bool editingPoint;
    private readonly PickTip pickTip = new PickTip();
    private long pickTipHideAt;
    private Button pickButton;
    private int hookCursorX;
    private int hookCursorY;
    private long lastCursorLabelMs;
    private readonly HotkeyBox recordHotkeyBox = new HotkeyBox();
    private readonly HotkeyBox stopHotkeyBox = new HotkeyBox();
    private readonly HotkeyBox playHotkeyBox = new HotkeyBox();
    private readonly HotkeyBox panicHotkeyBox = new HotkeyBox();
    private readonly ComboBox scriptLibraryBox = new ComboBox();
    private readonly CheckBox recordMoveBox = new CheckBox();
    private readonly TabControl tabs = new TabControl();
    private readonly Panel editorPanel = new Panel();
    private readonly Panel tools = new Panel();
    private readonly Label homeHint = new Label();
    private const int EditorTop = 276;
    private const int CollapsedHeight = 374;
    private const int WindowWidth = 560;
    private readonly Color playStepColor = UiTheme.OkSoft;
    private bool editorExpanded;

    private IntPtr keyboardHook;
    private IntPtr mouseHook;
    private AppState state = AppState.Idle;
    private string currentPath;
    private bool refreshingUi;
    private long lastRecordStatusMs;
    private long playStartedMs;
    private int dragEventIndex = -1;
    private int dragHighlightIndex = -1;
    private int insertLineEventIndex = -1;
    private bool insertAfter;
    private readonly Color dragSourceColor = Color.FromArgb(255, 224, 178);
    private readonly Color dropTargetColor = Color.FromArgb(179, 229, 252);

    private const int HotkeyIdRecord = 1;
    private const int HotkeyIdStop = 2;
    private const int HotkeyIdPlay = 3;
    private const int HotkeyIdPanic = 4;
    private HotkeyCombo hotkeyRecord = new HotkeyCombo(HotkeyCombo.ModControl, 0x75); // Ctrl+F6
    private HotkeyCombo hotkeyStop = new HotkeyCombo(HotkeyCombo.ModControl, 0x76);   // Ctrl+F7
    private HotkeyCombo hotkeyPlay = new HotkeyCombo(HotkeyCombo.ModControl, 0x77);   // Ctrl+F8
    private HotkeyCombo hotkeyPanic = new HotkeyCombo(HotkeyCombo.ModControl, 0x78);  // Ctrl+F9
    private bool suspendGlobalHotkeys;

    internal MainForm() : this(null) { }

    internal MainForm(Player customPlayer)
    {
        player = customPlayer ?? new Player();
        Text = "KeyMacro " + Program.Version + " · 按键精灵";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(WindowWidth, CollapsedHeight);
        MinimumSize = Size;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        UiTheme.ApplyForm(this);
        ApplyAppIcon();
        keyboardHookProc = KeyboardHook;
        mouseHookProc = MouseHook;
        AppSettings.LoadHotkeys(out hotkeyRecord, out hotkeyStop, out hotkeyPlay, out hotkeyPanic);
        BuildUi();
        SyncHotkeyBoxesFromSettings();
        UpdateHotkeyFilter();
        SyncUiFromScript();
        UpdateToolbarHotkeyLabels();
        SetEditorExpanded(false);
        BuildWorkspace();
        if (customPlayer == null) AutoLoadStartupScript();
        UpdateStatus();
    }

    private void ApplyAppIcon()
    {
        try
        {
            using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("KeyMacro.app.ico"))
            {
                if (stream != null)
                {
                    Icon = new Icon(stream);
                    return;
                }
            }
        }
        catch (ArgumentException) { }
        catch (FileNotFoundException) { }
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
        if (File.Exists(path))
        {
            try { Icon = new Icon(path); }
            catch (ArgumentException) { }
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (previewOnly) return;
        if (!InstallInputHooks() && Visible)
        {
            MessageBox.Show(this,
                "无法注册键盘钩子：" + new Win32Exception(Marshal.GetLastWin32Error()).Message,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        if (mouseHook == IntPtr.Zero && Visible)
        {
            MessageBox.Show(this,
                "鼠标钩子注册失败，仅能录制键盘。\r\n" + new Win32Exception(Marshal.GetLastWin32Error()).Message,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        timer.Start();
        RegisterGlobalHotkeys(true);
        RefreshScriptLibrary();
    }

    private bool InstallInputHooks()
    {
        RemoveInputHooks();
        IntPtr module = Native.HookModule();
        keyboardHook = Native.SetWindowsHookEx(Native.WhKeyboardLl, keyboardHookProc, module, 0);
        mouseHook = Native.SetWindowsHookEx(Native.WhMouseLl, mouseHookProc, module, 0);
        if (keyboardHook == IntPtr.Zero)
            keyboardHook = Native.SetWindowsHookEx(Native.WhKeyboardLl, keyboardHookProc, IntPtr.Zero, 0);
        if (mouseHook == IntPtr.Zero)
            mouseHook = Native.SetWindowsHookEx(Native.WhMouseLl, mouseHookProc, IntPtr.Zero, 0);
        return keyboardHook != IntPtr.Zero;
    }

    private void RemoveInputHooks()
    {
        if (keyboardHook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(keyboardHook);
            keyboardHook = IntPtr.Zero;
        }
        if (mouseHook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(mouseHook);
            mouseHook = IntPtr.Zero;
        }
    }

    internal void TriggerHotkeyForTest(int id)
    {
        OnGlobalHotkey(id);
    }

    internal AppState StateForTest { get { return state; } }
    internal MacroScript ScriptForTest { get { return script; } }
    internal Recorder RecorderForTest { get { return recorder; } }
    internal Player PlayerForTest { get { return player; } }

    internal void SetStateForTest(AppState value) { state = value; }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!Enabled) { e.Cancel = true; return; }
        if (state != AppState.Idle) StopAll();
        if (!AllowReplace()) { e.Cancel = true; return; }
        SaveRunOptions();
        timer.Stop();
        player.EmergencyStop();
        UnregisterGlobalHotkeys();
        RemoveInputHooks();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            if (tray.ContextMenuStrip != null) tray.ContextMenuStrip.Dispose();
            if (strip != null) strip.Dispose();
            tray.Dispose();
            hotkeyTips.Dispose();
            pickTip.Dispose();
        }
        base.Dispose(disposing);
    }
}

// 跟随鼠标的取坐标提示：置顶、不抢焦点、鼠标可穿透，不会挡住要点的位置
internal sealed class PickTip : Form
{
    private readonly Label label = new Label();

    internal PickTip()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Opacity = 0.95;
        label.AutoSize = true;
        label.Font = UiTheme.BodyBold;
        label.ForeColor = Color.White;
        label.Padding = new Padding(10, 6, 10, 6);
        label.Location = new Point(0, 0);
        Controls.Add(label);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x80 | 0x20 | 0x08000000; // TOOLWINDOW | TRANSPARENT | NOACTIVATE
            return cp;
        }
    }

    internal void ShowAt(int cursorX, int cursorY, string text, Color back)
    {
        if (label.Text != text) label.Text = text;
        BackColor = back;
        label.BackColor = back;
        Size size = label.PreferredSize;
        Rectangle area = Screen.FromPoint(new Point(cursorX, cursorY)).WorkingArea;
        int x = cursorX + 20, y = cursorY + 22;
        if (x + size.Width > area.Right) x = cursorX - size.Width - 12;
        if (y + size.Height > area.Bottom) y = cursorY - size.Height - 12;
        SetBounds(x, y, size.Width, size.Height);
        if (!Visible) Show();
    }
}
