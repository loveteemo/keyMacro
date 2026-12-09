using System;
using System.Collections.Generic;

internal delegate bool SendKeyFn(ushort virtualKey, ushort scanCode, bool extended, bool down);
internal delegate bool SendMouseMoveFn(int screenX, int screenY);
internal delegate bool SendMouseButtonFn(string button, bool down, int screenX, int screenY);
internal delegate bool SendMouseWheelFn(int delta, bool horizontal, int screenX, int screenY);
internal delegate bool ResolvePointFn(MacroEvent e, out int screenX, out int screenY);

internal sealed class Player
{
    private readonly SendKeyFn sendKey;
    private readonly SendMouseMoveFn sendMove;
    private readonly SendMouseButtonFn sendButton;
    private readonly SendMouseWheelFn sendWheel;
    private readonly HashSet<int> heldKeys = new HashSet<int>();
    private readonly HashSet<string> heldButtons = new HashSet<string>();

    private List<MacroEvent> events = new List<MacroEvent>();
    private ResolvePointFn resolvePoint;
    private int index;
    private int loopIndex;
    private int loopCount = 1;
    private double speed = 1.0;
    private long baseNow;
    private bool playing;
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
    internal bool Failed { get { return failed; } }
    internal int CurrentIndex { get { return index; } }
    internal int CurrentLoop { get { return loopIndex; } }
    internal int TotalLoops { get { return loopCount; } }
    internal int LastPlayedIndex { get { return lastPlayedIndex; } }
    internal int TotalEvents { get { return events.Count; } }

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
        bool ok = true;
        if (releaseHeld) ok = ReleaseHeld();
        heldKeys.Clear();
        heldButtons.Clear();
        return ok;
    }

    internal bool EmergencyStop()
    {
        return Stop(true);
    }

    // Returns false when SendInput fails. When finished cleanly, IsPlaying becomes false.
    internal bool Tick(long nowMs)
    {
        if (!playing) return true;
        if (ticking) return true;
        ticking = true;
        try
        {
            while (playing && index < events.Count)
            {
                MacroEvent e = events[index];
                long due = baseNow + ScaledDelay(e.T);
                if (nowMs < due) return true;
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
            baseNow = nowMs;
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
                heldKeys.Add(e.Vk);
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

    private bool Resolve(MacroEvent e, out int screenX, out int screenY)
    {
        if (resolvePoint != null)
        {
            if (resolvePoint(e, out screenX, out screenY)) return true;
            // Fallback: treat stored coords as screen coords.
            screenX = e.X;
            screenY = e.Y;
            return true;
        }
        screenX = e.X;
        screenY = e.Y;
        return true;
    }

    private bool ReleaseHeld()
    {
        bool ok = true;
        foreach (int vk in new List<int>(heldKeys))
            if (!sendKey((ushort)vk, 0, false, false)) ok = false;
        heldKeys.Clear();
        foreach (string button in new List<string>(heldButtons))
            if (!sendButton(button, false, 0, 0)) ok = false;
        heldButtons.Clear();
        return ok;
    }

    private static string NormalizeButton(string button)
    {
        if (string.IsNullOrEmpty(button)) return "left";
        return button.ToLowerInvariant();
    }
}
