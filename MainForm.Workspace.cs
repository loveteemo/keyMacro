using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal sealed partial class MainForm
{
    private readonly Dictionary<int, ListViewItem> rows = new Dictionary<int, ListViewItem>();
    private ListViewItem highlighted;
    private readonly NumericUpDown countdown = Number(60);
    private readonly NumericUpDown loopDelay = Number(3600000);
    private readonly NumericUpDown maxMinutes = Number(14400);
    private readonly CheckBox lockWindow = new CheckBox { Text = "锁定倒计时结束时的前台窗口，失焦即停止", AutoSize = true };
    private IntPtr lockedTarget;
    private Form strip;
    private Button stripPlay;
    private readonly CheckBox showStrip = new CheckBox { Text = "最小化显示控制条", AutoSize = true, Location = new Point(16, 176) };
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ToolTip hotkeyTips = new ToolTip();
    private bool ModalBlocked { get { return IsHandleCreated && !Native.IsWindowEnabled(Handle); } }

    private static NumericUpDown Number(int max)
    {
        var n = new NumericUpDown { Maximum = max };
        UiTheme.StyleInput(n);
        return n;
    }

    private static Button ActionButton(Control parent, string title, int x, int y, int width, Action action, bool danger = false)
    {
        Button b = new Button();
        b.Text = title;
        b.SetBounds(x, y, width, 30);
        UiTheme.StyleButton(b, danger ? ButtonRole.Danger : ButtonRole.Ghost);
        b.Click += delegate { action(); };
        parent.Controls.Add(b);
        return b;
    }

    private static void Field(Control parent, string caption, Control input, int y)
    {
        var label = new Label { Text = caption, AutoSize = true, Location = new Point(16, y + 4) };
        UiTheme.StyleLabel(label, false);
        input.SetBounds(168, y, 140, 26);
        parent.Controls.AddRange(new Control[] { label, input });
    }

    private void BuildWorkspace()
    {
        ActionButton(tools, "新建", 0, 38, 64, NewScript);
        ActionButton(tools, "导入 JSON", 72, 38, 96, delegate { if (state == AppState.Idle) OpenScript(); });
        ActionButton(tools, "添加动作", 176, 38, 92, AddAction);
        ActionButton(tools, "批改间隔", 276, 38, 92, BatchDelay);
        ActionButton(tools, "撤销", 376, 38, 62, delegate { Restore(undo, redo); });
        ActionButton(tools, "重做", 446, 38, 62, delegate { Restore(redo, undo); });
        var run = new TabPage("  运行  ");
        UiTheme.StyleTabPage(run);
        tabs.TabPages.Add(run);
        var card = new GroupBox { Text = "播放选项 · 0 表示关闭", Bounds = new Rectangle(10, 12, 508, 212) };
        UiTheme.StyleGroup(card);
        run.Controls.Add(card);
        Field(card, "播放倒计时（秒）", countdown, 28);
        Field(card, "循环间隔（毫秒）", loopDelay, 66);
        Field(card, "运行上限（分钟）", maxMinutes, 104);
        lockWindow.Location = new Point(16, 144);
        UiTheme.StyleCheckBox(lockWindow);
        UiTheme.StyleCheckBox(showStrip);
        card.Controls.Add(showStrip);
        card.Controls.Add(lockWindow);
        var note = new Label { Text = "锁定时请用热键启动，或在倒计时内切换至目标窗口。上限包含暂停时间。", AutoSize = true, Location = new Point(12, 244) };
        UiTheme.StyleLabel(note, true);
        run.Controls.Add(note);
        loopsBox.Value = AppSettings.Loops;
        speedBox.Value = AppSettings.SpeedTenths / 10M;
        countdown.Value = AppSettings.CountdownSeconds;
        loopDelay.Value = AppSettings.LoopDelayMs;
        maxMinutes.Value = AppSettings.MaxMinutes;
        lockWindow.Checked = AppSettings.LockWindow != 0;
        recordMoveBox.Checked = AppSettings.RecordMoves != 0;
        tray.Icon = Icon ?? SystemIcons.Application;
        tray.Text = "KeyMacro · 双击恢复";
        tray.DoubleClick += delegate { RestoreWindow(); };
        tray.ContextMenuStrip = new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("恢复窗口", null, delegate { RestoreWindow(); });
        tray.ContextMenuStrip.Items.Add("紧急停止", null, delegate { EmergencyStop(); });
        tray.ContextMenuStrip.Items.Add("退出", null, delegate { RestoreWindow(); Close(); });
        Resize += delegate
        {
            if (WindowState != FormWindowState.Minimized || !Visible || ModalBlocked) return;
            tray.Visible = true;
            Hide();
            if (showStrip.Checked) ShowStrip();
        };
    }

    private void ShowStrip()
    {
        if (strip == null || strip.IsDisposed)
        {
            strip = new Form { Text = "KeyMacro", FormBorderStyle = FormBorderStyle.FixedToolWindow,
                TopMost = true, ShowInTaskbar = false, ClientSize = new Size(240, 46), StartPosition = FormStartPosition.Manual };
            UiTheme.ApplyForm(strip);
            Rectangle area = Screen.FromControl(this).WorkingArea;
            strip.Location = new Point(area.Right - strip.Width - 16, area.Top + 16);
            stripPlay = ActionButton(strip, playButton.Text, 6, 8, 80, StartPlayback);
            stripPlay.Enabled = playButton.Enabled;
            ActionButton(strip, "停止", 92, 8, 60, StopAll);
            ActionButton(strip, "紧急", 158, 8, 76, EmergencyStop, true);
            strip.FormClosed += delegate { if (!Disposing) RestoreWindow(); };
        }
        strip.Show();
    }

    private void RestoreWindow()
    {
        if (strip != null && !strip.IsDisposed) strip.Hide();
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        tray.Visible = false;
    }

    private void SaveRunOptions()
    {
        AppSettings.Loops = (int)loopsBox.Value;
        AppSettings.SpeedTenths = (int)(speedBox.Value * 10);
        AppSettings.CountdownSeconds = (int)countdown.Value;
        AppSettings.LoopDelayMs = (int)loopDelay.Value;
        AppSettings.MaxMinutes = (int)maxMinutes.Value;
        AppSettings.LockWindow = lockWindow.Checked ? 1 : 0;
        AppSettings.RecordMoves = recordMoveBox.Checked ? 1 : 0;
        try { AppSettings.SaveHotkeys(hotkeyRecord, hotkeyStop, hotkeyPlay, hotkeyPanic); }
        catch (Exception ex) { MessageBox.Show(this, "无法保存运行参数：" + ex.Message, Text); }
    }

    private void SetRunControls()
    {
        bool idle = state == AppState.Idle;
        if (scriptLibraryBox.Enabled != idle)
        {
            foreach (Control c in tabs.TabPages[0].Controls)
                if (c is Button && c != editButton) c.Enabled = idle;
            foreach (Control c in tools.Controls)
                if (c is Button && c != editButton) c.Enabled = idle;
            scriptLibraryBox.Enabled = idle;
            tabs.TabPages[1].Enabled = tabs.TabPages[2].Enabled = idle;
            loopsBox.Enabled = speedBox.Enabled = idle;
        }
        recordButton.Enabled = idle;
        stopButton.Enabled = !idle;
        playButton.Enabled = state != AppState.Recording;
        playButton.Text = state != AppState.Playing ? "▶  播放" : player.IsPaused ? "▶  继续" :
            clock.ElapsedMilliseconds < playStartedMs ? "取消倒计时" : "Ⅱ  暂停";
        if (strip != null && !strip.IsDisposed) { stripPlay.Text = playButton.Text; stripPlay.Enabled = playButton.Enabled; }
    }

    private bool TargetReady()
    {
        return lockedTarget != IntPtr.Zero && Native.GetForegroundWindow() == lockedTarget && !IsOwnWindow(lockedTarget);
    }

    private bool TogglePause(out string error)
    {
        error = null;
        long now = clock.ElapsedMilliseconds;
        if (now < playStartedMs) { StopAll(); return true; }
        if (player.IsPaused && (lockWindow.Checked || script.CoordMode == CoordMode.Window) &&
            (lockWindow.Checked ? !TargetReady() : IsOwnWindow(Native.GetForegroundWindow())))
        { status.Text = "请切回锁定窗口后按播放热键继续"; return false; }
        if (!(player.IsPaused ? player.Resume(now) : player.Pause(now)))
        { EmergencyStop(); error = "暂停或恢复失败，已停止。"; return false; }
        UpdateStatus();
        return true;
    }
}
