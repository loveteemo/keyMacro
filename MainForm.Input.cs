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
    private IntPtr KeyboardHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return Native.CallNextHookEx(keyboardHook, code, wParam, lParam);
        Native.KeyboardHookData data = (Native.KeyboardHookData)Marshal.PtrToStructure(lParam, typeof(Native.KeyboardHookData));
        int message = wParam.ToInt32();
        bool down = message == Native.WmKeyDown || message == Native.WmSysKeyDown;
        bool up = message == Native.WmKeyUp || message == Native.WmSysKeyUp;
        if (!down && !up) return Native.CallNextHookEx(keyboardHook, code, wParam, lParam);

        int vk = (int)data.VirtualKey;
        bool injected = (data.Flags & (Native.LlkhfInjected | Native.LlkhfLowerInjected)) != 0;
        if (down && vk == 0x1B && pickHandler != null)
        {
            pickHandler = null;
            BeginInvoke((Action)delegate { ShowPickCancelled(); });
            return (IntPtr)1;
        }
        if (!injected && state == AppState.Recording && !recorder.IsControlHotkey(vk))
        {
            recorder.TryKeyboard(data.Flags, message, vk, (ushort)data.ScanCode, (data.Flags & 1) != 0, clock.ElapsedMilliseconds);
        }
        return Native.CallNextHookEx(keyboardHook, code, wParam, lParam);
    }

    private IntPtr MouseHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
        Native.MouseHookData data = (Native.MouseHookData)Marshal.PtrToStructure(lParam, typeof(Native.MouseHookData));
        int message = wParam.ToInt32();
        hookCursorX = data.Point.X;
        hookCursorY = data.Point.Y;
        if (pickSwallowUp && (message == Native.WmLButtonUp || message == Native.WmRButtonUp))
        {
            pickSwallowUp = false;
            return (IntPtr)1;
        }
        if (pickHandler != null && (message == Native.WmLButtonDown || message == Native.WmRButtonDown))
        {
            Action<int, int> handler = pickHandler;
            pickHandler = null;
            if (message == Native.WmRButtonDown)
            {
                pickSwallowUp = true;
                BeginInvoke((Action)delegate { ShowPickCancelled(); });
                return (IntPtr)1;
            }
            IntPtr window = Native.WindowFromPoint(data.Point);
            IntPtr root = window == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(window, Native.GaRoot);
            if (IsOwnWindow(root != IntPtr.Zero ? root : window))
            {
                BeginInvoke((Action)delegate { ShowPickCancelled(); });
                return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
            }
            pickSwallowUp = true;
            int x = data.Point.X, y = data.Point.Y;
            BeginInvoke((Action)delegate
            {
                EndPickVisuals();
                ShowPickTip(string.Format(CultureInfo.InvariantCulture, "✔ 已选取 ({0}, {1})", x, y), UiTheme.Ok, 1500);
                handler(x, y);
            });
            return (IntPtr)1;
        }
        if (state != AppState.Recording || IsOwnWindow(Native.WindowFromPoint(data.Point)))
            return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
        recorder.TryMouse(data.Flags, message, data.Point.X, data.Point.Y, (int)data.MouseData, clock.ElapsedMilliseconds);
        return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
    }

    private void StartPick(string what, Action<int, int> onPicked)
    {
        if (state != AppState.Idle)
        {
            status.Text = "● 请先停止录制或播放，再取坐标";
            status.ForeColor = UiTheme.Warn;
            return;
        }
        if (delayEditIndex >= 0) CommitDelayEdit();
        pickHandler = onPicked;
        pickTipHideAt = 0;
        status.Text = "◎ " + what + "：左键点击屏幕任意位置，右键或 Esc 取消";
        status.BackColor = UiTheme.Warn;
        status.ForeColor = Color.White;
        pickButton.Text = "取坐标中";
        pickButton.BackColor = UiTheme.Warn;
        pickButton.ForeColor = Color.White;
        UpdatePickTip();
    }

    private void UpdatePickTip()
    {
        Point c = Cursor.Position;
        pickTip.ShowAt(c.X, c.Y,
            string.Format(CultureInfo.InvariantCulture, "◎ 左键选取  X {0}, Y {1}\r\n右键 / Esc 取消", hookCursorX, hookCursorY),
            UiTheme.Warn);
    }

    private void ShowPickTip(string text, Color back, int ms)
    {
        Point c = Cursor.Position;
        pickTip.ShowAt(c.X, c.Y, text, back);
        pickTipHideAt = clock.ElapsedMilliseconds + ms;
    }

    private void EndPickVisuals()
    {
        pickButton.Text = "取坐标";
        UiTheme.StyleButton(pickButton, ButtonRole.Ghost);
        pickTip.Hide();
        UpdateStatus();
    }

    private void ShowPickCancelled()
    {
        EndPickVisuals();
        status.Text = "● 已取消取坐标";
    }

    private void CopyPickedPoint(int x, int y)
    {
        string text = string.Format(CultureInfo.InvariantCulture, "{0}, {1}", x, y);
        bool copied = true;
        try { Clipboard.SetText(text); }
        catch (ExternalException) { copied = false; }
        UpdateStatus();
        status.Text = "● 屏幕坐标 (" + text + ")" + (copied ? "，已复制" : "");
        status.ForeColor = UiTheme.Ok;
    }

    private void EditEventPoint(MacroEvent target, int screenX, int screenY)
    {
        int index = script.Events.IndexOf(target);
        if (index < 0 || state != AppState.Idle) return;
        if (!editorExpanded) SetEditorExpanded(true);
        int x = screenX, y = screenY;
        if (script.CoordMode == CoordMode.Window)
        {
            Native.Point p = new Native.Point { X = screenX, Y = screenY };
            IntPtr window = Native.WindowFromPoint(p);
            IntPtr root = window == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(window, Native.GaRoot);
            if (root != IntPtr.Zero) window = root;
            if (window != IntPtr.Zero && Native.ScreenToClient(window, ref p))
            {
                x = p.X;
                y = p.Y;
            }
        }
        ApplyEventPoint(index, x, y);
    }

    private void ApplyEventPoint(int index, int x, int y)
    {
        RememberEdit();
        bool partner = script.SetPoint(index, x, y);
        RefreshEventList();
        SelectEventIndex(index);
        UpdateStatus();
        status.Text = string.Format(CultureInfo.InvariantCulture, "● 第 {0} 行坐标已改为 ({1}, {2})", index + 1, x, y)
            + (partner ? "，同一次点击的弹起/按下也已同步" : "") + " · 记得保存";
        status.ForeColor = UiTheme.Ok;
    }

    private void RetargetWindowUnderCursor(Native.Point point)
    {
        IntPtr window = Native.WindowFromPoint(point);
        if (window == IntPtr.Zero) return;
        IntPtr root = Native.GetAncestor(window, Native.GaRoot);
        if (root != IntPtr.Zero) window = root;
        if (IsOwnWindow(window)) return;
        recorder.Retarget(window);
    }

    private readonly uint ownProcessId = (uint)Process.GetCurrentProcess().Id;

    private bool IsOwnWindow(IntPtr window)
    {
        if (window == IntPtr.Zero) return false;
        uint processId;
        Native.GetWindowThreadProcessId(window, out processId);
        return processId == ownProcessId;
    }
}
