using System;
using System.Collections.Generic;

internal sealed class Recorder
{
    private readonly List<MacroEvent> events = new List<MacroEvent>();
    private readonly List<HotkeyCombo> hotkeys = new List<HotkeyCombo>();
    private long startedAt = -1;
    private bool recording;
    private CoordMode coordMode = CoordMode.Window;
    private IntPtr targetWindow;
    private int lastMoveX = int.MinValue;
    private int lastMoveY = int.MinValue;
    private bool recordMouseMove = true;
    private long lastMoveRecordMs = -1;
    private long lastEventMs;
    // 键盘状态按 vk 记 scan/ext：暂停/停止时补的 KeyUp 才能和按下时完全一致。
    private readonly bool[] heldKeys = new bool[256];
    private readonly ushort[] heldScan = new ushort[256];
    private readonly bool[] heldExt = new bool[256];

    internal bool IsRecording { get { return recording; } }
    internal int Count { get { return events.Count; } }
    internal IList<MacroEvent> Events { get { return events.AsReadOnly(); } }
    internal bool RecordMouseMove
    {
        get { return recordMouseMove; }
        set { recordMouseMove = value; }
    }

    internal void SetHotkeys(params HotkeyCombo[] combos)
    {
        hotkeys.Clear();
        if (combos == null) return;
        foreach (HotkeyCombo combo in combos)
            if (combo != null && combo.VirtualKey > 0) hotkeys.Add(combo.Clone());
    }

    internal bool IsControlHotkey(int vk)
    {
        for (int i = 0; i < hotkeys.Count; i++)
            if (hotkeys[i].MatchesPhysical(vk)) return true;
        return false;
    }

    internal void Retarget(IntPtr windowForClientCoords)
    {
        if (!recording || windowForClientCoords == IntPtr.Zero) return;
        targetWindow = windowForClientCoords;
    }

    // 已在录制时再调 Start 直接忽略：避免误触热键把刚录的内容清空。
    internal bool Start(CoordMode mode, IntPtr windowForClientCoords)
    {
        if (recording) return false;
        events.Clear();
        startedAt = -1;
        recording = true;
        coordMode = mode;
        targetWindow = windowForClientCoords;
        lastMoveX = int.MinValue;
        lastMoveY = int.MinValue;
        lastMoveRecordMs = -1;
        lastEventMs = 0;
        Array.Clear(heldKeys, 0, heldKeys.Length);
        Array.Clear(heldScan, 0, heldScan.Length);
        Array.Clear(heldExt, 0, heldExt.Length);
        return true;
    }

    // 热键按下时修饰键往往已经按住。把这些键补进脚本，后面的 Ctrl/Alt 组合才能录全。
    internal void SeedHeldModifiers(long nowMs)
    {
        if (!recording) return;
        SeedIfDown(0xA2, false, nowMs);
        SeedIfDown(0xA3, true, nowMs);
        if (!heldKeys[0xA2] && !heldKeys[0xA3]) SeedIfDown(0x11, false, nowMs);
        SeedIfDown(0xA4, false, nowMs);
        SeedIfDown(0xA5, true, nowMs);
        if (!heldKeys[0xA4] && !heldKeys[0xA5]) SeedIfDown(0x12, false, nowMs);
        SeedIfDown(0xA0, false, nowMs);
        SeedIfDown(0xA1, false, nowMs);
        if (!heldKeys[0xA0] && !heldKeys[0xA1]) SeedIfDown(0x10, false, nowMs);
        SeedIfDown(0x5B, false, nowMs);
        SeedIfDown(0x5C, true, nowMs);
    }

    private void SeedIfDown(int vk, bool extended, long nowMs)
    {
        if (vk < 0 || vk > 255 || heldKeys[vk] || IsControlHotkey(vk)) return;
        if ((Native.GetAsyncKeyState(vk) & 0x8000) == 0) return;
        MarkHeld(vk, 0, extended);
        Append(new MacroEvent
        {
            T = Timestamp(nowMs),
            Type = MacroEventType.KeyDown,
            Vk = vk,
            Scan = 0,
            Ext = extended
        });
    }

    private void MarkHeld(int vk, ushort scan, bool extended)
    {
        heldKeys[vk] = true;
        heldScan[vk] = scan;
        heldExt[vk] = extended;
    }

    internal List<MacroEvent> Stop()
    {
        if (!recording) return Snapshot();
        // 停止时仍按着的键补一条 KeyUp，回放不会卡住按键。
        long lastT = startedAt < 0 ? 0 : lastEventMs;
        for (int vk = 0; vk < heldKeys.Length; vk++)
        {
            if (!heldKeys[vk] || IsControlHotkey(vk)) continue;
            Append(new MacroEvent
            {
                T = lastT,
                Type = MacroEventType.KeyUp,
                Vk = vk,
                Scan = heldScan[vk],
                Ext = heldExt[vk]
            });
            heldKeys[vk] = false;
        }
        recording = false;
        return Snapshot();
    }

