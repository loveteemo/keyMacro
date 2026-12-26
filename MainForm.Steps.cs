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
    private void ToggleEditor()
    {
        SetEditorExpanded(!editorExpanded);
    }

    private void SetEditorExpanded(bool expanded)
    {
        if (!expanded && delayEditIndex >= 0) CommitDelayEdit();
        editorExpanded = expanded;
        editorPanel.Visible = expanded;
        editButton.Text = expanded ? "收起步骤" : "编辑步骤";
        if (expanded)
        {
            var page = tabs.TabPages[0];
            page.AutoScroll = true;
            int available = Screen.FromControl(this).WorkingArea.Height - (Height - ClientSize.Height);
            if (!previewOnly && WindowState == FormWindowState.Normal)
            {
                ClientSize = new Size(Math.Max(660, ClientSize.Width), Math.Max(ClientSize.Height, Math.Min(available, 666)));
                Top = Math.Max(Screen.FromControl(this).WorkingArea.Top, Math.Min(Top, Screen.FromControl(this).WorkingArea.Bottom - Height));
            }
            LayoutEditorPanel();
            editorPanel.BringToFront();
            RefreshEventList();
        }
        else
        {
            tabs.TabPages[0].AutoScrollPosition = Point.Empty;
            tabs.TabPages[0].AutoScroll = false;
            ClientSize = new Size(WindowWidth, CollapsedHeight);
        }
    }

    private void LayoutEditorPanel()
    {
        if (!editorExpanded || editorPanel.Parent == null || WindowState == FormWindowState.Minimized) return;
        var page = tabs.TabPages[0];
        int top = homeHint.Bottom + 12;
        int width = page.ClientSize.Width - 2 * (tools.Left - page.AutoScrollPosition.X);
        int height = Math.Max(286, page.ClientSize.Height - (top - page.AutoScrollPosition.Y) - 12);
        editorPanel.SetBounds(tools.Left, top, width, height);
    }

    private void StepList_ItemDrag(object sender, ItemDragEventArgs e)
    {
        if (state != AppState.Idle || (Control.ModifierKeys & Keys.Alt) == 0) return;
        dragSelectAnchor = -1;
        ListViewItem item = e.Item as ListViewItem;
        if (item == null) return;
        dragEventIndex = GetEventIndex(item);
        dragHighlightIndex = item.Index;
        ApplyRowHighlight();
        stepList.DoDragDrop(item, DragDropEffects.Move);
        ClearDragVisuals(true);
    }

    private void StepList_DragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(ListViewItem))) e.Effect = DragDropEffects.Move;
        else e.Effect = DragDropEffects.None;
    }

    private void StepList_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(ListViewItem)) || dragEventIndex < 0)
        {
            e.Effect = DragDropEffects.None;
            return;
        }
        e.Effect = DragDropEffects.Move;
        Point point = stepList.PointToClient(new Point(e.X, e.Y));
        UpdateInsertionVisual(point);
    }

    private void StepList_DragDrop(object sender, DragEventArgs e)
    {
        if (state != AppState.Idle || dragEventIndex < 0) return;
        Point point = stepList.PointToClient(new Point(e.X, e.Y));
        UpdateInsertionVisual(point);

        int from = dragEventIndex;
        int mark = insertLineEventIndex;
        bool after = insertAfter;
        ClearDragVisuals(true);
        if (from < 0 || mark < 0) return;

        // Desired final index in the full list.
        int dest = after ? mark + 1 : mark;
        if (from < dest) dest--;
        if (dest < 0) dest = 0;
        if (dest >= script.Events.Count) dest = script.Events.Count - 1;
        if (from == dest) return;

        RememberEdit();
        script.MoveEvent(from, dest);
        RefreshEventList();
        SelectEventIndex(dest);
        UpdateStatus();
    }

    private void StepList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Delete) DeleteSelected();
    }

    private void StepList_DrawItem(object sender, DrawListViewItemEventArgs e)
    {
        e.DrawDefault = true;
    }

    private void StepList_DrawSubItem(object sender, DrawListViewSubItemEventArgs e)
    {
        e.DrawDefault = true;
        if (insertLineEventIndex < 0 || e.Item == null) return;
        int eventIndex = GetEventIndex(e.Item);
        if (eventIndex != insertLineEventIndex) return;
        if (e.ColumnIndex != 0) return;

        Rectangle bounds = e.Item.Bounds;
        int y = insertAfter ? bounds.Bottom - 2 : bounds.Top;
        using (Pen pen = new Pen(Color.DodgerBlue, 3f))
        {
            e.Graphics.DrawLine(pen, bounds.Left + 2, y, bounds.Right - 2, y);
        }
        using (Brush brush = new SolidBrush(Color.DodgerBlue))
        {
            Point[] arrow = insertAfter
                ? new Point[] { new Point(bounds.Left + 4, y - 5), new Point(bounds.Left + 14, y - 5), new Point(bounds.Left + 9, y + 1) }
                : new Point[] { new Point(bounds.Left + 4, y + 5), new Point(bounds.Left + 14, y + 5), new Point(bounds.Left + 9, y - 1) };
            e.Graphics.FillPolygon(brush, arrow);
        }
    }

    private void UpdateInsertionVisual(Point clientPoint)
    {
        ListViewItem target = stepList.GetItemAt(Math.Max(0, clientPoint.X), Math.Max(0, clientPoint.Y));
        if (target == null && stepList.Items.Count > 0)
        {
            ListViewItem last = stepList.Items[stepList.Items.Count - 1];
            if (clientPoint.Y >= last.Bounds.Bottom) target = last;
            else target = stepList.Items[0];
        }
        if (target == null)
        {
            insertLineEventIndex = -1;
            stepList.InsertionMark.Index = -1;
            stepList.Invalidate();
            return;
        }

        Rectangle rect = target.Bounds;
        bool after = clientPoint.Y > rect.Top + rect.Height / 2;
        int eventIndex = GetEventIndex(target);
        if (insertLineEventIndex != eventIndex || insertAfter != after)
        {
            insertLineEventIndex = eventIndex;
            insertAfter = after;
            stepList.InsertionMark.Index = target.Index;
            stepList.InsertionMark.AppearsAfterItem = after;
            ApplyRowHighlight(target.Index);
            stepList.Invalidate();
            status.Text = string.Format(CultureInfo.InvariantCulture,
                "● 拖拽中：源步骤 #{0} → 插入到步骤 #{1} {2}",
                dragEventIndex + 1, eventIndex + 1, after ? "之后" : "之前");
            status.ForeColor = Color.DodgerBlue;
        }
    }

    private void ApplyRowHighlight()
    {
        ApplyRowHighlight(-1);
    }

    private void ApplyRowHighlight(int dropListIndex)
    {
        for (int i = 0; i < stepList.Items.Count; i++)
        {
            ListViewItem item = stepList.Items[i];
            if (i == dragHighlightIndex) item.BackColor = dragSourceColor;
            else if (i == dropListIndex) item.BackColor = dropTargetColor;
            else item.BackColor = stepList.BackColor;
        }
    }

    private void ClearDragVisuals(bool resetDragIndex)
    {
        insertLineEventIndex = -1;
        insertAfter = false;
        dragHighlightIndex = -1;
        if (resetDragIndex) dragEventIndex = -1;
        stepList.InsertionMark.Index = -1;
        for (int i = 0; i < stepList.Items.Count; i++)
            stepList.Items[i].BackColor = stepList.BackColor;
        stepList.Invalidate();
    }

    private static int GetEventIndex(ListViewItem item)
    {
        if (item == null || !(item.Tag is int)) return -1;
        return (int)item.Tag;
    }

    private int GetSelectedEventIndex()
    {
        if (stepList.SelectedItems.Count == 0) return -1;
        return GetEventIndex(stepList.SelectedItems[0]);
    }

    private void SelectEventIndex(int eventIndex)
    {
        for (int i = 0; i < stepList.Items.Count; i++)
        {
            if (GetEventIndex(stepList.Items[i]) == eventIndex)
            {
                stepList.Items[i].Selected = true;
                stepList.EnsureVisible(i);
                LoadSelectedDelay();
                return;
            }
        }
    }

    private bool EventMatchesFilter(MacroEvent e, int index)
    {
        if (e == null) return false;
        int typeIndex = typeFilterBox.SelectedIndex;
        if (typeIndex == 1 && e.Type != MacroEventType.KeyDown && e.Type != MacroEventType.KeyUp) return false;
        if (typeIndex == 2 && e.Type != MacroEventType.Move) return false;
        if (typeIndex == 3 && e.Type != MacroEventType.MouseDown && e.Type != MacroEventType.MouseUp) return false;
        if (typeIndex == 5 && e.Type != MacroEventType.Wait) return false;
        if (typeIndex == 4 && e.Type != MacroEventType.Wheel) return false;

        string keyword = (searchBox.Text ?? "").Trim();
        if (keyword.Length == 0) return true;
        string text = MacroEvent.StepLabel(index, e);
        return text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0
            || e.Type.ToString().IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0
            || (e.Button != null && e.Button.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
            || e.Vk.ToString(CultureInfo.InvariantCulture) == keyword;
    }

    private void NudgeSelected(int delta)
    {
        if (state != AppState.Idle) return;
        int from = GetSelectedEventIndex();
        if (from < 0) return;
        int to = from + delta;
        if (to < 0 || to >= script.Events.Count) return;
        RememberEdit();
        script.MoveEvent(from, to);
        RefreshEventList();
        SelectEventIndex(to);
    }

    private void DeleteSelected()
    {
        if (state != AppState.Idle) return;
        if (delayEditIndex >= 0) { delayEditIndex = -1; editingPoint = false; delayEdit.Visible = false; }
        if (stepList.SelectedItems.Count == 0) return;
        List<int> indices = new List<int>();
        for (int i = 0; i < stepList.SelectedItems.Count; i++)
        {
            int idx = GetEventIndex(stepList.SelectedItems[i]);
            if (idx >= 0) indices.Add(idx);
        }
        if (indices.Count == 0) return;
        indices.Sort();
        RememberEdit();
        int first = indices[0];
        for (int i = indices.Count - 1; i >= 0; i--)
            script.RemoveEvent(indices[i]);
        RefreshEventList();
        if (script.Events.Count > 0)
            SelectEventIndex(Math.Min(first, script.Events.Count - 1));
        UpdateStatus();
    }

    private void StepList_MouseDown(object sender, MouseEventArgs e)
    {
        ListViewHitTestInfo hit = stepList.HitTest(e.X, e.Y);
        if (e.Button == MouseButtons.Right)
        {
            if (hit.Item != null && !hit.Item.Selected)
            {
                stepList.SelectedItems.Clear();
                hit.Item.Selected = true;
            }
            return;
        }
        if (e.Button == MouseButtons.Left && (Control.ModifierKeys & (Keys.Control | Keys.Shift | Keys.Alt)) == 0 && hit.Item != null)
            dragSelectAnchor = hit.Item.Index;
        else
            dragSelectAnchor = -1;
    }

    private void StepList_MouseMove(object sender, MouseEventArgs e)
    {
        if (dragSelectAnchor < 0 || (e.Button & MouseButtons.Left) == 0 || stepList.Items.Count == 0) return;
        int y = Math.Max(0, Math.Min(e.Y, stepList.ClientSize.Height - 1));
        ListViewHitTestInfo hit = stepList.HitTest(Math.Max(4, Math.Min(e.X, stepList.ClientSize.Width - 4)), y);
        if (hit.Item == null) return;
        int lo = Math.Min(dragSelectAnchor, hit.Item.Index);
        int hi = Math.Max(dragSelectAnchor, hit.Item.Index);
        stepList.BeginUpdate();
        for (int i = 0; i < stepList.Items.Count; i++)
            stepList.Items[i].Selected = (i >= lo && i <= hi);
        stepList.EndUpdate();
        hit.Item.EnsureVisible();
    }

    private void StepList_MouseDoubleClick(object sender, MouseEventArgs e)
    {
        if (state != AppState.Idle) return;
        ListViewHitTestInfo hit = stepList.HitTest(e.X, e.Y);
        if (hit.Item == null) return;
        int index = GetEventIndex(hit.Item);
        if (index < 0) return;
        bool onPoint = hit.Item.SubItems.Count > 2 && hit.Item.SubItems[2].Bounds.Contains(e.Location)
            && MacroScript.HasPoint(script.Events[index].Type);
        BeginInlineEdit(index, onPoint);
    }

    private void BeginInlineEdit(int index, bool point)
    {
        if (state != AppState.Idle || index < 0 || index >= script.Events.Count) return;
        if (delayEditIndex >= 0) CommitDelayEdit();
        ListViewItem item = null;
        for (int i = 0; i < stepList.Items.Count; i++)
        {
            if (GetEventIndex(stepList.Items[i]) == index)
            {
                item = stepList.Items[i];
                break;
            }
        }
        if (item == null || item.SubItems.Count < 3) return;
        MacroEvent target = script.Events[index];
        if (point && !MacroScript.HasPoint(target.Type)) point = false;
        item.EnsureVisible();
        Rectangle cell = item.SubItems[point ? 2 : 1].Bounds;
        Point local = editorPanel.PointToClient(stepList.PointToScreen(cell.Location));
        delayEditIndex = index;
        editingPoint = point;
        delayEdit.Text = point
            ? string.Format(CultureInfo.InvariantCulture, "{0}, {1}", target.X, target.Y)
            : script.GetDelay(index).ToString(CultureInfo.InvariantCulture);
        delayEdit.TextAlign = point ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        delayEdit.SetBounds(local.X, local.Y, Math.Max(cell.Width, point ? 96 : 64), Math.Max(cell.Height, 22));
        delayEdit.Visible = true;
        delayEdit.BringToFront();
        delayEdit.Focus();
        delayEdit.SelectAll();
        if (point)
        {
            status.Text = "● 输入新坐标（如 300, 400，可直接粘贴「取坐标」的结果），回车确认 · 右键可选「点屏幕改坐标」";
            status.ForeColor = UiTheme.Warn;
        }
    }

    private void StartPickForSelected()
    {
        int index = GetSelectedEventIndex();
        if (index < 0 || index >= script.Events.Count || !MacroScript.HasPoint(script.Events[index].Type)) return;
        MacroEvent target = script.Events[index];
        StartPick("修改第 " + (index + 1).ToString(CultureInfo.InvariantCulture) + " 行坐标",
            delegate(int x, int y) { EditEventPoint(target, x, y); });
    }

    private void DelayEdit_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            CommitDelayEdit();
        }
        else if (e.KeyCode == Keys.Escape)
        {
            e.SuppressKeyPress = true;
            delayEditIndex = -1;
            delayEdit.Visible = false;
            if (editingPoint)
            {
                editingPoint = false;
                UpdateStatus();
            }
        }
    }

    private void CommitDelayEdit()
    {
        if (delayEditIndex < 0) return;
        int index = delayEditIndex;
        string text = (delayEdit.Text ?? "").Trim();
        delayEditIndex = -1;
        delayEdit.Visible = false;
        if (editingPoint)
        {
            editingPoint = false;
            int px, py;
            if (index >= script.Events.Count) return;
            if (!MacroScript.TryParsePoint(text, out px, out py))
            {
                UpdateStatus();
                status.Text = "● 坐标格式不对，请输入像 300, 400 这样的两个数字";
                status.ForeColor = UiTheme.Danger;
                return;
            }
            ApplyEventPoint(index, px, py);
            return;
        }
        long value;
        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return;
        if (value < 0) value = 0;
        if (value > 3600000) value = 3600000;
        if (index >= script.Events.Count || script.GetDelay(index) == value) return;
        RememberEdit();
        script.SetDelay(index, value);
        for (int i = 0; i < stepList.Items.Count; i++)
        {
            if (GetEventIndex(stepList.Items[i]) == index)
            {
                stepList.Items[i].SubItems[1].Text = value.ToString(CultureInfo.InvariantCulture);
                break;
            }
        }
        SelectEventIndex(index);
    }

    private void LoadSelectedDelay()
    {
        refreshingUi = true;
        try
        {
            int selCount = stepList.SelectedItems.Count;
            if (selCount > 1)
            {
                delayBox.Enabled = false;
                delayBox.Value = 0;
                delayHint.Text = "已选 " + selCount.ToString(CultureInfo.InvariantCulture) + " 行";
                return;
            }
            int index = GetSelectedEventIndex();
            if (index < 0)
            {
                delayBox.Enabled = false;
                delayBox.Value = 0;
                delayHint.Text = "双击步骤改间隔";
                return;
            }
            delayBox.Enabled = state == AppState.Idle;
            long delay = script.GetDelay(index);
            if (delay > (long)delayBox.Maximum) delay = (long)delayBox.Maximum;
            delayBox.Value = delay;
            delayHint.Text = "第 " + (index + 1).ToString(CultureInfo.InvariantCulture) + " 行";
        }
        finally
        {
            refreshingUi = false;
        }
    }

    private void ApplySelectedDelay()
    {
        if (refreshingUi || state != AppState.Idle) return;
        int index = GetSelectedEventIndex();
        if (index < 0) return;
        if (script.GetDelay(index) == (long)delayBox.Value) return;
        RememberEdit();
        script.SetDelay(index, (long)delayBox.Value);
        RefreshEventList();
        SelectEventIndex(index);
    }

    private void RefreshEventList()
    {
        if (!editorExpanded) return;
        int selectedEvent = GetSelectedEventIndex();
        refreshingUi = true;
        stepList.BeginUpdate();
        rows.Clear();
        highlighted = null;
        stepList.Items.Clear();
        int shown = 0;
        int playingIndex = state == AppState.Playing ? player.LastPlayedIndex : -1;
        if (state == AppState.Playing && playingIndex < 0 && player.CurrentIndex < script.Events.Count)
            playingIndex = player.CurrentIndex; // 等待执行的第一步
        for (int i = 0; i < script.Events.Count; i++)
        {
            MacroEvent e = script.Events[i];
            if (!EventMatchesFilter(e, i)) continue;
            ListViewItem item = new ListViewItem((i + 1).ToString(CultureInfo.InvariantCulture));
            item.SubItems.Add(script.GetDelay(i).ToString(CultureInfo.InvariantCulture));
            item.SubItems.Add(MacroScript.HasPoint(e.Type)
                ? string.Format(CultureInfo.InvariantCulture, "({0}, {1})", e.X, e.Y)
                : "");
            item.SubItems.Add(MacroEvent.StepLabel(i, e));
            item.Tag = i;
            rows[i] = item;
            if (i == playingIndex) { item.BackColor = playStepColor; highlighted = item; }
            stepList.Items.Add(item);
            shown++;
        }
        stepList.EndUpdate();
        refreshingUi = false;

        bool filtering = typeFilterBox.SelectedIndex > 0 || (searchBox.Text ?? "").Trim().Length > 0;
        filterCountLabel.Text = filtering
            ? string.Format(CultureInfo.InvariantCulture, "显示 {0}/{1}", shown, script.Events.Count)
            : string.Format(CultureInfo.InvariantCulture, "共 {0} 步", script.Events.Count);

        if (selectedEvent >= 0) SelectEventIndex(selectedEvent);
        else if (stepList.Items.Count == 0) delayBox.Enabled = false;
    }
}
