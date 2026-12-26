using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

internal enum CoordMode
{
    Window,
    Screen
}

internal enum MacroEventType
{
    KeyDown,
    KeyUp,
    Move,
    MouseDown,
    MouseUp,
    Wheel,
    Wait
}

internal sealed class MacroEvent
{
    internal long T;
    internal MacroEventType Type;
    internal int Vk;
    internal ushort Scan;
    internal bool Ext;
    internal int X;
    internal int Y;
    internal string Button;
    internal int Delta;
    internal bool Horizontal;
    internal bool DelaySet;
    internal long DelayMs;

    internal MacroEvent Clone()
    {
        return new MacroEvent
        {
            T = T,
            Type = Type,
            Vk = Vk,
            Scan = Scan,
            Ext = Ext,
            X = X,
            Y = Y,
            Button = Button,
            Delta = Delta,
            Horizontal = Horizontal,
            DelaySet = DelaySet,
            DelayMs = DelayMs
        };
    }

    internal string Summary()
    {
        return DisplayText();
    }

    internal string DisplayText()
    {
        switch (Type)
        {
            case MacroEventType.KeyDown:
                return "键盘按下 " + KeyName(Vk) + (Ext ? " (扩展)" : "");
            case MacroEventType.KeyUp:
                return "键盘弹起 " + KeyName(Vk) + (Ext ? " (扩展)" : "");
            case MacroEventType.Move:
                return string.Format(CultureInfo.InvariantCulture, "鼠标移动 ({0}, {1})", X, Y);
            case MacroEventType.MouseDown:
                return string.Format(CultureInfo.InvariantCulture, "鼠标{0}按下 ({1}, {2})", ButtonLabel(Button), X, Y);
            case MacroEventType.MouseUp:
                return string.Format(CultureInfo.InvariantCulture, "鼠标{0}弹起 ({1}, {2})", ButtonLabel(Button), X, Y);
            case MacroEventType.Wheel:
                return string.Format(CultureInfo.InvariantCulture, "鼠标滚轮 {0}{1} ({2}, {3})",
                    Delta, Horizontal ? " 横向" : "", X, Y);
            case MacroEventType.Wait:
                // 纯延时步骤：不产生任何输入，只占用时间轴（间隔就是左边的间隔列）
                return "等待（纯延时）";
            default:
                return Type.ToString();
        }
    }

    internal static string StepLabel(int index, MacroEvent e)
    {
        return "第" + (index + 1).ToString(CultureInfo.InvariantCulture) + "行 " + e.DisplayText();
    }

    private static string ButtonLabel(string button)
    {
        if (string.Equals(button, "right", StringComparison.OrdinalIgnoreCase)) return "右键";
        if (string.Equals(button, "middle", StringComparison.OrdinalIgnoreCase)) return "中键";
        return "左键";
    }

    private static string KeyName(int vk)
    {
        if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
        if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
        if (vk >= 0x70 && vk <= 0x7B) return "F" + (vk - 0x6F);
        switch (vk)
        {
            case 0x08: return "Backspace";
            case 0x09: return "Tab";
            case 0x0D: return "Enter";
            case 0x10: return "Shift";
            case 0x11: return "Ctrl";
            case 0x12: return "Alt";
            case 0x1B: return "Esc";
            case 0x20: return "空格";
            case 0x25: return "←";
            case 0x26: return "↑";
            case 0x27: return "→";
            case 0x28: return "↓";
            case 0x2E: return "Delete";
            default: return "VK_" + vk.ToString(CultureInfo.InvariantCulture);
        }
    }
}

internal sealed class MacroScript
{
    internal int Version = 1;
    internal string Name = "untitled";
    internal CoordMode CoordMode = CoordMode.Screen;
    internal readonly List<MacroEvent> Events = new List<MacroEvent>();

    internal MacroScript Clone()
    {
        MacroScript copy = new MacroScript
        {
            Version = Version,
            Name = Name,
            CoordMode = CoordMode
        };
        foreach (MacroEvent item in Events) copy.Events.Add(item.Clone());
        return copy;
    }

    internal void ClearEvents() { Events.Clear(); }

    internal static bool HasPoint(MacroEventType type)
    {
        return type == MacroEventType.Move || type == MacroEventType.MouseDown ||
            type == MacroEventType.MouseUp || type == MacroEventType.Wheel;
    }

