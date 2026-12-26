using System;
using System.Collections.Generic;

internal delegate bool SendKeyFn(ushort virtualKey, ushort scanCode, bool extended, bool down);
internal delegate bool SendMouseMoveFn(int screenX, int screenY);
internal delegate bool SendMouseButtonFn(string button, bool down, int screenX, int screenY);
internal delegate bool SendMouseWheelFn(int delta, bool horizontal, int screenX, int screenY);
internal delegate bool ResolvePointFn(MacroEvent e, out int screenX, out int screenY);

internal sealed class Player
{
    // 传给 sendButton 的这个坐标表示「只发按键事件，不动鼠标」。
    internal const int NoMoveCoord = Native.NoMoveCoord;

    private struct HeldKey
    {
        internal ushort Scan;
        internal bool Ext;

        internal HeldKey(ushort scan, bool ext)
        {
            Scan = scan;
            Ext = ext;
        }
    }

    private struct PausedKey
    {
        internal int Vk;
        internal ushort Scan;
        internal bool Ext;
    }

    private readonly SendKeyFn sendKey;
    private readonly SendMouseMoveFn sendMove;
    private readonly SendMouseButtonFn sendButton;
    private readonly SendMouseWheelFn sendWheel;
    private readonly Dictionary<int, HeldKey> heldKeys = new Dictionary<int, HeldKey>();
    private readonly HashSet<string> heldButtons = new HashSet<string>();
    private readonly List<PausedKey> pausedKeys = new List<PausedKey>();
    private readonly List<string> pausedButtons = new List<string>();

    private List<MacroEvent> events = new List<MacroEvent>();
    private ResolvePointFn resolvePoint;
    private int index;
    private int loopIndex;
    private int loopCount = 1;
    private int loopDelayMs;
    internal Func<bool> TargetReady;
    private double speed = 1.0;
    private long baseNow;
    private bool playing;
    private bool paused;
    private long pausedAtMs;
    private bool failed;
    private bool ticking;
    private int lastPlayedIndex = -1;

    internal Player()
        : this(Native.SendKey, Native.SendMouseMoveAbsolute, Native.SendMouseButton, Native.SendMouseWheel)
    {
    }

    internal Player(SendKeyFn sendKey, SendMouseMoveFn sendMove, SendMouseButtonFn sendButton, SendMouseWheelFn sendWheel)
    {
        this.sendKey = sendKey ?? Native.SendKey;
        this.sendMove = sendMove ?? Native.SendMouseMoveAbsolute;
        this.sendButton = sendButton ?? Native.SendMouseButton;
        this.sendWheel = sendWheel ?? Native.SendMouseWheel;
    }

    internal bool IsPlaying { get { return playing; } }
    internal bool IsPaused { get { return paused; } }
    internal bool Failed { get { return failed; } }
    internal int CurrentIndex { get { return index; } }
    internal int CurrentLoop { get { return loopIndex; } }
    internal int TotalLoops { get { return loopCount; } }
    internal int LastPlayedIndex { get { return lastPlayedIndex; } }
    internal int TotalEvents { get { return events.Count; } }

    // 每轮结束后的等待毫秒。0 = 立刻接下一轮。
    internal int LoopDelayMs
    {
        get { return loopDelayMs; }
        set
        {
            loopDelayMs = value < 0 ? 0 : value;

        }
    }

    internal void Configure(IList<MacroEvent> source, int loops, double playbackSpeed, ResolvePointFn resolver)
    {
        events = new List<MacroEvent>();
        if (source != null)
            foreach (MacroEvent item in source) events.Add(item.Clone());
        loopCount = loops;
        speed = playbackSpeed <= 0 ? 1.0 : playbackSpeed;
        resolvePoint = resolver;

    }

    internal void Start(long nowMs)
    {
        Stop(false);
        if (events.Count == 0) return;
        playing = true;
        paused = false;
        failed = false;
        ticking = false;
        index = 0;
        loopIndex = 0;
        lastPlayedIndex = -1;
        // Use absolute timeline from script start (honor leading delay on step 0).
        baseNow = nowMs;
    }

    internal bool Stop(bool releaseHeld)
    {
        playing = false;
        paused = false;
        bool ok = true;
        if (releaseHeld) ok = ReleaseHeld();
        heldKeys.Clear();
        heldButtons.Clear();
        pausedKeys.Clear();
        pausedButtons.Clear();
        return ok;
    }

    internal bool EmergencyStop()
    {
        return Stop(true);
    }

    // 暂停：先松开按住的键/键位（不动鼠标），恢复时再按回去，避免按键卡在系统里。
    internal bool Pause(long nowMs)
    {
        if (!playing || paused) return false;
        paused = true;
        pausedAtMs = nowMs;
        pausedKeys.Clear();
        foreach (KeyValuePair<int, HeldKey> pair in heldKeys)
            pausedKeys.Add(new PausedKey { Vk = pair.Key, Scan = pair.Value.Scan, Ext = pair.Value.Ext });
        pausedButtons.Clear();
        foreach (string button in heldButtons) pausedButtons.Add(button);
        if (ReleaseHeld()) return true;
        return FailPlayback();
    }