    private List<MacroEvent> Snapshot()
    {
        List<MacroEvent> copy = new List<MacroEvent>(events.Count);
        foreach (MacroEvent item in events) copy.Add(item.Clone());
        return copy;
    }

    internal bool TryKeyboard(uint flags, int message, int vk, ushort scan, bool extended, long nowMs)
    {
        if (!recording) return false;
        if ((flags & (Native.LlkhfInjected | Native.LlkhfLowerInjected)) != 0) return false;
        if (IsControlHotkey(vk)) return false;
        bool down = message == Native.WmKeyDown || message == Native.WmSysKeyDown;
        bool up = message == Native.WmKeyUp || message == Native.WmSysKeyUp;
        if (!down && !up) return false;
        if (vk < 0 || vk > 255) return false;
        if (down)
        {
            if (heldKeys[vk]) return true;
            MarkHeld(vk, scan, extended);
        }
        else
        {
            if (!heldKeys[vk]) return false;
            heldKeys[vk] = false;
        }
        Append(new MacroEvent
        {
            T = Timestamp(nowMs),
            Type = down ? MacroEventType.KeyDown : MacroEventType.KeyUp,
            Vk = vk,
            Scan = scan,
            Ext = extended
        });
        return true;
    }

    internal bool TryMouse(uint flags, int message, int screenX, int screenY, int mouseData, long nowMs)
    {
        if (!recording) return false;
        // 部分触控板/驱动会给真实鼠标打上 INJECTED 标记，录制时不能丢弃，否则会“完全没鼠标”。

        int x = screenX;
        int y = screenY;
        if (coordMode == CoordMode.Window && targetWindow != IntPtr.Zero)
            Native.ScreenToClientPoint(targetWindow, screenX, screenY, out x, out y);

        if (message == Native.WmMouseMove)
        {
            if (!recordMouseMove) return true;
            if (x == lastMoveX && y == lastMoveY) return true;
            // 节流：移动事件最多约每 15ms 一条，避免脚本被轨迹撑爆。
            if (lastMoveRecordMs >= 0 && nowMs - lastMoveRecordMs < 15) return true;
            lastMoveRecordMs = nowMs;
            lastMoveX = x;
            lastMoveY = y;
            Append(new MacroEvent { T = Timestamp(nowMs), Type = MacroEventType.Move, X = x, Y = y });
            return true;
        }

        string button = null;
        bool down = false;
        switch (message)
        {
            case Native.WmLButtonDown: button = "left"; down = true; break;
            case Native.WmLButtonUp: button = "left"; break;
            case Native.WmRButtonDown: button = "right"; down = true; break;
            case Native.WmRButtonUp: button = "right"; break;
            case Native.WmMButtonDown: button = "middle"; down = true; break;
            case Native.WmMButtonUp: button = "middle"; break;
            case Native.WmMouseWheel:
            case Native.WmMouseHWheel:
                short delta = unchecked((short)((mouseData >> 16) & 0xffff));
                Append(new MacroEvent
                {
                    T = Timestamp(nowMs),
                    Type = MacroEventType.Wheel,
                    X = x,
                    Y = y,
                    Delta = delta,
                    Horizontal = message == Native.WmMouseHWheel
                });
                return true;
            default:
                return false;
        }

        Append(new MacroEvent
        {
            T = Timestamp(nowMs),
            Type = down ? MacroEventType.MouseDown : MacroEventType.MouseUp,
            Button = button,
            X = x,
            Y = y
        });
        return true;
    }

    internal bool ProcessKeyboardForTest(int message, int vk, ushort scan, bool extended, bool injected, long nowMs)
    {
        uint flags = injected ? Native.LlkhfInjected : 0u;
        return TryKeyboard(flags, message, vk, scan, extended, nowMs);
    }

    internal bool ProcessMouseForTest(int message, int screenX, int screenY, int mouseData, bool injected, long nowMs)
    {
        uint flags = injected ? Native.LlmhfInjected : 0u;
        return TryMouse(flags, message, screenX, screenY, mouseData, nowMs);
    }

    private long Timestamp(long nowMs)
    {
        if (startedAt < 0) startedAt = nowMs;
        return nowMs - startedAt;
    }

    private void Append(MacroEvent item)
    {
        lastEventMs = item.T;
        events.Add(item);
    }
}