    // 改按下/弹起的坐标时，同一次点击的另一半若原本在同一点，一起改，避免回放变成拖拽。
    internal bool SetPoint(int index, int x, int y)
    {
        if (index < 0 || index >= Events.Count || !HasPoint(Events[index].Type)) return false;
        MacroEvent e = Events[index];
        int oldX = e.X, oldY = e.Y;
        e.X = x;
        e.Y = y;
        int partner = FindClickPartner(index);
        if (partner < 0 || Events[partner].X != oldX || Events[partner].Y != oldY) return false;
        Events[partner].X = x;
        Events[partner].Y = y;
        return true;
    }

    internal static bool TryParsePoint(string text, out int x, out int y)
    {
        x = 0;
        y = 0;
        string[] parts = (text ?? "")
            .Replace('，', ',').Replace('(', ' ').Replace(')', ' ').Replace('（', ' ').Replace('）', ' ')
            .Split(new char[] { ',', ' ', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) return false;
        return int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x)
            && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out y);
    }

    internal int FindClickPartner(int index)
    {
        if (index < 0 || index >= Events.Count) return -1;
        MacroEvent e = Events[index];
        string button = e.Button ?? "left";
        if (e.Type == MacroEventType.MouseDown)
        {
            for (int j = index + 1; j < Events.Count; j++)
            {
                MacroEvent c = Events[j];
                if (!string.Equals(c.Button ?? "left", button, StringComparison.OrdinalIgnoreCase)) continue;
                if (c.Type == MacroEventType.MouseUp) return j;
                if (c.Type == MacroEventType.MouseDown) return -1;
            }
        }
        else if (e.Type == MacroEventType.MouseUp)
        {
            for (int j = index - 1; j >= 0; j--)
            {
                MacroEvent c = Events[j];
                if (!string.Equals(c.Button ?? "left", button, StringComparison.OrdinalIgnoreCase)) continue;
                if (c.Type == MacroEventType.MouseDown) return j;
                if (c.Type == MacroEventType.MouseUp) return -1;
            }
        }
        return -1;
    }

    internal long GetDelay(int index)
    {
        if (index < 0 || index >= Events.Count) return 0;
        if (index == 0) return Math.Max(0, Events[0].T);
        return Math.Max(0, Events[index].T - Events[index - 1].T);
    }

    internal void SetDelay(int index, long delayMs)
    {
        if (index < 0 || index >= Events.Count) return;
        if (delayMs < 0) delayMs = 0;
        long old = GetDelay(index);
        long delta = delayMs - old;
        if (delta == 0) return;
        for (int i = index; i < Events.Count; i++)
            Events[i].T += delta;
        if (Events[0].T < 0)
        {
            long shift = -Events[0].T;
            for (int i = 0; i < Events.Count; i++) Events[i].T += shift;
        }
    }

    // 批量改间隔：一次性算好每步的间隔再重排时间轴，避免逐条改时后面的步骤被反复平移。
    internal void SetDelays(IList<int> indices, long delayMs)
    {
        if (indices == null || indices.Count == 0 || Events.Count == 0) return;
        if (delayMs < 0) delayMs = 0;

        long[] delays = new long[Events.Count];
        for (int i = 0; i < Events.Count; i++) delays[i] = GetDelay(i);

        bool changed = false;
        for (int i = 0; i < indices.Count; i++)
        {
            int index = indices[i];
            if (index < 0 || index >= Events.Count || delays[index] == delayMs) continue;
            delays[index] = delayMs;
            changed = true;
        }
        if (!changed) return;

        long t = 0;
        for (int i = 0; i < Events.Count; i++)
        {
            t += delays[i];
            Events[i].T = t;
        }
    }

    // 在 index 处插入若干步骤，每项的 DelayMs 就是它与前一步的间隔；原有步骤的相对间隔保持不变。
    internal void InsertEvents(int index, IList<MacroEvent> items)
    {
        if (items == null || items.Count == 0) return;
        if (index < 0) index = 0;
        if (index > Events.Count) index = Events.Count;

        List<MacroEvent> inserted = new List<MacroEvent>(items.Count);
        List<long> insertedDelays = new List<long>(items.Count);
        long prevT = 0;
        for (int i = 0; i < items.Count; i++)
        {
            MacroEvent source = items[i];
            if (source == null) continue;
            // 优先用每项的 DelayMs；没设时退回按 T 的差值（兼容直接构造事件的调用方）。
            long delay = (source.DelaySet || source.DelayMs != 0) ? source.DelayMs : source.T - prevT;
            prevT = source.T;
            if (delay < 0) delay = 0;
            MacroEvent copy = source.Clone();
            copy.DelaySet = true;
            copy.DelayMs = delay;
            inserted.Add(copy);
            insertedDelays.Add(delay);
        }
        if (inserted.Count == 0) return;

        List<long> delays = new List<long>(Events.Count + inserted.Count);
        for (int i = 0; i < Events.Count; i++) delays.Add(GetDelay(i));
        Events.InsertRange(index, inserted);
        delays.InsertRange(index, insertedDelays);

        long t = 0;
        for (int i = 0; i < Events.Count; i++)
        {
            t += delays[i];
            Events[i].T = t;
        }
    }

    // Move so the item ends at finalIndex in the resulting list (0 .. Count-1).
    internal void MoveEvent(int from, int finalIndex)
    {
        if (from < 0 || from >= Events.Count) return;
        if (finalIndex < 0) finalIndex = 0;
        if (finalIndex >= Events.Count) finalIndex = Events.Count - 1;
        if (from == finalIndex) return;

        long[] delays = new long[Events.Count];
        for (int i = 0; i < Events.Count; i++) delays[i] = GetDelay(i);

        MacroEvent item = Events[from];
        long delay = delays[from];
        List<long> delayList = new List<long>(delays);
        Events.RemoveAt(from);
        delayList.RemoveAt(from);
        if (finalIndex > Events.Count) finalIndex = Events.Count;
        Events.Insert(finalIndex, item);
        delayList.Insert(finalIndex, delay);

        long t = 0;
        for (int i = 0; i < Events.Count; i++)
        {
            t += delayList[i];
            Events[i].T = t;
        }
    }

    internal void RemoveEvent(int index)
    {
        if (index < 0 || index >= Events.Count) return;
        long[] delays = new long[Events.Count];
        for (int i = 0; i < Events.Count; i++) delays[i] = GetDelay(i);
        Events.RemoveAt(index);
        if (Events.Count == 0) return;
        List<long> delayList = new List<long>(delays);
        delayList.RemoveAt(index);
        long t = 0;
        for (int i = 0; i < Events.Count; i++)
        {
            t += delayList[i];
            Events[i].T = t;
        }
    }

    internal string ToJson()
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("{\r\n");
        sb.AppendFormat(CultureInfo.InvariantCulture, "  \"version\": {0},\r\n", Version);
        sb.AppendFormat(CultureInfo.InvariantCulture, "  \"name\": {0},\r\n", JsonString(Name));
        sb.AppendFormat(CultureInfo.InvariantCulture, "  \"coordMode\": {0},\r\n", JsonString(CoordMode == CoordMode.Screen ? "screen" : "window"));
        sb.Append("  \"events\": [\r\n");
        for (int i = 0; i < Events.Count; i++)
        {
            MacroEvent e = Events[i];
            sb.Append("    {");
            sb.AppendFormat(CultureInfo.InvariantCulture, "\"delay\": {0}, \"text\": {1}, \"type\": {2}",
                GetDelay(i), JsonString(MacroEvent.StepLabel(i, e)), JsonString(TypeToString(e.Type)));
            switch (e.Type)
            {
                case MacroEventType.KeyDown:
                case MacroEventType.KeyUp:
                    sb.AppendFormat(CultureInfo.InvariantCulture, ", \"vk\": {0}, \"scan\": {1}, \"ext\": {2}",
                        e.Vk, e.Scan, e.Ext ? "true" : "false");
                    break;
                case MacroEventType.Move:
                    sb.AppendFormat(CultureInfo.InvariantCulture, ", \"x\": {0}, \"y\": {1}", e.X, e.Y);
                    break;
                case MacroEventType.MouseDown:
                case MacroEventType.MouseUp:
                    sb.AppendFormat(CultureInfo.InvariantCulture, ", \"button\": {0}, \"x\": {1}, \"y\": {2}",
                        JsonString(e.Button ?? "left"), e.X, e.Y);
                    break;
                case MacroEventType.Wheel:
                    sb.AppendFormat(CultureInfo.InvariantCulture, ", \"delta\": {0}, \"horizontal\": {1}, \"x\": {2}, \"y\": {3}",
                        e.Delta, e.Horizontal ? "true" : "false", e.X, e.Y);
                    break;
            }
            sb.Append("}");
            if (i + 1 < Events.Count) sb.Append(",");
            sb.Append("\r\n");
        }
        sb.Append("  ]\r\n");
        sb.Append("}\r\n");
        return sb.ToString();
    }

    internal static MacroScript FromJson(string json)
    {
        if (json == null) throw new ArgumentNullException("json");
        JsonReader reader = new JsonReader(json);
        reader.Expect('{');
        MacroScript script = new MacroScript();
        bool first = true;
        while (true)
        {
            reader.SkipWs();
            if (reader.Peek() == '}') { reader.Read(); break; }
            if (!first) reader.Expect(',');
            first = false;
            string key = reader.ReadString();
            reader.Expect(':');
            switch (key)
            {
                case "version":
                    script.Version = reader.ReadInt();
                    break;
                case "name":
                    script.Name = reader.ReadString();
                    break;
                case "coordMode":
                    script.CoordMode = string.Equals(reader.ReadString(), "screen", StringComparison.OrdinalIgnoreCase)
                        ? CoordMode.Screen : CoordMode.Window;
                    break;
                case "events":
                    reader.Expect('[');
                    bool firstEvent = true;
                    while (true)
                    {
                        reader.SkipWs();
                        if (reader.Peek() == ']') { reader.Read(); break; }
                        if (!firstEvent) reader.Expect(',');
                        firstEvent = false;
                        script.Events.Add(ReadEvent(reader));
                    }
                    ApplyStoredDelays(script);
                    break;
                default:
                    reader.SkipValue();
                    break;
            }
        }
        return script;
    }

    internal static MacroScript LoadFile(string path)
    {
        return FromJson(File.ReadAllText(path, Encoding.UTF8));
    }

    // 先写同目录临时文件再原子替换，写一半断电也不会把原脚本写坏；被替换的旧版本保留为同目录 .bak。
    internal void SaveFile(string path)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("脚本路径不能为空", "path");
        string full = Path.GetFullPath(path);
        string dir = Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(dir)) dir = ".";
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

        string temp = Path.Combine(dir, Path.GetRandomFileName() + ".tmp");
        string backup = full + ".bak";
        byte[] data = new UTF8Encoding(false).GetBytes(ToJson());
        try
        {
            using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true); // 落盘后再替换，避免替换成功但内容还在缓存里
            }

            if (!File.Exists(full))
            {
                File.Move(temp, full);
                return;
            }

            File.Replace(temp, full, backup, true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static MacroEvent ReadEvent(JsonReader reader)
    {
        reader.Expect('{');
        MacroEvent e = new MacroEvent { Button = "left" };
        bool first = true;
        while (true)
        {
            reader.SkipWs();
            if (reader.Peek() == '}') { reader.Read(); break; }
            if (!first) reader.Expect(',');
            first = false;
            string key = reader.ReadString();
            reader.Expect(':');
            switch (key)
            {
                case "t": e.T = reader.ReadLong(); break;
                case "delay":
                    e.DelayMs = reader.ReadLong();
                    if (e.DelayMs < 0) e.DelayMs = 0;
                    e.DelaySet = true;
                    break;
                case "type": e.Type = StringToType(reader.ReadString()); break;
                case "vk": e.Vk = reader.ReadInt(); break;
                case "scan": e.Scan = (ushort)reader.ReadInt(); break;
                case "ext": e.Ext = reader.ReadBool(); break;
                case "x": e.X = reader.ReadInt(); break;
                case "y": e.Y = reader.ReadInt(); break;
                case "button": e.Button = reader.ReadString(); break;
                case "delta": e.Delta = reader.ReadInt(); break;
                case "horizontal": e.Horizontal = reader.ReadBool(); break;
                default: reader.SkipValue(); break;
            }
        }
        return e;
    }

    // delay 是距上一步的毫秒。改一条只动这一步，后面的绝对时间在这里重算。
    // 旧文件只有 t（从起点算的绝对毫秒）时不进这里。
    private static void ApplyStoredDelays(MacroScript script)
    {
        bool any = false;
        for (int i = 0; i < script.Events.Count; i++)
        {
            if (script.Events[i].DelaySet) { any = true; break; }
        }
        if (!any) return;

        long acc = 0;
        long prevRaw = 0;
        for (int i = 0; i < script.Events.Count; i++)
        {
            MacroEvent e = script.Events[i];
            long raw = e.T;
            long gap = e.DelaySet ? e.DelayMs : Math.Max(0, raw - (i == 0 ? 0 : prevRaw));
            acc += gap;
            e.T = acc;
            prevRaw = raw;
        }
    }

    private static string TypeToString(MacroEventType type)
    {
        switch (type)
        {
            case MacroEventType.KeyDown: return "keyDown";
            case MacroEventType.KeyUp: return "keyUp";
            case MacroEventType.Move: return "move";
            case MacroEventType.MouseDown: return "mouseDown";
            case MacroEventType.MouseUp: return "mouseUp";
            case MacroEventType.Wheel: return "wheel";
            case MacroEventType.Wait: return "wait";
            default: return "unknown";
        }
    }

    private static MacroEventType StringToType(string value)
    {
        if (string.Equals(value, "keyDown", StringComparison.OrdinalIgnoreCase)) return MacroEventType.KeyDown;
        if (string.Equals(value, "keyUp", StringComparison.OrdinalIgnoreCase)) return MacroEventType.KeyUp;
        if (string.Equals(value, "move", StringComparison.OrdinalIgnoreCase)) return MacroEventType.Move;
        if (string.Equals(value, "mouseDown", StringComparison.OrdinalIgnoreCase)) return MacroEventType.MouseDown;
        if (string.Equals(value, "mouseUp", StringComparison.OrdinalIgnoreCase)) return MacroEventType.MouseUp;
        if (string.Equals(value, "wheel", StringComparison.OrdinalIgnoreCase)) return MacroEventType.Wheel;
        if (string.Equals(value, "wait", StringComparison.OrdinalIgnoreCase)) return MacroEventType.Wait;
        throw new FormatException("Unknown event type: " + value);
    }

    private static string JsonString(string value)
    {
        if (value == null) value = "";
        StringBuilder sb = new StringBuilder("\"");
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)c);
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}