    private bool FailPlayback()
    {
        failed = true;
        Stop(true);
        return false;
    }

    // 恢复：把时间轴整体后移暂停时长，再补按暂停时松开的键/键位。
    internal bool Resume(long nowMs)
    {
        if (!playing || !paused) return false;
        paused = false;
        long gap = nowMs - pausedAtMs;
        if (gap > 0) baseNow += gap;
        for (int i = 0; i < pausedKeys.Count; i++)
        {
            PausedKey key = pausedKeys[i];
            if (!sendKey((ushort)key.Vk, key.Scan, key.Ext, true)) return FailPlayback();
            heldKeys[key.Vk] = new HeldKey(key.Scan, key.Ext);
        }
        pausedKeys.Clear();
        for (int i = 0; i < pausedButtons.Count; i++)
        {
            string button = pausedButtons[i];
            if (!sendButton(button, true, NoMoveCoord, NoMoveCoord)) return FailPlayback();
            heldButtons.Add(button);
        }
        pausedButtons.Clear();
        return true;
    }

    // Returns false when SendInput fails. When finished cleanly, IsPlaying becomes false.
    internal bool Tick(long nowMs)
    {
        if (!playing) return true;
        if (paused) return true;
        if (ticking) return true;
        ticking = true;
        try
        {
            while (playing && index < events.Count)
            {
                MacroEvent e = events[index];
                long due = baseNow + ScaledDelay(e.T);
                if (nowMs < due) return true;
                if (TargetReady != null && !TargetReady()) return FailPlayback();
                if (!Dispatch(e))
                {
                    failed = true;
                    Stop(true);
                    return false;
                }
                lastPlayedIndex = index;
                index++;
            }

            if (!playing) return !failed;
            loopIndex++;
            if (loopCount > 0 && loopIndex >= loopCount)
            {
                Stop(true);
                return true;
            }
            index = 0;
            lastPlayedIndex = -1;
            // 循环间隔：把下一轮的起点推到 nowMs + LoopDelayMs，事件按相对时间自然等待。
            baseNow = nowMs + loopDelayMs;
            return true;
        }
        finally
        {
            ticking = false;
        }
    }

    internal long ScaledDelay(long eventDelta)
    {
        if (eventDelta <= 0) return 0;
        return (long)Math.Round(eventDelta / speed);
    }

    private bool Dispatch(MacroEvent e)
    {
        switch (e.Type)
        {
            case MacroEventType.KeyDown:
                if (!sendKey((ushort)e.Vk, e.Scan, e.Ext, true)) return false;
                heldKeys[e.Vk] = new HeldKey(e.Scan, e.Ext);
                return true;
            case MacroEventType.KeyUp:
                if (!sendKey((ushort)e.Vk, e.Scan, e.Ext, false)) return false;
                heldKeys.Remove(e.Vk);
                return true;
            case MacroEventType.Move:
            {
                int x, y;
                if (!Resolve(e, out x, out y)) return false;
                return sendMove(x, y);
            }
            case MacroEventType.MouseDown:
            {
                int x, y;
                if (!Resolve(e, out x, out y)) return false;
                string button = NormalizeButton(e.Button);
                if (!sendButton(button, true, x, y)) return false;
                heldButtons.Add(button);
                return true;
            }
            case MacroEventType.MouseUp:
            {
                int x, y;
                if (!Resolve(e, out x, out y)) return false;
                string button = NormalizeButton(e.Button);
                if (!sendButton(button, false, x, y)) return false;
                heldButtons.Remove(button);
                return true;
            }
            case MacroEventType.Wheel:
            {
                int x, y;
                if (!Resolve(e, out x, out y)) return false;
                return sendWheel(e.Delta, e.Horizontal, x, y);
            }
            default:
                return true;
        }
    }

    // 坐标解析失败即认定为无法安全回放：不做「用原始坐标顶上」的兜底，直接终止。
    private bool Resolve(MacroEvent e, out int screenX, out int screenY)
    {
        if (resolvePoint != null) return resolvePoint(e, out screenX, out screenY);
        screenX = e.X;
        screenY = e.Y;
        return true;
    }

    private bool ReleaseHeld()
    {
        bool ok = true;
        List<int> keys = new List<int>(heldKeys.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            HeldKey held = heldKeys[keys[i]];
            if (!sendKey((ushort)keys[i], held.Scan, held.Ext, false)) ok = false;
        }
        heldKeys.Clear();
        List<string> buttons = new List<string>(heldButtons);
        for (int i = 0; i < buttons.Count; i++)
            if (!sendButton(buttons[i], false, NoMoveCoord, NoMoveCoord)) ok = false;
        heldButtons.Clear();
        return ok;
    }

    private static string NormalizeButton(string button)
    {
        if (string.IsNullOrEmpty(button)) return "left";
        return button.ToLowerInvariant();
    }
}
