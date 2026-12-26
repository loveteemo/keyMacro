using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class MainForm
{
    private bool previewOnly;

    internal void CheckWorkspace()
    {
        var card = recordButton.Parent as System.Windows.Forms.GroupBox;
        if (card == null || panicButton.Parent != card || playButton.Parent != card || stopButton.Parent != card
            || panicButton.Size != playButton.Size || tabs.TabCount != 3 || homeHint.Text.Length == 0)
            throw new InvalidOperationException("Classic layout incomplete");
        if (System.Environment.GetEnvironmentVariable("KEYMACRO_PREVIEW") == "1")
        {
            previewOnly = true;
            ShowInTaskbar = false;
            StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            Location = new System.Drawing.Point(-10000, -10000);
            UpdateStatus();
            Show();
            foreach (System.Windows.Forms.TabPage page in tabs.TabPages)
            {
                tabs.SelectedTab = page;
                using (var image = new System.Drawing.Bitmap(Width, Height))
                {
                    DrawToBitmap(image, new System.Drawing.Rectangle(0, 0, Width, Height));
                    image.Save("dist/classic-" + tabs.SelectedIndex + ".png");
                }
            }
            tabs.SelectedIndex = 0;
            SetEditorExpanded(true);
            ClientSize = new System.Drawing.Size(660, 666);
            LayoutEditorPanel();
            using (var image = new System.Drawing.Bitmap(Width, Height))
            {
                DrawToBitmap(image, new System.Drawing.Rectangle(0, 0, Width, Height));
                image.Save("dist/classic-editor.png");
            }
            Hide();
            SetEditorExpanded(false);
        }
        using (var bitmap = new System.Drawing.Bitmap(card.Width, card.Height))
            card.DrawToBitmap(bitmap, card.ClientRectangle);
        // 只操作内存中的等待动作和模拟播放器，不安装钩子，不写入脚本库。
        script.ClearEvents();
        SetEditorExpanded(true);
        InsertSteps(new[] { new MacroEvent { Type = MacroEventType.Wait, DelayMs = 1000 } });
        if (!dirty || stepList.Items.Count != 1) throw new InvalidOperationException("insert step");
        Restore(undo, redo);
        if (script.Events.Count != 0 || stepList.Items.Count != 0) throw new InvalidOperationException("undo");
        Restore(redo, undo);
        if (script.Events.Count != 1 || stepList.Items.Count != 1) throw new InvalidOperationException("redo");
        countdown.Value = 3;
        lockWindow.Checked = false;
        string error;
        if (!TryStartPlayback(out error) || !TryStartPlayback(out error) || state != AppState.Idle)
            throw new InvalidOperationException("cancel countdown");
        countdown.Value = 0;
        if (!TryStartPlayback(out error) || !TryStartPlayback(out error) || !player.IsPaused ||
            !TryStartPlayback(out error) || player.IsPaused) throw new InvalidOperationException("pause hotkey");
        StopAll();
        if (!recordButton.Enabled || !scriptLibraryBox.Enabled) throw new InvalidOperationException("idle controls");
    }
}

