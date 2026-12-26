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
    private void BuildUi()
    {
        status.SetBounds(12, 8, WindowWidth - 24, 30);
        status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        UiTheme.StyleStatus(status, AppState.Idle);

        tabs.SetBounds(12, 44, WindowWidth - 24, CollapsedHeight - 54);
        tabs.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        tabs.Font = UiTheme.BodyBold;
        TabPage homeTab = new TabPage("  主页  ");
        TabPage settingsTab = new TabPage("  设置  ");
        UiTheme.StyleTabPage(homeTab);
        UiTheme.StyleTabPage(settingsTab);
        tabs.TabPages.Add(homeTab);
        tabs.TabPages.Add(settingsTab);

        Label libLabel = new Label { Text = "脚本库", AutoSize = true, Location = new Point(8, 18) };
        UiTheme.StyleLabel(libLabel, true);
        scriptLibraryBox.DropDownStyle = ComboBoxStyle.DropDown;
        scriptLibraryBox.SetBounds(62, 14, 184, 28);
        scriptLibraryBox.Text = "untitled";
        UiTheme.StyleInput(scriptLibraryBox);
        scriptLibraryBox.SelectionChangeCommitted += delegate
        {
            if (refreshingUi) return;
            if (scriptLibraryBox.SelectedIndex >= 0) LoadSelectedLibraryScript();
        };
        scriptLibraryBox.Leave += delegate { SyncNameFromLibraryBox(); };
        Button loadScriptButton = new Button { Text = "加载", Location = new Point(254, 10), Size = new Size(58, 30) };
        loadScriptButton.Click += delegate { LoadSelectedLibraryScript(); };
        Button renameButton = new Button { Text = "重命名", Location = new Point(318, 10), Size = new Size(76, 30) };
        renameButton.Click += delegate { RenameScript(); };
        Button deleteScriptButton = new Button { Text = "删除", Location = new Point(464, 10), Size = new Size(54, 30) };
        deleteScriptButton.Click += delegate { DeleteSelectedScript(); };
        Button refreshLibButton = new Button { Text = "刷新", Location = new Point(400, 10), Size = new Size(58, 30) };
        refreshLibButton.Click += delegate { RefreshScriptLibrary(); };
        UiTheme.StyleButton(loadScriptButton, ButtonRole.Ghost);
        UiTheme.StyleButton(renameButton, ButtonRole.Ghost);
        UiTheme.StyleButton(deleteScriptButton, ButtonRole.Ghost);
        UiTheme.StyleButton(refreshLibButton, ButtonRole.Ghost);

        var runGroup = new GroupBox
        {
            Text = "录制与播放",
            Bounds = new Rectangle(10, 50, 508, 100)
        };
        UiTheme.StyleGroup(runGroup);
        recordButton.SetBounds(14, 22, 137, 32);
        recordButton.Click += delegate { StartRecording(); };
        stopButton.SetBounds(159, 22, 137, 32);
        stopButton.Click += delegate { StopAll(); };
        UiTheme.StyleButton(recordButton, ButtonRole.Primary);
        UiTheme.StyleButton(stopButton, ButtonRole.Normal);
        playButton.SetBounds(14, 60, 137, 32);
        playButton.Click += delegate { StartPlayback(); };
        panicButton.SetBounds(159, 60, 137, 32);
        panicButton.Click += delegate { EmergencyStop(); };
        UiTheme.StyleButton(playButton, ButtonRole.Success);
        UiTheme.StyleButton(panicButton, ButtonRole.Danger);
        recordButton.Font = stopButton.Font = playButton.Font = panicButton.Font = UiTheme.Title;

        Label loopsLabel = new Label { Text = "循环", AutoSize = true, Location = new Point(310, 30) };
        UiTheme.StyleLabel(loopsLabel, true);
        loopsBox.SetBounds(350, 26, 72, 26);
        loopsBox.Minimum = 0;
        loopsBox.Maximum = 9999;
        loopsBox.Value = 1;
        UiTheme.StyleInput(loopsBox);
        Label loopsHint = new Label { Text = "0 = 无限", AutoSize = true, Location = new Point(430, 30) };
        UiTheme.StyleLabel(loopsHint, true);
        Label speedLabel = new Label { Text = "速度", AutoSize = true, Location = new Point(310, 68) };
        UiTheme.StyleLabel(speedLabel, true);
        speedBox.SetBounds(350, 64, 72, 26);
        speedBox.DecimalPlaces = 1;
        speedBox.Minimum = 0.5M;
        speedBox.Maximum = 5.0M;
        speedBox.Increment = 0.1M;
        speedBox.Value = 1.0M;
        UiTheme.StyleInput(speedBox);
        Label speedUnit = new Label { Text = "倍", AutoSize = true, Location = new Point(430, 68) };
        UiTheme.StyleLabel(speedUnit, true);
        runGroup.Controls.AddRange(new Control[]
        {
            recordButton, stopButton, playButton, panicButton, loopsLabel, loopsBox, loopsHint, speedLabel, speedBox, speedUnit
        });

        editButton.Text = "编辑步骤";
        editButton.SetBounds(0, 0, 96, 30);
        editButton.Click += delegate { ToggleEditor(); };
        Button saveButtonTop = new Button { Text = "保存", Location = new Point(104, 0), Size = new Size(64, 30) };
        saveButtonTop.Click += delegate { SaveScript(); };
        Button clearButtonTop = new Button { Text = "清空", Location = new Point(176, 0), Size = new Size(64, 30) };
        clearButtonTop.Click += delegate { ClearScript(); };
        UiTheme.StyleButton(editButton, ButtonRole.Primary);
        UiTheme.StyleButton(saveButtonTop, ButtonRole.Ghost);
        UiTheme.StyleButton(clearButtonTop, ButtonRole.Ghost);
        pickButton = new Button { Text = "取坐标", Location = new Point(248, 0), Size = new Size(90, 30) };
        pickButton.Click += delegate { StartPick("取屏幕坐标", CopyPickedPoint); };
        UiTheme.StyleButton(pickButton, ButtonRole.Ghost);
        cursorLabel.SetBounds(346, 7, 162, 20);
        cursorLabel.Text = "鼠标 X -, Y -";
        UiTheme.StyleLabel(cursorLabel, true);

        tools.Bounds = new Rectangle(10, 162, 508, 68);
        homeHint.SetBounds(10, 242, 508, 22);
        homeHint.AutoEllipsis = true;
        UiTheme.StyleLabel(homeHint, true);
        tools.Controls.AddRange(new Control[] { editButton, saveButtonTop, clearButtonTop, pickButton, cursorLabel });

        editorPanel.Visible = false;
        editorPanel.BackColor = UiTheme.Bg;
        editorPanel.SetBounds(10, EditorTop, 508, 286);

        homeTab.Controls.AddRange(new Control[]
        {
            libLabel, scriptLibraryBox, loadScriptButton, renameButton, deleteScriptButton, refreshLibButton,
            runGroup, tools, homeHint, editorPanel
        });

        var recordGroup = new GroupBox
        {
            Text = "录制选项",
            Bounds = new Rectangle(10, 12, 508, 96)
        };
        UiTheme.StyleGroup(recordGroup);
        Label recordHint = new Label { Text = "屏幕绝对：按屏幕位置回放。窗口相对：按当前前台窗口的位置回放。", AutoSize = true, Location = new Point(16, 66) };
        UiTheme.StyleLabel(recordHint, true);
        Label coordLabel = new Label { Text = "坐标", AutoSize = true, Location = new Point(16, 32) };
        UiTheme.StyleLabel(coordLabel, true);
        coordBox.DropDownStyle = ComboBoxStyle.DropDownList;
        coordBox.Items.AddRange(new object[] { "窗口相对", "屏幕绝对" });
        coordBox.SelectedIndex = 1;
        coordBox.SetBounds(56, 28, 150, 28);
        UiTheme.StyleInput(coordBox);
        coordBox.SelectedIndexChanged += delegate
        {
            if (refreshingUi) return;
            CoordMode next = coordBox.SelectedIndex == 1 ? CoordMode.Screen : CoordMode.Window;
            if (next == script.CoordMode) return;
            if (state != AppState.Idle || (script.Events.Exists(delegate(MacroEvent ev) { return MacroScript.HasPoint(ev.Type); }) &&
                MessageBox.Show(this, "切换后将按新模式解释已有坐标，不会自动转换数值。继续吗？", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes))
            { SyncUiFromScript(); return; }
            RememberEdit();
            script.CoordMode = next;
        };
        recordMoveBox.Text = "记录鼠标移动";
        recordMoveBox.SetBounds(254, 28, 180, 26);
        recordMoveBox.Checked = true;
        UiTheme.StyleCheckBox(recordMoveBox);
        recordMoveBox.CheckedChanged += delegate { recorder.RecordMouseMove = recordMoveBox.Checked; };
        recorder.RecordMouseMove = true;
        recordGroup.Controls.AddRange(new Control[]
        {
            recordHint, coordLabel, coordBox, recordMoveBox
        });

        var hotkeyGroup = new GroupBox
        {
            Text = "全局热键",
            Bounds = new Rectangle(10, 120, 508, 104)
        };
        UiTheme.StyleGroup(hotkeyGroup);
        Label recHk = new Label { Text = "录制", AutoSize = true, Location = new Point(16, 33) };
        UiTheme.StyleLabel(recHk, true);
        recordHotkeyBox.SetBounds(56, 29, 130, 28);
        Label stopHk = new Label { Text = "停止", AutoSize = true, Location = new Point(198, 33) };
        UiTheme.StyleLabel(stopHk, true);
        stopHotkeyBox.SetBounds(238, 29, 130, 28);
        Label playHk = new Label { Text = "播放", AutoSize = true, Location = new Point(16, 69) };
        UiTheme.StyleLabel(playHk, true);
        playHotkeyBox.SetBounds(56, 65, 130, 28);
        Label panicHk = new Label { Text = "紧急", AutoSize = true, Location = new Point(198, 69) };
        UiTheme.StyleLabel(panicHk, true);
        panicHotkeyBox.SetBounds(238, 65, 130, 28);
        Button applyHotkeysButton = new Button { Text = "应用热键", Location = new Point(394, 60), Size = new Size(98, 32) };
        applyHotkeysButton.Click += delegate { ApplyHotkeysFromBoxes(true); };
        UiTheme.StyleButton(applyHotkeysButton, ButtonRole.Primary);
        EventHandler recordingChanged = delegate { OnHotkeyRecordingChanged(); };
        recordHotkeyBox.RecordingChanged += recordingChanged;
        stopHotkeyBox.RecordingChanged += recordingChanged;
        playHotkeyBox.RecordingChanged += recordingChanged;
        panicHotkeyBox.RecordingChanged += recordingChanged;
        UiTheme.StyleInput(recordHotkeyBox);
        UiTheme.StyleInput(stopHotkeyBox);
        UiTheme.StyleInput(playHotkeyBox);
        UiTheme.StyleInput(panicHotkeyBox);
        hotkeyGroup.Controls.AddRange(new Control[]
        {
            recHk, recordHotkeyBox, stopHk, stopHotkeyBox, playHk, playHotkeyBox, panicHk, panicHotkeyBox, applyHotkeysButton
        });

        Label setHint = new Label
        {
            Text = "热键修改后点「应用热键」生效，并写入 KeyMacro.ini。",
            AutoSize = true,
            Location = new Point(12, 244)
        };
        UiTheme.StyleLabel(setHint, true);
        aboutButton.Text = "关于";
        aboutButton.SetBounds(434, 236, 84, 30);
        aboutButton.Click += delegate
        {
            using (AboutDialog dialog = new AboutDialog(this, delegate { return state == AppState.Idle; }))
                dialog.ShowDialog(this);
        };
        UiTheme.StyleButton(aboutButton, ButtonRole.Ghost);
        settingsTab.Controls.AddRange(new Control[] { recordGroup, hotkeyGroup, setHint, aboutButton });

        var stepsGroup = new GroupBox
        {
            Text = "脚本步骤",
            Size = new Size(514, 286), // 子控件按此尺寸计算锚定边距，必须先于 AddRange
            Dock = DockStyle.Fill
        };
        UiTheme.StyleGroup(stepsGroup);
        Label typeLabel = new Label { Text = "类型", AutoSize = true, Location = new Point(12, 24) };
        UiTheme.StyleLabel(typeLabel, true);
        typeFilterBox.DropDownStyle = ComboBoxStyle.DropDownList;
        typeFilterBox.Items.AddRange(new object[] { "全部类型", "键盘", "鼠标移动", "鼠标按键", "滚轮", "等待" });
        typeFilterBox.SelectedIndex = 0;
        typeFilterBox.SetBounds(48, 20, 108, 26);
        UiTheme.StyleInput(typeFilterBox);
        typeFilterBox.SelectedIndexChanged += delegate { RefreshEventList(); };
        Label searchLabel = new Label { Text = "搜索", AutoSize = true, Location = new Point(168, 24) };
        UiTheme.StyleLabel(searchLabel, true);
        searchBox.SetBounds(206, 20, 160, 26);
        UiTheme.StyleInput(searchBox);
        searchBox.TextChanged += delegate { RefreshEventList(); };
        filterCountLabel.SetBounds(380, 24, 120, 20);
        UiTheme.StyleLabel(filterCountLabel, true);

        stepList.View = View.Details;
        stepList.FullRowSelect = true;
        stepList.GridLines = false;
        stepList.HideSelection = false;
        stepList.MultiSelect = true;
        stepList.AllowDrop = true;
        stepList.OwnerDraw = true;
        stepList.SetBounds(16, 64, 326, 206);
        stepList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        stepList.Columns.Add("序号", 58);
        stepList.Columns.Add("间隔(ms)", 92);
        stepList.Columns.Add("坐标", 96);
        stepList.Columns.Add("动作", 200);
        UiTheme.StyleListView(stepList);
        stepList.ClientSizeChanged += delegate
        {
            int rest = stepList.ClientSize.Width - stepList.Columns[0].Width - stepList.Columns[1].Width - stepList.Columns[2].Width;
            stepList.Columns[3].Width = Math.Max(120, rest);
        };
        stepList.SelectedIndexChanged += delegate { LoadSelectedDelay(); };
        stepList.ItemDrag += StepList_ItemDrag;
        stepList.DragEnter += StepList_DragEnter;
        stepList.DragOver += StepList_DragOver;
        stepList.DragLeave += delegate { ClearDragVisuals(false); };
        stepList.DragDrop += StepList_DragDrop;
        stepList.KeyDown += StepList_KeyDown;
        stepList.MouseDoubleClick += StepList_MouseDoubleClick;
        ContextMenuStrip stepMenu = new ContextMenuStrip();
        ToolStripMenuItem pointMenuItem = new ToolStripMenuItem("点屏幕改坐标");
        pointMenuItem.Click += delegate { StartPickForSelected(); };
        ToolStripMenuItem typePointMenuItem = new ToolStripMenuItem("输入新坐标");
        typePointMenuItem.Click += delegate
        {
            int idx = GetSelectedEventIndex();
            if (idx >= 0) BeginInlineEdit(idx, true);
        };
        ToolStripMenuItem deleteMenuItem = new ToolStripMenuItem("删除此步骤");
        deleteMenuItem.Click += delegate { DeleteSelected(); };
        stepMenu.Items.Add(pointMenuItem);
        stepMenu.Items.Add(typePointMenuItem);
        stepMenu.Items.Add(new ToolStripSeparator());
        stepMenu.Items.Add(deleteMenuItem);
        stepMenu.Opening += delegate(object sender, CancelEventArgs e)
        {
            int count = stepList.SelectedItems.Count;
            if (state != AppState.Idle || count <= 0) { e.Cancel = true; return; }
            int idx = GetSelectedEventIndex();
            bool pointStep = count == 1 && idx >= 0 && idx < script.Events.Count && MacroScript.HasPoint(script.Events[idx].Type);
            pointMenuItem.Visible = pointStep;
            typePointMenuItem.Visible = pointStep;
            stepMenu.Items[2].Visible = pointStep;
            deleteMenuItem.Text = count > 1
                ? string.Format(CultureInfo.InvariantCulture, "删除选中的 {0} 个步骤", count)
                : "删除此步骤";
        };
        stepList.ContextMenuStrip = stepMenu;
        stepList.MouseDown += StepList_MouseDown;
        stepList.MouseMove += StepList_MouseMove;
        stepList.MouseUp += delegate { dragSelectAnchor = -1; };
        stepList.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var fill = new SolidBrush(UiTheme.InputBg)) e.Graphics.FillRectangle(fill, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, UiTheme.BodyBold, Rectangle.Inflate(e.Bounds, -3, 0),
                UiTheme.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        };
        stepList.DrawItem += StepList_DrawItem;
        stepList.DrawSubItem += StepList_DrawSubItem;
        stepList.InsertionMark.Color = UiTheme.Accent;

        var propGroup = new GroupBox
        {
            Text = "间隔(ms)",
            Location = new Point(352, 64),
            Size = new Size(146, 206),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Right
        };
        UiTheme.StyleGroup(propGroup);
        delayBox.SetBounds(12, 36, 126, 26);
        delayBox.Minimum = 0;
        delayBox.Maximum = 3600000;
        delayBox.Increment = 10;
        delayBox.Enabled = false;
        UiTheme.StyleInput(delayBox);
        delayBox.ValueChanged += delegate { ApplySelectedDelay(); };
        delayHint.Text = "双击步骤改间隔";
        delayHint.SetBounds(12, 68, 126, 20);
        UiTheme.StyleLabel(delayHint, true);
        Button upButton = new Button { Text = "上移", Location = new Point(12, 94), Size = new Size(58, 28) };
        upButton.Click += delegate { NudgeSelected(-1); };
        Button downButton = new Button { Text = "下移", Location = new Point(80, 94), Size = new Size(58, 28) };
        downButton.Click += delegate { NudgeSelected(1); };
        var deleteButton = new Button { Text = "删除步骤", Location = new Point(12, 130), Size = new Size(126, 28) };
        deleteButton.Click += delegate { DeleteSelected(); };
        Button collapseButton = new Button { Text = "收起编辑", Location = new Point(12, 166), Size = new Size(126, 28) };
        collapseButton.Click += delegate { SetEditorExpanded(false); };
        UiTheme.StyleButton(upButton, ButtonRole.Ghost);
        UiTheme.StyleButton(downButton, ButtonRole.Ghost);
        UiTheme.StyleButton(deleteButton, ButtonRole.Danger);
        UiTheme.StyleButton(collapseButton, ButtonRole.Normal);
        propGroup.Controls.AddRange(new Control[]
        {
            delayBox, delayHint, upButton, downButton, deleteButton, collapseButton
        });

        stepsGroup.Controls.AddRange(new Control[]
        {
            typeLabel, typeFilterBox, searchLabel, searchBox, filterCountLabel, stepList, propGroup
        });
        editorPanel.Controls.Add(stepsGroup);
        delayEdit.Visible = false;
        delayEdit.TextAlign = HorizontalAlignment.Right;
        UiTheme.StyleInput(delayEdit);
        delayEdit.KeyDown += DelayEdit_KeyDown;
        delayEdit.Leave += delegate { CommitDelayEdit(); };
        editorPanel.Controls.Add(delayEdit);

        Controls.Add(status);
        Controls.Add(tabs);
        Resize += delegate
        {
            if (delayEditIndex >= 0) CommitDelayEdit();
            if (editorExpanded) LayoutEditorPanel();
        };

        timer.Interval = 5;
        timer.Tick += delegate { OnTimerTick(); };
        RefreshScriptLibrary();
    }
}
