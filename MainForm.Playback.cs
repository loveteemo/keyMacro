using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class MainForm
{
    private string FormatPlayedDuration()
    {
        long ms = playStartedMs > 0 ? clock.ElapsedMilliseconds - playStartedMs : 0;
        if (ms < 0) ms = 0;
        long totalSec = ms / 1000;
        return string.Format(CultureInfo.InvariantCulture, "本次已执行 {0} 分 {1} 秒", totalSec / 60, totalSec % 60);
    }

    private void UpdateStatus()
    {
        SetRunControls();
        string extra = script.Events.Count > 0
            ? string.Format(CultureInfo.InvariantCulture, " · {0} 步", script.Events.Count)
            : "";
        string file = string.IsNullOrEmpty(currentPath) ? "" : " · " + Path.GetFileName(currentPath);
        switch (state)
        {
            case AppState.Recording:
                status.Text = string.Format(CultureInfo.InvariantCulture,
                    "录制中 · 已捕获 {0} · 可切换到其他窗口操作", recorder.Count);
                break;
            case AppState.Playing:
            {
                if (player.IsPaused) { status.Text = "已暂停 · 按播放热键继续"; break; }
                if (clock.ElapsedMilliseconds < playStartedMs)
                { status.Text = "即将播放 · " + ((playStartedMs - clock.ElapsedMilliseconds + 999) / 1000) + " 秒 · 请切换到目标窗口"; break; }
                int step = player.LastPlayedIndex >= 0 ? player.LastPlayedIndex + 1 : 0;
                int total = Math.Max(player.TotalEvents, script.Events.Count);
                int round = player.CurrentLoop + 1;
                string roundText = player.TotalLoops <= 0
                    ? string.Format(CultureInfo.InvariantCulture, "第 {0} 轮（无限）", round)
                    : string.Format(CultureInfo.InvariantCulture, "第 {0}/{1} 轮", round, player.TotalLoops);
                status.Text = string.Format(CultureInfo.InvariantCulture,
                    "播放中 · {0} · 第 {1}/{2} 步 · {3}{4}{5}",
                    FormatPlayedDuration(), step, total, roundText, extra, file);
                break;
            }
            default:
                status.Text = "就绪" + extra + (file.Length == 0 ? " · 可直接录制或从脚本库加载" : file);
                break;
        }
        UiTheme.StyleStatus(status, state);
        delayBox.Enabled = state == AppState.Idle && GetSelectedEventIndex() >= 0;
    }

    private void StartRecording()
    {
        string error;
        if (!TryStartRecording(out error) && !string.IsNullOrEmpty(error) && Visible)
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    internal bool TryStartRecording(out string error)
    {
        error = null;
        if (pickHandler != null) { pickHandler = null; EndPickVisuals(); }
        if (state != AppState.Idle || !AllowReplace()) return false;
        SyncScriptMetaFromUi();
        IntPtr window = Native.GetForegroundWindow();
        if (window == IntPtr.Zero || IsOwnWindow(window)) window = IntPtr.Zero;
        recorder.Start(script.CoordMode, script.CoordMode == CoordMode.Window ? window : IntPtr.Zero);
        recorder.SeedHeldModifiers(clock.ElapsedMilliseconds);
        state = AppState.Recording;
        lastRecordStatusMs = 0;
        UpdateStatus();
        return true;
    }

    private void StopAll()
    {
        bool justRecorded = false;
        bool wasPlaying = state == AppState.Playing;
        string played = wasPlaying ? FormatPlayedDuration() : null;
        if (state == AppState.Recording)
        {
            List<MacroEvent> captured = recorder.Stop();
            if (captured.Count > 0)
            {
                RememberEdit();
                script.ClearEvents();
                script.Events.AddRange(captured);
                justRecorded = true;
            }
            if (editorExpanded) RefreshEventList();
        }
        if (wasPlaying) HighlightPlayingStep(-1);
        player.Stop(true);
        state = AppState.Idle;
        UpdateStatus();
        if (justRecorded && !editorExpanded)
            status.Text = "● 录制完成 · " + script.Events.Count + " 步 · 点「编辑步骤」可查看";
        else if (wasPlaying && played != null)
            status.Text = "● 已停止 · " + played;
    }

    private void EmergencyStop()
    {
        bool wasPlaying = state == AppState.Playing;
        string played = wasPlaying ? FormatPlayedDuration() : null;
        if (state == AppState.Recording) recorder.Stop();
        if (wasPlaying) HighlightPlayingStep(-1);
        player.EmergencyStop();
        state = AppState.Idle;
        UpdateStatus();
        status.Text = wasPlaying && played != null ? "● 已紧急停止 · " + played : "● 已紧急停止";
        status.ForeColor = Color.Firebrick;
    }

    private void StartPlayback()
    {
        string error;
        if (!TryStartPlayback(out error) && !string.IsNullOrEmpty(error) && Visible)
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    internal bool TryStartPlayback(out string error)
    {
        error = null;
        if (pickHandler != null) { pickHandler = null; EndPickVisuals(); }
        if (state == AppState.Playing) return TogglePause(out error);
        if (state != AppState.Idle) return false;
        SyncScriptMetaFromUi();
        if (script.Events.Count == 0)
        {
            error = "没有可播放的事件，请先录制或打开脚本。";
            return false;
        }

        int loops = (int)loopsBox.Value;
        double speed = (double)speedBox.Value;
        lockedTarget = IntPtr.Zero;
        bool guard = lockWindow.Checked;
        if (guard && countdown.Value == 0)
        {
            lockedTarget = Native.GetForegroundWindow();
            if (!TargetReady()) { error = "请在目标窗口按播放热键，或先设置倒计时。"; return false; }
        }
        player.TargetReady = guard ? new Func<bool>(TargetReady) : null;
        player.LoopDelayMs = (int)loopDelay.Value;
        CoordMode mode = script.CoordMode;
        player.Configure(script.Events, loops, speed, delegate(MacroEvent e, out int screenX, out int screenY)
        {
            if (mode == CoordMode.Screen)
            {
                screenX = e.X;
                screenY = e.Y;
                return true;
            }
            IntPtr window = guard ? lockedTarget : Native.GetForegroundWindow();
            screenX = screenY = 0;
            return window != IntPtr.Zero && !IsOwnWindow(window) && Native.ClientToScreenPoint(window, e.X, e.Y, out screenX, out screenY);
        });
        playStartedMs = clock.ElapsedMilliseconds + (long)countdown.Value * 1000;
        player.Start(playStartedMs);
        state = AppState.Playing;
        RefreshEventList();
        UpdateStatus();
        return true;
    }

    private void OnTimerTick()
    {
        long now = clock.ElapsedMilliseconds;
        if (now - lastCursorLabelMs >= 30)
        {
            lastCursorLabelMs = now;
            cursorLabel.Text = string.Format(CultureInfo.InvariantCulture, "鼠标 X {0}, Y {1}", hookCursorX, hookCursorY);
            if (pickHandler != null) UpdatePickTip();
            else if (pickTipHideAt > 0 && now >= pickTipHideAt)
            {
                pickTipHideAt = 0;
                pickTip.Hide();
            }
        }
        if (state == AppState.Recording)
        {
            if (script.CoordMode == CoordMode.Window && now - lastRecordStatusMs >= 200)
            {
                System.Drawing.Point cursor = Cursor.Position;
                RetargetWindowUnderCursor(new Native.Point { X = cursor.X, Y = cursor.Y });
            }
            if (now - lastRecordStatusMs >= 200)
            {
                lastRecordStatusMs = now;
                UpdateStatus();
            }
            return;
        }
        if (state != AppState.Playing) return;

        if (now < playStartedMs) { UpdateStatus(); return; }
        if (maxMinutes.Value > 0 && now - playStartedMs >= (long)maxMinutes.Value * 60000)
        { EmergencyStop(); status.Text = "已达到运行时间上限，播放停止"; return; }
        if (player.IsPaused) return;
        if (lockWindow.Checked)
        {
            if (lockedTarget == IntPtr.Zero) lockedTarget = Native.GetForegroundWindow();
            if (!TargetReady()) { EmergencyStop(); status.Text = "未锁定外部窗口或窗口已失焦，已停止"; return; }
        }
        int before = player.LastPlayedIndex;
        if (!player.Tick(now))
        {
            state = AppState.Idle;
            RefreshEventList();
            UpdateStatus();
            status.Text = "● 播放失败，已停止 · 请检查目标窗口、坐标和权限。";
            status.ForeColor = Color.Firebrick;
            return;
        }
        if (!player.IsPlaying)
        {
            state = AppState.Idle;
            RefreshEventList();
            UpdateStatus();
            status.Text = "● 播放完成 · 共 " + script.Events.Count + " 步 · " + FormatPlayedDuration();
            status.ForeColor = Color.ForestGreen;
            return;
        }
        if (player.LastPlayedIndex != before)
        {
            HighlightPlayingStep(player.LastPlayedIndex);
            UpdateStatus();
        }
        else UpdateStatus();
    }

    private void HighlightPlayingStep(int eventIndex)
    {
        if (!editorExpanded) return;
        if (highlighted != null) highlighted.BackColor = stepList.BackColor;
        if (rows.TryGetValue(eventIndex, out highlighted))
        {
            highlighted.BackColor = playStepColor;
            highlighted.EnsureVisible();
        }
    }
}