internal static partial class Program
{
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
    }

    private static int SelfTest(string report)
    {
        try
        {
            Check(Marshal.SizeOf(typeof(Native.Input)) == (IntPtr.Size == 8 ? 40 : 28), "Win32 INPUT ABI");
            Check(AppUpdate.CompareVersion("0.1.8", "0.1.7") > 0 && AppUpdate.CompareVersion("0.1.7", "0.1.10") < 0, "version compare");
            UpdateInfo updateParsed;
            string parseError;
            Check(AppUpdate.TryParseLatest(
                "{\"code\":0,\"msg\":\"success\",\"data\":{\"version\":\"0.1.9\",\"release_notes\":\"修复\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\",\"file_url\":\"https://blog.loveteemo.com/web/software/updateDownload?id=1\"}}",
                out updateParsed, out parseError) && updateParsed.Version == "0.1.9" && updateParsed.Notes == "修复", "update json parse");
            Check(AppUpdate.AllowedDownloadUrl("https://blog.loveteemo.com/web/software/updateDownload?id=1"), "update url allowed");
            Check(!AppUpdate.AllowedDownloadUrl("https://example.com/web/software/updateDownload?id=1"), "update url rejected");

            MacroScript script = new MacroScript
            {
                Name = "demo",
                CoordMode = CoordMode.Window
            };
            script.Events.Add(new MacroEvent { T = 0, Type = MacroEventType.KeyDown, Vk = 90, Scan = 44 });
            script.Events.Add(new MacroEvent { T = 80, Type = MacroEventType.KeyUp, Vk = 90, Scan = 44 });
            script.Events.Add(new MacroEvent { T = 120, Type = MacroEventType.Move, X = 400, Y = 300 });
            script.Events.Add(new MacroEvent { T = 160, Type = MacroEventType.MouseDown, Button = "left", X = 400, Y = 300 });
            script.Events.Add(new MacroEvent { T = 200, Type = MacroEventType.MouseUp, Button = "left", X = 400, Y = 300 });
            script.Events.Add(new MacroEvent { T = 240, Type = MacroEventType.Wheel, Delta = 120, X = 400, Y = 300 });

            string json = script.ToJson();
            MacroScript loaded = MacroScript.FromJson(json);
            Check(loaded.Name == "demo", "json name");
            Check(loaded.CoordMode == CoordMode.Window, "json coordMode");
            Check(loaded.Events.Count == 6, "json event count");
            Check(!json.Contains("targetProcess"), "json has no process binding");
            MacroScript legacy = MacroScript.FromJson(
                "{\"version\":1,\"name\":\"old\",\"coordMode\":\"screen\",\"targetProcess\":\"DNF\",\"events\":[]}");
            Check(legacy.Name == "old" && legacy.CoordMode == CoordMode.Screen && legacy.Events.Count == 0,
                "legacy targetProcess ignored");
            Check(loaded.Events[0].Type == MacroEventType.KeyDown && loaded.Events[0].Vk == 90, "json keyDown");
            Check(loaded.Events[3].Button == "left" && loaded.Events[3].X == 400, "json mouseDown");
            Check(loaded.Events[5].Delta == 120, "json wheel");
            Check(json.Contains("\"delay\": 80") && json.IndexOf("\"t\":", StringComparison.Ordinal) < 0, "json stores interval ms");
            Check(json.Contains("第1行 键盘按下 Z") && json.Contains("鼠标左键按下"), "json event text");
            Check(loaded.Events[0].T == 0 && loaded.Events[1].T == 80 && loaded.Events[2].T == 120, "delay rebuilds timeline");
            MacroScript stretched = MacroScript.FromJson(json.Replace("\"delay\": 80", "\"delay\": 500"));
            Check(stretched.Events[1].T == 500 && stretched.Events[2].T == 540, "one delay edit shifts later steps");
            MacroScript oldT = MacroScript.FromJson(
                "{\"version\":1,\"name\":\"old\",\"coordMode\":\"screen\",\"events\":[" +
                "{\"t\":0,\"type\":\"keyDown\",\"vk\":65},{\"t\":500,\"type\":\"keyUp\",\"vk\":65}]}");
            Check(oldT.Events[1].T == 500 && oldT.GetDelay(1) == 500, "legacy absolute t still loads");

            MacroScript clickScript = new MacroScript();
            clickScript.Events.Add(new MacroEvent { T = 0, Type = MacroEventType.KeyDown, Vk = 65 });
            clickScript.Events.Add(new MacroEvent { T = 10, Type = MacroEventType.MouseDown, Button = "left", X = 10, Y = 20 });
            clickScript.Events.Add(new MacroEvent { T = 20, Type = MacroEventType.MouseUp, Button = "left", X = 10, Y = 20 });
            Check(!clickScript.SetPoint(0, 1, 2), "key step has no point");
            Check(clickScript.SetPoint(1, 300, 400) && clickScript.Events[2].X == 300 && clickScript.Events[2].Y == 400,
                "click partner follows new point");
            clickScript.Events[2].X = 999;
            Check(!clickScript.SetPoint(1, 5, 6) && clickScript.Events[2].X == 999, "drag release keeps its point");
            int px, py;
            Check(MacroScript.TryParsePoint("300, 400", out px, out py) && px == 300 && py == 400, "parse point");
            Check(MacroScript.TryParsePoint("（-5，12）", out px, out py) && px == -5 && py == 12, "parse point full-width");
            Check(!MacroScript.TryParsePoint("300", out px, out py), "parse point rejects one number");

            Check(script.GetDelay(0) == 0 && script.GetDelay(1) == 80, "delay from absolute t");
            script.SetDelay(1, 200);
            Check(script.GetDelay(1) == 200 && script.Events[1].T == 200, "set delay updates timestamp");
            Check(script.Events[2].T == 240, "later events shift with delay");
            MacroEventType secondType = script.Events[1].Type;
            script.MoveEvent(1, 0);
            Check(script.Events[0].Type == secondType, "move event reorders");
            Check(script.GetDelay(0) == 200, "moved step keeps its delay");
            int beforeRemove = script.Events.Count;
            script.RemoveEvent(0);
            Check(script.Events.Count == beforeRemove - 1, "remove event");
            // restore a compact script for later file IO
            script.ClearEvents();
            script.Events.Add(new MacroEvent { T = 0, Type = MacroEventType.KeyDown, Vk = 90, Scan = 44 });
            script.Events.Add(new MacroEvent { T = 80, Type = MacroEventType.KeyUp, Vk = 90, Scan = 44 });
            script.Events.Add(new MacroEvent { T = 120, Type = MacroEventType.Move, X = 400, Y = 300 });
            script.Events.Add(new MacroEvent { T = 160, Type = MacroEventType.MouseDown, Button = "left", X = 400, Y = 300 });
            script.Events.Add(new MacroEvent { T = 200, Type = MacroEventType.MouseUp, Button = "left", X = 400, Y = 300 });
            script.Events.Add(new MacroEvent { T = 240, Type = MacroEventType.Wheel, Delta = 120, X = 400, Y = 300 });

            string temp = Path.Combine(Path.GetTempPath(), "keymacro-selftest-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                script.SaveFile(temp);
                MacroScript fromDisk = MacroScript.LoadFile(temp);
                Check(fromDisk.Events.Count == 6 && fromDisk.Name == "demo", "file roundtrip");
                long gap = fromDisk.GetDelay(1);
                fromDisk.InsertEvents(1, new[] { new MacroEvent { Type = MacroEventType.Wait, DelayMs = 500 } });
                Check(fromDisk.GetDelay(1) == 500 && fromDisk.GetDelay(2) == gap, "insert keeps gaps");
                fromDisk.SetDelays(new[] { 0, 1 }, 120);
                fromDisk.SaveFile(temp);
                MacroScript edited = MacroScript.LoadFile(temp);
                Check(edited.Events[1].Type == MacroEventType.Wait && edited.Events[1].T == 240 && edited.GetDelay(2) == gap, "wait and batch delay");
                Check(MacroScript.LoadFile(temp + ".bak").Events.Count == 6, "previous script preserved");
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
                File.Delete(temp + ".bak");
            }

            HotkeyCombo parsed;
            Check(HotkeyCombo.TryParse("Ctrl+Shift+F8", out parsed) &&
                parsed.VirtualKey == 0x77 && (parsed.Modifiers & HotkeyCombo.ModControl) != 0 &&
                (parsed.Modifiers & HotkeyCombo.ModShift) != 0, "hotkey parse");
            Check(parsed.ToDisplay() == "Ctrl+Shift+F8", "hotkey display");

            Recorder recorder = new Recorder();
            recorder.SetHotkeys(
                new HotkeyCombo(HotkeyCombo.ModControl, 0x75),
                new HotkeyCombo(HotkeyCombo.ModControl, 0x76),
                new HotkeyCombo(HotkeyCombo.ModControl, 0x77),
                new HotkeyCombo(HotkeyCombo.ModControl, 0x78));
            Check(recorder.Start(CoordMode.Screen, IntPtr.Zero), "recorder starts");
            Check(!recorder.Start(CoordMode.Screen, IntPtr.Zero), "duplicate record start ignored");
            // bare F6 is not the control hotkey (Ctrl+F6 is), so it should record
            Check(recorder.ProcessKeyboardForTest(Native.WmKeyDown, 0x75, 0, false, false, 0), "bare F6 still recorded");
            Check(recorder.Count == 1, "bare F6 stored");
            recorder.Stop();
            recorder.Start(CoordMode.Screen, IntPtr.Zero);
            Check(recorder.ProcessKeyboardForTest(Native.WmKeyDown, 0x41, 30, false, true, 10) == false, "injected ignored");
            Check(recorder.Count == 0, "injected not stored");
            Check(recorder.ProcessKeyboardForTest(Native.WmKeyDown, 0x41, 30, false, false, 20), "keyDown captured");
            Check(recorder.ProcessKeyboardForTest(Native.WmKeyUp, 0x41, 30, false, false, 50), "keyUp captured");
            Check(recorder.ProcessMouseForTest(Native.WmMouseMove, 10, 20, 0, false, 60), "move captured");
            Check(recorder.ProcessMouseForTest(Native.WmLButtonDown, 10, 20, 0, true, 80), "injected mouse click captured");
            List<MacroEvent> captured = recorder.Stop();
            Check(captured.Count == 4, "recorder event count");
            Check(captured[0].T == 0 && captured[1].T == 30, "recorder relative timestamps");
            Check(captured[3].Type == MacroEventType.MouseDown, "mouse click kept despite injected flag");

            // 停止录制时仍按着的键会补一条带了 scan/ext 的 KeyUp。
            recorder.Start(CoordMode.Screen, IntPtr.Zero);
            Check(recorder.ProcessKeyboardForTest(Native.WmKeyDown, 0x41, 30, true, false, 100), "held key down captured");
            List<MacroEvent> autoRelease = recorder.Stop();
            Check(autoRelease.Count == 2, "held key auto released on stop");
            Check(autoRelease[1].Type == MacroEventType.KeyUp && autoRelease[1].Vk == 0x41 &&
                autoRelease[1].Scan == 30 && autoRelease[1].Ext, "auto release keeps scan and ext");

            List<string> sent = new List<string>();
            Player player = new Player(
                delegate(ushort vk, ushort scan, bool ext, bool down)
                {
                    sent.Add("k" + vk + (down ? "+" : "-"));
                    return true;
                },
                delegate(int x, int y)
                {
                    sent.Add("m" + x + "," + y);
                    return true;
                },
                delegate(string button, bool down, int x, int y)
                {
                    sent.Add("b" + button + (down ? "+" : "-"));
                    return true;
                },
                delegate(int delta, bool horizontal, int x, int y)
                {
                    sent.Add("w" + delta);
                    return true;
                });

            List<MacroEvent> playEvents = new List<MacroEvent>();
            playEvents.Add(new MacroEvent { T = 0, Type = MacroEventType.KeyDown, Vk = 90, Scan = 44 });
            playEvents.Add(new MacroEvent { T = 100, Type = MacroEventType.KeyUp, Vk = 90, Scan = 44 });
            playEvents.Add(new MacroEvent { T = 200, Type = MacroEventType.Move, X = 1, Y = 2 });
            player.Configure(playEvents, 1, 2.0, null);
            Check(player.ScaledDelay(100) == 50, "speed scaling");
            player.Start(1000);
            Check(player.IsPlaying, "player started");
            Check(player.Tick(1000) && sent.Count == 1 && sent[0] == "k90+", "first key immediate");
            Check(player.Tick(1049) && sent.Count == 1, "wait scaled delay");
            Check(player.Tick(1050) && sent.Count == 2 && sent[1] == "k90-", "second key at half delay");
            Check(player.Tick(1100) && sent.Count == 3 && sent[2] == "m1,2", "move played");
            Check(!player.IsPlaying, "single loop finished");

            sent.Clear();
            List<MacroEvent> delayed = new List<MacroEvent>();
            delayed.Add(new MacroEvent { T = 1000, Type = MacroEventType.KeyDown, Vk = 65 });
            delayed.Add(new MacroEvent { T = 1100, Type = MacroEventType.KeyUp, Vk = 65 });
            player.Configure(delayed, 1, 1.0, null);
            player.Start(0);
            Check(player.Tick(999) && sent.Count == 0, "leading delay waits");
            Check(player.Tick(1000) && sent.Count == 1 && player.LastPlayedIndex == 0, "leading delay fires");
            Check(player.Tick(1100) && sent.Count == 2 && !player.IsPlaying, "full script finishes");

            sent.Clear();
            player.Configure(playEvents, 2, 1.0, null);
            player.LoopDelayMs = 0;
            player.Start(0);
            player.Tick(0);
            player.Tick(100);
            player.Tick(200);
            Check(player.IsPlaying && player.CurrentLoop == 1, "loop continues");
            player.Tick(200);
            player.Tick(300);
            player.Tick(400);
            Check(!player.IsPlaying && sent.Count == 6, "two loops completed");

            sent.Clear();
            List<MacroEvent> hold = new List<MacroEvent>();
            hold.Add(new MacroEvent { T = 0, Type = MacroEventType.KeyDown, Vk = 65, Scan = 30 });
            hold.Add(new MacroEvent { T = 1000, Type = MacroEventType.KeyUp, Vk = 65, Scan = 30 });
            player.Configure(hold, 0, 1.0, null);
            player.Start(0);
            player.Tick(0);
            Check(player.IsPlaying && sent[0] == "k65+", "infinite loop key down");
            Check(player.EmergencyStop() && !player.IsPlaying, "emergency stop");
            Check(sent.Count >= 2 && sent[sent.Count - 1] == "k65-", "emergency releases key");

            Player failing = new Player(
                delegate { return false; },
                delegate { return true; },
                delegate { return true; },
                delegate { return true; });
            failing.Configure(hold, 1, 1.0, null);
            failing.Start(0);
            Check(!failing.Tick(0) && failing.Failed && !failing.IsPlaying, "send failure stops");

            // 紧急停止时鼠标按键只弹起、不移动光标：按钮回调收到 NoMoveCoord 哨兵。
            List<string> moveCalls = new List<string>();
            List<string> buttonCalls = new List<string>();
            List<string> keyCalls = new List<string>();
            Player stub = new Player(
                delegate(ushort vk, ushort scan, bool ext, bool down)
                {
                    keyCalls.Add("k" + vk + (scan == 0 ? "" : "/" + scan) + (ext ? "e" : "") + (down ? "+" : "-"));
                    return true;
                },
                delegate(int x, int y)
                {
                    moveCalls.Add(x + "," + y);
                    return true;
                },
                delegate(string button, bool down, int x, int y)
                {
                    buttonCalls.Add(button + (down ? "+" : "-") + "@" + x + "," + y);
                    return true;
                },
                delegate { return true; });

            List<MacroEvent> mouseHold = new List<MacroEvent>();
            mouseHold.Add(new MacroEvent { T = 0, Type = MacroEventType.KeyDown, Vk = 0x11, Scan = 29, Ext = true });
            mouseHold.Add(new MacroEvent { T = 10, Type = MacroEventType.MouseDown, Button = "left", X = 500, Y = 600 });
            mouseHold.Add(new MacroEvent { T = 5000, Type = MacroEventType.MouseUp, Button = "left", X = 500, Y = 600 });
            stub.Configure(mouseHold, 0, 1.0, null);
            stub.LoopDelayMs = 0;
            stub.Start(0);
            Check(stub.Tick(0) && keyCalls.Count == 1 && keyCalls[0] == "k17/29e+", "key keeps scan and ext");
            Check(stub.Tick(10) && buttonCalls.Count == 1 && moveCalls.Count == 0, "mouse down presses without extra move");
            Check(stub.EmergencyStop(), "emergency stop with mouse held");
            Check(moveCalls.Count == 0, "emergency release does not move cursor");
            Check(buttonCalls.Count == 2 && buttonCalls[1] == "left-@" + Player.NoMoveCoord + "," + Player.NoMoveCoord,
                "emergency release uses no-move sentinel");
            Check(keyCalls.Count == 2 && keyCalls[1] == "k17/29e-", "key released with scan and ext");

            // 坐标解析失败直接终止，不再用原始坐标兜底。
            keyCalls.Clear();
            moveCalls.Clear();
            bool resolverCalled = false;
            Player badPoint = new Player(
                delegate { return true; },
                delegate(int x, int y) { moveCalls.Add(x + "," + y); return true; },
                delegate { return true; },
                delegate { return true; });
            List<MacroEvent> moveOnly = new List<MacroEvent>();
            moveOnly.Add(new MacroEvent { T = 0, Type = MacroEventType.Move, X = 100, Y = 200 });
            badPoint.Configure(moveOnly, 1, 1.0, delegate(MacroEvent e, out int sx, out int sy)
            {
                resolverCalled = true;
                sx = 0;
                sy = 0;
                return false;
            });
            badPoint.Start(0);
            bool resolverTick = badPoint.Tick(0);
            Check(resolverCalled && !resolverTick && badPoint.Failed && !badPoint.IsPlaying, "resolver failure stops playback");
            Check(moveCalls.Count == 0, "resolver failure sends nothing");

            // 暂停：释放按住的键（不动鼠标），恢复后补齐按键并把时间轴往后推。
            keyCalls.Clear();
            buttonCalls.Clear();
            moveCalls.Clear();
            Player pausable = new Player(
                delegate(ushort vk, ushort scan, bool ext, bool down) { keyCalls.Add("k" + vk + (down ? "+" : "-")); return true; },
                delegate(int x, int y) { moveCalls.Add(x + "," + y); return true; },
                delegate(string button, bool down, int x, int y)
                {
                    buttonCalls.Add(button + (down ? "+" : "-") + "@" + x + "," + y);
                    return true;
                },
                delegate { return true; });
            List<MacroEvent> pauseScript = new List<MacroEvent>();
            pauseScript.Add(new MacroEvent { T = 0, Type = MacroEventType.KeyDown, Vk = 65, Scan = 30 });
            pauseScript.Add(new MacroEvent { T = 50, Type = MacroEventType.Move, X = 3, Y = 4 });
            pauseScript.Add(new MacroEvent { T = 100, Type = MacroEventType.MouseDown, Button = "left", X = 7, Y = 8 });
            pauseScript.Add(new MacroEvent { T = 1000, Type = MacroEventType.KeyUp, Vk = 65, Scan = 30 });
            pauseScript.Add(new MacroEvent { T = 1100, Type = MacroEventType.MouseUp, Button = "left", X = 7, Y = 8 });
            pausable.Configure(pauseScript, 1, 1.0, null);
            pausable.LoopDelayMs = 0;
            pausable.Start(0);
            Check(pausable.Tick(0) && keyCalls.Count == 1, "pause test key down");
            Check(pausable.Tick(100) && buttonCalls.Count == 1, "pause test mouse down");
            Check(pausable.Pause(100) && pausable.IsPaused, "pause accepted");
            Check(keyCalls.Count == 2 && keyCalls[1] == "k65-", "pause releases key");
            Check(buttonCalls[1] == "left-@" + Player.NoMoveCoord + "," + Player.NoMoveCoord, "pause releases button without moving");
            Check(moveCalls.Count == 1, "pause keeps cursor still");
            Check(pausable.Tick(600) && keyCalls.Count == 2, "paused playback sends nothing");
            Check(!pausable.Pause(600), "pause twice rejected");
            Check(pausable.Resume(500) && !pausable.IsPaused, "resume accepted");
            Check(keyCalls.Count == 3 && keyCalls[2] == "k65+", "resume re-presses key");
            Check(buttonCalls.Count == 3 && buttonCalls[2] == "left+@" + Player.NoMoveCoord + "," + Player.NoMoveCoord,
                "resume re-presses button without moving");
            Check(pausable.Tick(1399) && keyCalls.Count == 3, "resume shifts timeline");
            Check(pausable.Tick(1400) && keyCalls.Count == 4 && keyCalls[3] == "k65-", "resume key up at shifted time");
            Check(pausable.Tick(1500) && !pausable.IsPlaying && buttonCalls.Count == 4, "resume script finishes");

            // 循环间隔：上一轮结束后等 LoopDelayMs 再开始下一轮。
            keyCalls.Clear();
            Player loopDelayed = new Player(
                delegate(ushort vk, ushort scan, bool ext, bool down) { keyCalls.Add("k" + vk + (down ? "+" : "-")); return true; },
                delegate { return true; },
                delegate { return true; },
                delegate { return true; });
            List<MacroEvent> oneStep = new List<MacroEvent>();
            oneStep.Add(new MacroEvent { T = 0, Type = MacroEventType.KeyDown, Vk = 65, Scan = 30 });
            loopDelayed.Configure(oneStep, 2, 1.0, null);
            loopDelayed.LoopDelayMs = 200;
            Check(loopDelayed.LoopDelayMs == 200, "loop delay setter");
            loopDelayed.Start(0);
            Check(loopDelayed.Tick(0) && keyCalls.Count == 1, "loop delay round one");
            Check(loopDelayed.Tick(150) && keyCalls.Count == 1 && loopDelayed.IsPlaying, "loop delay still waiting");
            Check(loopDelayed.Tick(200) && keyCalls.Count == 3, "loop delay starts round two");
            Check(!loopDelayed.IsPlaying && keyCalls[2] == "k65-", "loop delay second round finished and released");
            loopDelayed.LoopDelayMs = -5;
            Check(loopDelayed.LoopDelayMs == 0, "loop delay clamps negative");

            keyCalls.Clear();
            loopDelayed.TargetReady = delegate { return false; };
            loopDelayed.Start(0);
            Check(!loopDelayed.Tick(0) && keyCalls.Count == 0 && !loopDelayed.IsPlaying, "window guard blocks keyboard");

            using (MainForm form = new MainForm(new Player(
                delegate { return true; },
                delegate { return true; },
                delegate { return true; },
                delegate { return true; })))
            {
                form.ScriptForTest.ClearEvents();
                form.ScriptForTest.Events.Add(new MacroEvent { T = 0, Type = MacroEventType.KeyDown, Vk = 90 });
                form.ScriptForTest.Events.Add(new MacroEvent { T = 10, Type = MacroEventType.KeyUp, Vk = 90 });
                form.TriggerHotkeyForTest(1); // record
                string recordError;
                form.TryStartRecording(out recordError);
                form.TriggerHotkeyForTest(4); // panic
                Check(form.StateForTest == AppState.Idle, "panic leaves idle");
                form.CheckWorkspace();
            }

            File.WriteAllText(report,
                "PASS: INPUT ABI, JSON roundtrip, delay edit, reorder, remove, file IO, hotkey parse, hotkey skip, injected ignore, " +
                "recorder timing, duplicate record guard, auto key release, speed scale, loops, loop delay, emergency release without move, " +
                "send failure, resolver failure, pause/resume, focus guard, backup, wait, batch delay, editor undo/redo, playback controls, classic UI and group rendering.\r\n");
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(report, "FAIL: " + ex.ToString());
            return 1;
        }
    }
}
