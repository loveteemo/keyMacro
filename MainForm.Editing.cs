using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal sealed partial class MainForm
{
    private readonly List<MacroScript> undo = new List<MacroScript>();
    private readonly List<MacroScript> redo = new List<MacroScript>();
    private readonly List<MacroEvent> copied = new List<MacroEvent>();
    private bool dirty;

    private void MarkClean()
    {
        dirty = false;
        Text = "KeyMacro " + Program.Version + " · 按键精灵";
    }

    private void ResetHistory()
    {
        undo.Clear(); redo.Clear(); MarkClean();
    }

    private void PushHistory(List<MacroScript> history)
    {
        history.Add(script.Clone());
        int count = 0;
        for (int i = history.Count - 1; i >= 0; i--)
        {
            count += history[i].Events.Count;
            if (i < history.Count - 1 && (count > 200000 || history.Count - i > 30))
            { history.RemoveRange(0, i + 1); break; }
        }
        if (!dirty) Text += " *";
        dirty = true;
    }

    private void RememberEdit()
    {
        PushHistory(undo);
        redo.Clear();
    }

    private void Restore(List<MacroScript> from, List<MacroScript> to)
    {
        if (state != AppState.Idle || from.Count == 0) return;
        PushHistory(to);
        string name = script.Name;
        script = from[from.Count - 1];
        script.Name = name;
        from.RemoveAt(from.Count - 1);
        SyncUiFromScript();
    }

    private bool AllowReplace()
    {
        if (delayEditIndex >= 0) CommitDelayEdit();
        if (!dirty) return true;
        var choice = MessageBox.Show(this, "脚本「" + script.Name + "」有未保存的修改。\r\n是：保存后继续　否：放弃修改　取消：返回", Text,
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button3);
        if (choice != DialogResult.Yes) return choice == DialogResult.No;
        // 下拉选中新文件时，不能用新文件的名称保存旧脚本。
        refreshingUi = true;
        scriptLibraryBox.Text = script.Name;
        refreshingUi = false;
        return SaveScript();
    }

    private void NewScript()
    {
        if (state != AppState.Idle || !AllowReplace()) return;
        int n = 1;
        string name;
        do { name = "新脚本" + n++; } while (File.Exists(AppSettings.ScriptPath(name)));
        script = new MacroScript { Name = name, CoordMode = script.CoordMode };
        currentPath = null;
        ResetHistory();
        ClearFilters();
        SyncUiFromScript();
        scriptLibraryBox.Focus(); scriptLibraryBox.SelectAll();
    }

    private void ClearFilters()
    {
        typeFilterBox.SelectedIndex = 0;
        searchBox.Clear();
    }

    private void InsertSteps(IList<MacroEvent> items)
    {
        if (items.Count == 0 || state != AppState.Idle) return;
        int at = editorExpanded ? GetSelectedEventIndex() : -1;
        at = at < 0 ? script.Events.Count : at + 1;
        RememberEdit();
        script.InsertEvents(at, items);
        ClearFilters();
        if (!editorExpanded) SetEditorExpanded(true); else RefreshEventList();
        SelectEventIndex(at);
        UpdateStatus();
    }

    private void CopySteps(bool cut)
    {
        if (stepList.SelectedItems.Count == 0) return;
        copied.Clear();
        foreach (ListViewItem row in stepList.SelectedItems)
        {
            int i = GetEventIndex(row);
            var e = script.Events[i].Clone();
            e.DelayMs = script.GetDelay(i); e.DelaySet = true;
            copied.Add(e);
        }
        if (cut) DeleteSelected();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (state == AppState.Idle && !suspendGlobalHotkeys && !delayEdit.Focused && !searchBox.Focused && !scriptLibraryBox.Focused)
        {
            if (keys == (Keys.Control | Keys.Z)) { Restore(undo, redo); return true; }
            if (keys == (Keys.Control | Keys.Y)) { Restore(redo, undo); return true; }
            if (keys == (Keys.Control | Keys.S)) { SaveScript(); return true; }
            if (stepList.Focused)
            {
                if (keys == (Keys.Control | Keys.C)) { CopySteps(false); return true; }
                if (keys == (Keys.Control | Keys.X)) { CopySteps(true); return true; }
                if (keys == (Keys.Control | Keys.V)) { InsertSteps(copied); return true; }
            }
        }
        return base.ProcessCmdKey(ref msg, keys);
    }

    private static Form EditDialog(string title, int height)
    {
        var f = new Form { Text = title, StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
            FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(340, height) };
        UiTheme.ApplyForm(f);
        var ok = ActionButton(f, "确定", 148, height - 44, 80, delegate { f.DialogResult = DialogResult.OK; });
        UiTheme.StyleButton(ok, ButtonRole.Primary);
        f.AcceptButton = ok;
        f.CancelButton = ActionButton(f, "取消", 236, height - 44, 80, delegate { f.DialogResult = DialogResult.Cancel; });
        return f;
    }

    private void BatchDelay()
    {
        if (state != AppState.Idle) return;
        if (!editorExpanded) SetEditorExpanded(true);
        var indices = new List<int>();
        foreach (ListViewItem row in stepList.SelectedItems) indices.Add(GetEventIndex(row));
        if (indices.Count == 0) { status.Text = "请先在列表中用 Ctrl 或 Shift 选择步骤"; return; }
        using (var f = EditDialog("修改 " + indices.Count + " 步的间隔", 110))
        {
            var ms = Number(3600000);
            Field(f, "统一间隔（毫秒）", ms, 18);
            if (f.ShowDialog(this) != DialogResult.OK) return;
            RememberEdit();
            script.SetDelays(indices, (long)ms.Value);
            RefreshEventList();
        }
    }

    private void AddAction()
    {
        if (state != AppState.Idle) return;
        using (var f = EditDialog("添加到选中步骤之后 · 未选中则追加", 280))
        {
            var type = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            type.Items.AddRange(new object[] { "等待", "按键 / 组合键", "鼠标移动", "左键单击", "右键单击", "左键双击", "滚轮向上", "滚轮向下" });
            UiTheme.StyleInput(type);
            Field(f, "动作", type, 15);
            var ms = Number(3600000); ms.Value = 100;
            Field(f, "执行前等待（毫秒）", ms, 56);
            var key = new HotkeyBox { Combo = new HotkeyCombo(0, (int)Keys.A) };
            Field(f, "按下所需按键", key, 97);
            var x = Number(100000); x.Minimum = -100000;
            var y = Number(100000); y.Minimum = -100000;
            string mode = script.CoordMode == CoordMode.Screen ? "屏幕" : "窗口";
            Field(f, mode + " X", x, 138); Field(f, mode + " Y", y, 179);
            type.SelectedIndexChanged += delegate { key.Enabled = type.SelectedIndex == 1; x.Enabled = y.Enabled = type.SelectedIndex >= 2; };
            type.SelectedIndex = 0;
            if (f.ShowDialog(this) != DialogResult.OK) return;
            var events = new List<MacroEvent>();
            int action = type.SelectedIndex;
            if (action == 0) events.Add(new MacroEvent { Type = MacroEventType.Wait });
            else if (action == 1)
            {
                var keys = new List<int>();
                uint mods = key.Combo.Modifiers;
                if ((mods & HotkeyCombo.ModControl) != 0) keys.Add(0x11);
                if ((mods & HotkeyCombo.ModShift) != 0) keys.Add(0x10);
                if ((mods & HotkeyCombo.ModAlt) != 0) keys.Add(0x12);
                if ((mods & HotkeyCombo.ModWin) != 0) keys.Add(0x5B);
                keys.Add(key.Combo.VirtualKey);
                foreach (int vk in keys) events.Add(new MacroEvent { Type = MacroEventType.KeyDown, Vk = vk });
                keys.Reverse();
                foreach (int vk in keys) events.Add(new MacroEvent { Type = MacroEventType.KeyUp, Vk = vk, DelayMs = 30 });
            }
            else
            {
                var point = new MacroEvent { X = (int)x.Value, Y = (int)y.Value, Button = action == 4 ? "right" : "left" };
                if (action == 2) { point.Type = MacroEventType.Move; events.Add(point); }
                else if (action >= 6) { point.Type = MacroEventType.Wheel; point.Delta = action == 6 ? 120 : -120; events.Add(point); }
                else for (int i = 0; i < (action == 5 ? 2 : 1); i++)
                {
                    point.Type = MacroEventType.MouseDown; point.DelayMs = 70; events.Add(point.Clone());
                    point.Type = MacroEventType.MouseUp; point.DelayMs = 30; events.Add(point.Clone());
                }
            }
            events[0].DelayMs = (long)ms.Value;
            InsertSteps(events);
        }
    }
}
