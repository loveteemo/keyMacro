using System;
using System.Runtime.InteropServices;

internal static class Native
{
    [DllImport("user32.dll")]
    internal static extern bool IsWindowEnabled(IntPtr hwnd);
    internal const int WhKeyboardLl = 13;
    internal const int WhMouseLl = 14;
    internal const int WmKeyDown = 0x100;
    internal const int WmKeyUp = 0x101;
    internal const int WmSysKeyDown = 0x104;
    internal const int WmSysKeyUp = 0x105;
    internal const int WmMouseMove = 0x200;
    internal const int WmLButtonDown = 0x201;
    internal const int WmLButtonUp = 0x202;
    internal const int WmRButtonDown = 0x204;
    internal const int WmRButtonUp = 0x205;
    internal const int WmMButtonDown = 0x207;
    internal const int WmMButtonUp = 0x208;
    internal const int WmMouseWheel = 0x20A;
    internal const int WmMouseHWheel = 0x20E;

    internal const uint LlkhfInjected = 0x10;
    internal const uint LlkhfLowerInjected = 0x02;
    internal const uint LlmhfInjected = 0x01;
    internal const uint LlmhfLowerInjected = 0x02;

    internal const uint InputKeyboard = 1;
    internal const uint InputMouse = 0;
    internal const uint KeyeventfExtendedkey = 0x0001;
    internal const uint KeyeventfKeyup = 0x0002;
    internal const uint KeyeventfScancode = 0x0008;
    internal const uint MouseeventfMove = 0x0001;
    internal const uint MouseeventfLeftdown = 0x0002;
    internal const uint MouseeventfLeftup = 0x0004;
    internal const uint MouseeventfRightdown = 0x0008;
    internal const uint MouseeventfRightup = 0x0010;
    internal const uint MouseeventfMiddledown = 0x0020;
    internal const uint MouseeventfMiddleup = 0x0040;
    internal const uint MouseeventfWheel = 0x0800;
    internal const uint MouseeventfHwheel = 0x1000;
    internal const uint MouseeventfAbsolute = 0x8000;
    internal const uint MouseeventfVirtualdesk = 0x4000;

    // 传给鼠标按键发送函数的哨兵坐标：表示只按下/弹起，不移动光标。
    internal const int NoMoveCoord = int.MinValue;

    internal const int SmXvirtualscreen = 76;
    internal const int SmYvirtualscreen = 77;
    internal const int SmCxvirtualscreen = 78;
    internal const int SmCyvirtualscreen = 79;

    internal const int WmHotkey = 0x0312;