internal sealed class JsonReader
{
    private readonly string text;
    private int index;

    internal JsonReader(string text)
    {
        this.text = text ?? "";
    }

    internal void SkipWs()
    {
        while (index < text.Length)
        {
            char c = text[index];
            if (c == ' ' || c == '\t' || c == '\r' || c == '\n') index++;
            else break;
        }
    }

    internal char Peek()
    {
        SkipWs();
        if (index >= text.Length) throw new FormatException("Unexpected end of JSON");
        return text[index];
    }

    internal char Read()
    {
        char c = Peek();
        index++;
        return c;
    }

    internal void Expect(char expected)
    {
        char c = Read();
        if (c != expected)
            throw new FormatException("Expected '" + expected + "' but found '" + c + "'");
    }

    internal string ReadString()
    {
        Expect('"');
        StringBuilder sb = new StringBuilder();
        while (index < text.Length)
        {
            char c = text[index++];
            if (c == '"') return sb.ToString();
            if (c == '\\')
            {
                if (index >= text.Length) throw new FormatException("Bad escape");
                char e = text[index++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (index + 4 > text.Length) throw new FormatException("Bad unicode escape");
                        int code = int.Parse(text.Substring(index, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        sb.Append((char)code);
                        index += 4;
                        break;
                    default:
                        throw new FormatException("Unknown escape \\" + e);
                }
            }
            else sb.Append(c);
        }
        throw new FormatException("Unterminated string");
    }

    internal int ReadInt()
    {
        return (int)ReadLong();
    }

    internal long ReadLong()
    {
        SkipWs();
        int start = index;
        if (index < text.Length && text[index] == '-') index++;
        while (index < text.Length && char.IsDigit(text[index])) index++;
        if (start == index || (text[start] == '-' && start + 1 == index))
            throw new FormatException("Expected number");
        return long.Parse(text.Substring(start, index - start), CultureInfo.InvariantCulture);
    }

    internal bool ReadBool()
    {
        SkipWs();
        if (Match("true")) return true;
        if (Match("false")) return false;
        throw new FormatException("Expected boolean");
    }

    internal void SkipValue()
    {
        SkipWs();
        char c = Peek();
        if (c == '"') { ReadString(); return; }
        if (c == '{')
        {
            Expect('{');
            bool first = true;
            while (true)
            {
                SkipWs();
                if (Peek() == '}') { Read(); return; }
                if (!first) Expect(',');
                first = false;
                ReadString();
                Expect(':');
                SkipValue();
            }
        }
        if (c == '[')
        {
            Expect('[');
            bool first = true;
            while (true)
            {
                SkipWs();
                if (Peek() == ']') { Read(); return; }
                if (!first) Expect(',');
                first = false;
                SkipValue();
            }
        }
        if (Match("true") || Match("false") || Match("null")) return;
        ReadLong();
        SkipWs();
        if (index < text.Length && text[index] == '.')
        {
            index++;
            while (index < text.Length && char.IsDigit(text[index])) index++;
        }
    }

    private bool Match(string literal)
    {
        SkipWs();
        if (index + literal.Length > text.Length) return false;
        if (string.Compare(text, index, literal, 0, literal.Length, StringComparison.Ordinal) != 0) return false;
        index += literal.Length;
        return true;
    }
}
