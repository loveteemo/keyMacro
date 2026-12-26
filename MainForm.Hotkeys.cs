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
    private void SyncHotkeyBoxesFromSettings()
    {
        recordHotkeyBox.Combo = hotkeyRecord;
        stopHotkeyBox.Combo = hotkeyStop;
        playHotkeyBox.Combo = hotkeyPlay;
        panicHotkeyBox.Combo = hotkeyPanic;
    }

    private void UpdateToolbarHotkeyLabels()
    {
        recordButton.Text = "● 录制";
        stopButton.Text = "■ 停止";
        playButton.Text = "▶  播放";
        panicButton.Text = "紧急停止";
        homeHint.Text = "热键  录制 " + hotkeyRecord.ToDisplay() + " · 停止 " + hotkeyStop.ToDisplay()
            + " · 播放 " + hotkeyPlay.ToDisplay() + " · 紧急停止 " + hotkeyPanic.ToDisplay();
        hotkeyTips.SetToolTip(homeHint, homeHint.Text);
        ToolTip tip = hotkeyTips;
        tip.SetToolTip(recordButton, "热键 " + hotkeyRecord.ToDisplay());
        tip.SetToolTip(stopButton, "热键 " + hotkeyStop.ToDisplay());
        tip.SetToolTip(playButton, "热键 " + hotkeyPlay.ToDisplay());
        tip.SetToolTip(panicButton, "热键 " + hotkeyPanic.ToDisplay());
    }

    private void UpdateHotkeyFilter()
    {
        recorder.SetHotkeys(hotkeyRecord, hotkeyStop, hotkeyPlay, hotkeyPanic);
    }

    private void OnHotkeyRecordingChanged()
    {
        bool any =
            recordHotkeyBox.Recording || stopHotkeyBox.Recording ||
            playHotkeyBox.Recording || panicHotkeyBox.Recording;
        suspendGlobalHotkeys = any;
        if (any) UnregisterGlobalHotkeys();
        else if (IsHandleCreated) RegisterGlobalHotkeys(false);
    }

    private bool ApplyHotkeysFromBoxes(bool showErrors)
    {
        HotkeyCombo nextRecord = recordHotkeyBox.Combo;
        HotkeyCombo nextStop = stopHotkeyBox.Combo;
        HotkeyCombo nextPlay = playHotkeyBox.Combo;
        HotkeyCombo nextPanic = panicHotkeyBox.Combo;
        HotkeyCombo[] all = new HotkeyCombo[] { nextRecord, nextStop, nextPlay, nextPanic };
        for (int i = 0; i < all.Length; i++)
        {
            for (int j = i + 1; j < all.Length; j++)
            {
                if (all[i].SameAs(all[j]))
                {
                    if (showErrors)
                        MessageBox.Show(this, "热键不能重复，请重新设置。", Text,
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    SyncHotkeyBoxesFromSettings();
                    return false;
                }
            }
        }

        hotkeyRecord = nextRecord;
        hotkeyStop = nextStop;
        hotkeyPlay = nextPlay;
        hotkeyPanic = nextPanic;
        UpdateHotkeyFilter();
        UpdateToolbarHotkeyLabels();
        try { AppSettings.SaveHotkeys(hotkeyRecord, hotkeyStop, hotkeyPlay, hotkeyPanic); }
        catch (Exception ex)
        {
            if (showErrors)
                MessageBox.Show(this, "热键已生效，但保存配置失败：\r\n" + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        if (!RegisterGlobalHotkeys(showErrors))
        {
            SyncHotkeyBoxesFromSettings();
            return false;
        }
        if (showErrors)
        {
            status.Text = "● 热键已应用（全局后台可用）";
            status.ForeColor = Color.ForestGreen;
        }
        UpdateStatus();
        return true;
    }

    private bool RegisterGlobalHotkeys(bool showErrors)
    {
        UnregisterGlobalHotkeys();
        if (suspendGlobalHotkeys || !IsHandleCreated) return true;
        if (!TryRegister(HotkeyIdRecord, hotkeyRecord, "录制", showErrors)) return false;
        if (!TryRegister(HotkeyIdStop, hotkeyStop, "停止", showErrors)) return false;
        if (!TryRegister(HotkeyIdPlay, hotkeyPlay, "播放", showErrors)) return false;
        if (!TryRegister(HotkeyIdPanic, hotkeyPanic, "紧急停止", showErrors)) return false;
        return true;
    }

    private bool TryRegister(int id, HotkeyCombo combo, string name, bool showErrors)
    {
        if (Native.RegisterHotKey(Handle, id, combo.RegisterModifiers, (uint)combo.VirtualKey))
            return true;
        int err = Marshal.GetLastWin32Error();
        UnregisterGlobalHotkeys();
        if (showErrors)
            MessageBox.Show(this,
                string.Format(CultureInfo.InvariantCulture,
                    "无法注册“{0}”热键 {1}（错误 {2}），可能被其他程序占用。",
                    name, combo.ToDisplay(), err),
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    private void UnregisterGlobalHotkeys()
    {
        if (!IsHandleCreated) return;
        Native.UnregisterHotKey(Handle, HotkeyIdRecord);
        Native.UnregisterHotKey(Handle, HotkeyIdStop);
        Native.UnregisterHotKey(Handle, HotkeyIdPlay);
        Native.UnregisterHotKey(Handle, HotkeyIdPanic);
    }

    private void OnGlobalHotkey(int id)
    {
        if (ModalBlocked && id != HotkeyIdPanic && id != HotkeyIdStop) return;
        switch (id)
        {
            case HotkeyIdRecord: StartRecording(); break;
            case HotkeyIdStop: StopAll(); break;
            case HotkeyIdPlay: StartPlayback(); break;
            case HotkeyIdPanic: EmergencyStop(); break;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WmHotkey)
        {
            OnGlobalHotkey(m.WParam.ToInt32());
            return;
        }
        base.WndProc(ref m);
    }
}