    internal delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        internal int X;
        internal int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardHookData
    {
        internal uint VirtualKey;
        internal uint ScanCode;
        internal uint Flags;
        internal uint Time;
        internal UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseHookData
    {
        internal Point Point;
        internal uint MouseData;
        internal uint Flags;
        internal uint Time;
        internal UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardInput
    {
        internal ushort VirtualKey;
        internal ushort ScanCode;
        internal uint Flags;
        internal uint Time;
        internal UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseInput
    {
        internal int X;
        internal int Y;
        internal uint MouseData;
        internal uint Flags;
        internal uint Time;
        internal UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct InputData
    {
        [FieldOffset(0)] internal MouseInput Mouse;
        [FieldOffset(0)] internal KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Input
    {
        internal uint Type;
        internal InputData Data;
    }

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ScreenToClient(IntPtr window, ref Point point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ClientToScreen(IntPtr window, ref Point point);

    [DllImport("user32.dll")]
    internal static extern int GetSystemMetrics(int index);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern IntPtr GetModuleHandle(string name);

    [DllImport("user32.dll")]
    internal static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetAncestor(IntPtr window, uint flags);

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    internal const uint GaRoot = 2;

    // 低级钩子必须带本进程模块句柄。传空句柄时，部分系统只在本窗口处于前台时才回调。
    internal static IntPtr HookModule()
    {
        try
        {
            using (System.Diagnostics.Process process = System.Diagnostics.Process.GetCurrentProcess())
            {
                System.Diagnostics.ProcessModule module = process.MainModule;
                if (module != null && !string.IsNullOrEmpty(module.ModuleName))
                {
                    IntPtr handle = GetModuleHandle(module.ModuleName);
                    if (handle != IntPtr.Zero) return handle;
                }
            }
        }
        catch (System.ComponentModel.Win32Exception) { }
        catch (InvalidOperationException) { }
        return GetModuleHandle(null);
    }

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint SendInput(uint count, Input[] inputs, int size);

    internal static bool ScreenToClientPoint(IntPtr window, int screenX, int screenY, out int clientX, out int clientY)
    {
        Point point = new Point { X = screenX, Y = screenY };
        if (!ScreenToClient(window, ref point))
        {
            clientX = screenX;
            clientY = screenY;
            return false;
        }
        clientX = point.X;
        clientY = point.Y;
        return true;
    }

    internal static bool ClientToScreenPoint(IntPtr window, int clientX, int clientY, out int screenX, out int screenY)
    {
        Point point = new Point { X = clientX, Y = clientY };
        if (!ClientToScreen(window, ref point))
        {
            screenX = clientX;
            screenY = clientY;
            return false;
        }
        screenX = point.X;
        screenY = point.Y;
        return true;
    }

    internal static void ToAbsolute(int screenX, int screenY, out int absX, out int absY)
    {
        int originX = GetSystemMetrics(SmXvirtualscreen);
        int originY = GetSystemMetrics(SmYvirtualscreen);
        int width = GetSystemMetrics(SmCxvirtualscreen);
        int height = GetSystemMetrics(SmCyvirtualscreen);
        if (width <= 0) width = 1;
        if (height <= 0) height = 1;
        absX = (int)Math.Round((screenX - originX) * 65535.0 / (width - 1));
        absY = (int)Math.Round((screenY - originY) * 65535.0 / (height - 1));
        if (absX < 0) absX = 0;
        if (absY < 0) absY = 0;
        if (absX > 65535) absX = 65535;
        if (absY > 65535) absY = 65535;
    }

    internal static bool SendKey(ushort virtualKey, ushort scanCode, bool extended, bool down)
    {
        int size = Marshal.SizeOf(typeof(Input));
        if (scanCode != 0)
        {
            Input scan = new Input();
            scan.Type = InputKeyboard;
            scan.Data.Keyboard.VirtualKey = 0;
            scan.Data.Keyboard.ScanCode = scanCode;
            scan.Data.Keyboard.Flags = KeyeventfScancode |
                (extended ? KeyeventfExtendedkey : 0u) |
                (down ? 0u : KeyeventfKeyup);
            if (SendInput(1, new Input[] { scan }, size) == 1) return true;
        }
        Input input = new Input();
        input.Type = InputKeyboard;
        input.Data.Keyboard.VirtualKey = virtualKey;
        input.Data.Keyboard.ScanCode = scanCode;
        input.Data.Keyboard.Flags =
            (extended ? KeyeventfExtendedkey : 0u) |
            (down ? 0u : KeyeventfKeyup);
        return SendInput(1, new Input[] { input }, size) == 1;
    }

    internal static bool SendMouseMoveAbsolute(int screenX, int screenY)
    {
        int absX, absY;
        ToAbsolute(screenX, screenY, out absX, out absY);
        Input input = new Input();
        input.Type = InputMouse;
        input.Data.Mouse.X = absX;
        input.Data.Mouse.Y = absY;
        input.Data.Mouse.Flags = MouseeventfMove | MouseeventfAbsolute | MouseeventfVirtualdesk;
        return SendInput(1, new Input[] { input }, Marshal.SizeOf(typeof(Input))) == 1;
    }

    internal static bool SendMouseButton(string button, bool down, int screenX, int screenY)
    {
        // 紧急释放时只发按键事件，光标停在原地。
        bool moveFirst = !(screenX == NoMoveCoord && screenY == NoMoveCoord);
        if (moveFirst && !SendMouseMoveAbsolute(screenX, screenY)) return false;
        uint flags;
        switch ((button ?? "left").ToLowerInvariant())
        {
            case "right": flags = down ? MouseeventfRightdown : MouseeventfRightup; break;
            case "middle": flags = down ? MouseeventfMiddledown : MouseeventfMiddleup; break;
            default: flags = down ? MouseeventfLeftdown : MouseeventfLeftup; break;
        }
        Input input = new Input();
        input.Type = InputMouse;
        input.Data.Mouse.Flags = flags;
        return SendInput(1, new Input[] { input }, Marshal.SizeOf(typeof(Input))) == 1;
    }

    internal static bool SendMouseWheel(int delta, bool horizontal, int screenX, int screenY)
    {
        if (!SendMouseMoveAbsolute(screenX, screenY)) return false;
        Input input = new Input();
        input.Type = InputMouse;
        input.Data.Mouse.MouseData = unchecked((uint)delta);
        input.Data.Mouse.Flags = horizontal ? MouseeventfHwheel : MouseeventfWheel;
        return SendInput(1, new Input[] { input }, Marshal.SizeOf(typeof(Input))) == 1;
    }
}
