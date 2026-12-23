using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal enum AppState
{
    Idle,
    Recording,
    Playing
}

internal sealed class MainForm : Form
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Recorder recorder = new Recorder();
    private readonly Player player;
    private readonly MacroScript script = new MacroScript();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly Native.HookProc keyboardHookProc;
    private readonly Native.HookProc mouseHookProc;

    private readonly Label status = new Label();
    private readonly TextBox nameBox = new TextBox();
    private readonly ComboBox coordBox = new ComboBox();
    private readonly NumericUpDown loopsBox = new NumericUpDown();
    private readonly NumericUpDown speedBox = new NumericUpDown();
    private readonly ListView stepList = new ListView();
    private readonly ComboBox typeFilterBox = new ComboBox();
    private readonly TextBox searchBox = new TextBox();
    private readonly Label filterCountLabel = new Label();
    private readonly NumericUpDown delayBox = new NumericUpDown();
    private readonly TextBox delayEdit = new TextBox();
    private readonly Label delayHint = new Label();
    private int delayEditIndex = -1;
    private int dragSelectAnchor = -1;
    private readonly Button recordButton = new Button();
    private readonly Button stopButton = new Button();
    private readonly Button playButton = new Button();
    private readonly Button panicButton = new Button();
    private readonly Button editButton = new Button();
    private readonly Button aboutButton = new Button();
    private readonly Label cursorLabel = new Label();
    private Action<int, int> pickHandler;
    private bool pickSwallowUp;
    private bool editingPoint;
    private readonly PickTip pickTip = new PickTip();
    private long pickTipHideAt;
    private Button pickButton;
    private int hookCursorX;
    private int hookCursorY;
    private long lastCursorLabelMs;
    private readonly HotkeyBox recordHotkeyBox = new HotkeyBox();
    private readonly HotkeyBox stopHotkeyBox = new HotkeyBox();
    private readonly HotkeyBox playHotkeyBox = new HotkeyBox();
    private readonly HotkeyBox panicHotkeyBox = new HotkeyBox();
    private readonly ComboBox scriptLibraryBox = new ComboBox();
    private readonly CheckBox recordMoveBox = new CheckBox();
    private readonly TabControl tabs = new TabControl();
    private readonly Panel editorPanel = new Panel();
    private readonly Label homeHint = new Label();
    private const int EditorTop = 220;
    private const int CollapsedHeight = 360;
    private readonly Color playStepColor = UiTheme.OkSoft;
    private bool editorExpanded;

    private IntPtr keyboardHook;
    private IntPtr mouseHook;
    private AppState state = AppState.Idle;
    private string currentPath;
    private bool refreshingUi;
    private long lastRecordStatusMs;
    private long playStartedMs;
    private int dragEventIndex = -1;
    private int dragHighlightIndex = -1;
    private int insertLineEventIndex = -1;
    private bool insertAfter;
    private readonly Color dragSourceColor = Color.FromArgb(255, 224, 178);
    private readonly Color dropTargetColor = Color.FromArgb(179, 229, 252);

    private const int HotkeyIdRecord = 1;
    private const int HotkeyIdStop = 2;
    private const int HotkeyIdPlay = 3;
    private const int HotkeyIdPanic = 4;
    private HotkeyCombo hotkeyRecord = new HotkeyCombo(HotkeyCombo.ModControl, 0x75); // Ctrl+F6
    private HotkeyCombo hotkeyStop = new HotkeyCombo(HotkeyCombo.ModControl, 0x76);   // Ctrl+F7
    private HotkeyCombo hotkeyPlay = new HotkeyCombo(HotkeyCombo.ModControl, 0x77);   // Ctrl+F8
    private HotkeyCombo hotkeyPanic = new HotkeyCombo(HotkeyCombo.ModControl, 0x78);  // Ctrl+F9
    private bool suspendGlobalHotkeys;

    internal MainForm() : this(new Player()) { }

    internal MainForm(Player customPlayer)
    {
        player = customPlayer ?? new Player();
        Text = "KeyMacro " + Program.Version + " · 按键精灵";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(540, CollapsedHeight);
        MinimumSize = new Size(540, 380);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        UiTheme.ApplyForm(this);
        ApplyAppIcon();
        keyboardHookProc = KeyboardHook;
        mouseHookProc = MouseHook;
        AppSettings.LoadHotkeys(out hotkeyRecord, out hotkeyStop, out hotkeyPlay, out hotkeyPanic);
        BuildUi();
        SyncHotkeyBoxesFromSettings();
        UpdateHotkeyFilter();
        SyncUiFromScript();
        UpdateToolbarHotkeyLabels();
        SetEditorExpanded(false);
        AutoLoadStartupScript();
    }

    private void ApplyAppIcon()
    {
        try
        {
            using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("KeyMacro.app.ico"))
            {
                if (stream != null)
                {
                    Icon = new Icon(stream);
                    return;
                }
            }
        }
        catch (ArgumentException) { }
        catch (FileNotFoundException) { }
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
        if (File.Exists(path))
        {
            try { Icon = new Icon(path); }
            catch (ArgumentException) { }
        }
    }

    private void BuildUi()
    {
        status.SetBounds(12, 10, 516, 28);
        status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        UiTheme.StyleStatus(status, AppState.Idle);

        tabs.SetBounds(10, 46, 520, CollapsedHeight - 56);
        tabs.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        tabs.Font = UiTheme.BodyBold;
        TabPage homeTab = new TabPage("  主页  ");
        TabPage settingsTab = new TabPage("  设置  ");
        UiTheme.StyleTabPage(homeTab);
        UiTheme.StyleTabPage(settingsTab);
        tabs.TabPages.Add(homeTab);
        tabs.TabPages.Add(settingsTab);

        Label libLabel = new Label { Text = "脚本", AutoSize = true, Location = new Point(12, 16) };
        UiTheme.StyleLabel(libLabel, true);
        scriptLibraryBox.DropDownStyle = ComboBoxStyle.DropDown;
        scriptLibraryBox.SetBounds(48, 12, 206, 28);
        scriptLibraryBox.Text = "untitled";
        UiTheme.StyleInput(scriptLibraryBox);
        scriptLibraryBox.SelectedIndexChanged += delegate
        {
            if (refreshingUi) return;
            if (scriptLibraryBox.SelectedIndex >= 0) LoadSelectedLibraryScript();
        };
        scriptLibraryBox.Leave += delegate { SyncNameFromLibraryBox(); };
        Button loadScriptButton = new Button { Text = "加载", Location = new Point(262, 10), Size = new Size(56, 30) };
        loadScriptButton.Click += delegate { LoadSelectedLibraryScript(); };
        Button renameButton = new Button { Text = "重命名", Location = new Point(322, 10), Size = new Size(66, 30) };
        renameButton.Click += delegate { RenameScript(); };
        Button deleteScriptButton = new Button { Text = "删除", Location = new Point(392, 10), Size = new Size(52, 30) };
        deleteScriptButton.Click += delegate { DeleteSelectedScript(); };
        Button refreshLibButton = new Button { Text = "刷新", Location = new Point(448, 10), Size = new Size(52, 30) };
        refreshLibButton.Click += delegate { RefreshScriptLibrary(); };
        UiTheme.StyleButton(loadScriptButton, ButtonRole.Ghost);
        UiTheme.StyleButton(renameButton, ButtonRole.Ghost);
        UiTheme.StyleButton(deleteScriptButton, ButtonRole.Ghost);
        UiTheme.StyleButton(refreshLibButton, ButtonRole.Ghost);

        GroupBox runGroup = new GroupBox
        {
            Text = "播放",
            Location = new Point(12, 50),
            Size = new Size(488, 96)
        };
        UiTheme.StyleGroup(runGroup);
        playButton.SetBounds(16, 28, 150, 52);
        playButton.Click += delegate { StartPlayback(); };
        panicButton.SetBounds(174, 28, 120, 52);
        panicButton.Click += delegate { EmergencyStop(); };
        UiTheme.StyleButton(playButton, ButtonRole.Success);
        UiTheme.StyleButton(panicButton, ButtonRole.Danger);
        playButton.Font = UiTheme.Title;
        panicButton.Font = UiTheme.Title;

        Label loopsLabel = new Label { Text = "循环", AutoSize = true, Location = new Point(314, 32) };
        UiTheme.StyleLabel(loopsLabel, true);
        loopsBox.SetBounds(350, 28, 64, 26);
        loopsBox.Minimum = 0;
        loopsBox.Maximum = 9999;
        loopsBox.Value = 1;
        UiTheme.StyleInput(loopsBox);
        Label loopsHint = new Label { Text = "0=无限", AutoSize = true, Location = new Point(420, 32) };
        UiTheme.StyleLabel(loopsHint, true);
        Label speedLabel = new Label { Text = "速度", AutoSize = true, Location = new Point(314, 62) };
        UiTheme.StyleLabel(speedLabel, true);
        speedBox.SetBounds(350, 58, 64, 26);
        speedBox.DecimalPlaces = 1;
        speedBox.Minimum = 0.5M;
        speedBox.Maximum = 5.0M;
        speedBox.Increment = 0.1M;
        speedBox.Value = 1.0M;
        UiTheme.StyleInput(speedBox);
        Label speedUnit = new Label { Text = "倍", AutoSize = true, Location = new Point(420, 62) };
        UiTheme.StyleLabel(speedUnit, true);
        runGroup.Controls.AddRange(new Control[]
        {
            playButton, panicButton, loopsLabel, loopsBox, loopsHint, speedLabel, speedBox, speedUnit
        });

        editButton.Text = "编辑步骤";
        editButton.SetBounds(12, 156, 96, 30);
        editButton.Click += delegate { ToggleEditor(); };
        Button saveButtonTop = new Button { Text = "保存", Location = new Point(116, 156), Size = new Size(64, 30) };
        saveButtonTop.Click += delegate { SaveScript(); };
        Button clearButtonTop = new Button { Text = "清空", Location = new Point(186, 156), Size = new Size(64, 30) };
        clearButtonTop.Click += delegate { ClearScript(); };
        UiTheme.StyleButton(editButton, ButtonRole.Primary);
        UiTheme.StyleButton(saveButtonTop, ButtonRole.Ghost);
        UiTheme.StyleButton(clearButtonTop, ButtonRole.Ghost);
        pickButton = new Button { Text = "取坐标", Location = new Point(258, 156), Size = new Size(72, 30) };
        pickButton.Click += delegate { StartPick("取屏幕坐标", CopyPickedPoint); };
        UiTheme.StyleButton(pickButton, ButtonRole.Ghost);
        cursorLabel.SetBounds(340, 163, 160, 20);
        cursorLabel.Text = "鼠标 X -, Y -";
        UiTheme.StyleLabel(cursorLabel, true);

        homeHint.AutoSize = true;
        homeHint.Location = new Point(12, 196);
        UiTheme.StyleLabel(homeHint, true);

        editorPanel.Visible = false;
        editorPanel.BackColor = UiTheme.Bg;
        editorPanel.SetBounds(12, EditorTop, 486, 280);
        editorPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        homeTab.Controls.AddRange(new Control[]
        {
            libLabel, scriptLibraryBox, loadScriptButton, renameButton, deleteScriptButton, refreshLibButton,
            runGroup, editButton, saveButtonTop, clearButtonTop, pickButton, cursorLabel, homeHint, editorPanel
        });

        GroupBox recordGroup = new GroupBox
        {
            Text = "录制",
            Location = new Point(12, 12),
            Size = new Size(488, 106)
        };
        UiTheme.StyleGroup(recordGroup);
        recordButton.SetBounds(16, 26, 100, 34);
        recordButton.Click += delegate { StartRecording(); };
        stopButton.SetBounds(124, 26, 100, 34);
        stopButton.Click += delegate { StopAll(); };
        UiTheme.StyleButton(recordButton, ButtonRole.Primary);
        UiTheme.StyleButton(stopButton, ButtonRole.Normal);
        Label recordHint = new Label { Text = "平时用热键录制即可，不必回到这里", AutoSize = true, Location = new Point(238, 36) };
        UiTheme.StyleLabel(recordHint, true);
        Label coordLabel = new Label { Text = "坐标", AutoSize = true, Location = new Point(16, 74) };
        UiTheme.StyleLabel(coordLabel, true);
        coordBox.DropDownStyle = ComboBoxStyle.DropDownList;
        coordBox.Items.AddRange(new object[] { "窗口相对", "屏幕绝对" });
        coordBox.SelectedIndex = 1;
        coordBox.SetBounds(56, 70, 130, 28);
        UiTheme.StyleInput(coordBox);
        coordBox.SelectedIndexChanged += delegate
        {
            if (!refreshingUi)
                script.CoordMode = coordBox.SelectedIndex == 1 ? CoordMode.Screen : CoordMode.Window;
        };
        recordMoveBox.Text = "记录鼠标移动";
        recordMoveBox.SetBounds(210, 72, 130, 26);
        recordMoveBox.Checked = true;
        UiTheme.StyleCheckBox(recordMoveBox);
        recordMoveBox.CheckedChanged += delegate { recorder.RecordMouseMove = recordMoveBox.Checked; };
        recorder.RecordMouseMove = true;
        recordGroup.Controls.AddRange(new Control[]
        {
            recordButton, stopButton, recordHint, coordLabel, coordBox, recordMoveBox
        });

        GroupBox hotkeyGroup = new GroupBox
        {
            Text = "全局热键",
            Location = new Point(12, 126),
            Size = new Size(488, 100)
        };
        UiTheme.StyleGroup(hotkeyGroup);
        Label recHk = new Label { Text = "录制", AutoSize = true, Location = new Point(16, 32) };
        UiTheme.StyleLabel(recHk, true);
        recordHotkeyBox.SetBounds(56, 28, 130, 28);
        Label stopHk = new Label { Text = "停止", AutoSize = true, Location = new Point(210, 32) };
        UiTheme.StyleLabel(stopHk, true);
        stopHotkeyBox.SetBounds(250, 28, 130, 28);
        Label playHk = new Label { Text = "播放", AutoSize = true, Location = new Point(16, 66) };
        UiTheme.StyleLabel(playHk, true);
        playHotkeyBox.SetBounds(56, 62, 130, 28);
        Label panicHk = new Label { Text = "紧急", AutoSize = true, Location = new Point(210, 66) };
        UiTheme.StyleLabel(panicHk, true);
        panicHotkeyBox.SetBounds(250, 62, 130, 28);
        Button applyHotkeysButton = new Button { Text = "应用热键", Location = new Point(398, 60), Size = new Size(74, 30) };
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
            Location = new Point(12, 240)
        };
        UiTheme.StyleLabel(setHint, true);
        aboutButton.Text = "关于";
        aboutButton.SetBounds(428, 234, 72, 28);
        aboutButton.Click += delegate
        {
            using (AboutDialog dialog = new AboutDialog(this, delegate { return state == AppState.Idle; }))
                dialog.ShowDialog(this);
        };
        UiTheme.StyleButton(aboutButton, ButtonRole.Ghost);
        settingsTab.Controls.AddRange(new Control[] { recordGroup, hotkeyGroup, setHint, aboutButton });

        GroupBox stepsGroup = new GroupBox
        {
            Text = "脚本步骤",
            Size = new Size(514, 274), // 子控件按此尺寸计算锚定边距，必须先于 AddRange
            Dock = DockStyle.Fill
        };
        UiTheme.StyleGroup(stepsGroup);
        Label typeLabel = new Label { Text = "类型", AutoSize = true, Location = new Point(12, 24) };
        UiTheme.StyleLabel(typeLabel, true);
        typeFilterBox.DropDownStyle = ComboBoxStyle.DropDownList;
        typeFilterBox.Items.AddRange(new object[] { "全部类型", "键盘", "鼠标移动", "鼠标按键", "滚轮" });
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
        stepList.GridLines = true;
        stepList.HideSelection = false;
        stepList.MultiSelect = true;
        stepList.AllowDrop = true;
        stepList.OwnerDraw = true;
        stepList.SetBounds(12, 52, 330, 210);
        stepList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        stepList.Columns.Add("序号", 44);
        stepList.Columns.Add("间隔(ms)", 70);
        stepList.Columns.Add("坐标", 92);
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
        stepList.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e) { e.DrawDefault = true; };
        stepList.DrawItem += StepList_DrawItem;
        stepList.DrawSubItem += StepList_DrawSubItem;
        stepList.InsertionMark.Color = UiTheme.Accent;

        GroupBox propGroup = new GroupBox
        {
            Text = "步骤",
            Location = new Point(352, 52),
            Size = new Size(150, 210),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Right
        };
        UiTheme.StyleGroup(propGroup);
        Label delayLabel = new Label { Text = "间隔(ms)", AutoSize = true, Location = new Point(10, 24) };
        UiTheme.StyleLabel(delayLabel, true);
        delayBox.SetBounds(10, 46, 126, 26);
        delayBox.Minimum = 0;
        delayBox.Maximum = 3600000;
        delayBox.Increment = 10;
        delayBox.Enabled = false;
        UiTheme.StyleInput(delayBox);
        delayBox.ValueChanged += delegate { ApplySelectedDelay(); };
        delayHint.Text = "双击步骤改间隔";
        delayHint.SetBounds(10, 78, 126, 20);
        UiTheme.StyleLabel(delayHint, true);
        Button upButton = new Button { Text = "上移", Location = new Point(10, 108), Size = new Size(58, 28) };
        upButton.Click += delegate { NudgeSelected(-1); };
        Button downButton = new Button { Text = "下移", Location = new Point(76, 108), Size = new Size(58, 28) };
        downButton.Click += delegate { NudgeSelected(1); };
        Button deleteButton = new Button { Text = "删除步骤", Location = new Point(10, 144), Size = new Size(126, 28) };
        deleteButton.Click += delegate { DeleteSelected(); };
        Button collapseButton = new Button { Text = "收起编辑", Location = new Point(10, 178), Size = new Size(126, 28) };
        collapseButton.Click += delegate { SetEditorExpanded(false); };
        UiTheme.StyleButton(upButton, ButtonRole.Ghost);
        UiTheme.StyleButton(downButton, ButtonRole.Ghost);
        UiTheme.StyleButton(deleteButton, ButtonRole.Danger);
        UiTheme.StyleButton(collapseButton, ButtonRole.Normal);
        propGroup.Controls.AddRange(new Control[]
        {
            delayLabel, delayBox, delayHint, upButton, downButton, deleteButton, collapseButton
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

    private void ToggleEditor()
    {
        if (!editorExpanded)
        {
            if (script.Events.Count == 0 && scriptLibraryBox.SelectedItem == null && string.IsNullOrEmpty(currentPath))
            {
                MessageBox.Show(this, "请先选择或录制一个脚本，再编辑步骤。", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (scriptLibraryBox.SelectedItem != null && script.Events.Count == 0)
                LoadSelectedLibraryScript();
        }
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
            MinimumSize = new Size(540, 620);
            if (ClientSize.Height < 600 || ClientSize.Width < 660)
                ClientSize = new Size(Math.Max(ClientSize.Width, 660), Math.Max(ClientSize.Height, 640));
            LayoutEditorPanel();
            editorPanel.BringToFront();
            RefreshEventList();
        }
        else
        {
            MinimumSize = new Size(540, 380);
            ClientSize = new Size(540, CollapsedHeight);
        }
    }

    private void LayoutEditorPanel()
    {
        if (!editorExpanded || editorPanel.Parent == null) return;
        Control parent = editorPanel.Parent;
        int top = EditorTop;
        int width = Math.Max(200, parent.ClientSize.Width - 24);
        int height = Math.Max(160, parent.ClientSize.Height - top - 12);
        editorPanel.SetBounds(12, top, width, height);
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
        script.SetDelay(index, (long)delayBox.Value);
        RefreshEventList();
        SelectEventIndex(index);
    }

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
        ToolTip tip = new ToolTip();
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

    private string FormatPlayedDuration()
    {
        long ms = playStartedMs > 0 ? clock.ElapsedMilliseconds - playStartedMs : 0;
        if (ms < 0) ms = 0;
        long totalSec = ms / 1000;
        return string.Format(CultureInfo.InvariantCulture, "本次已执行 {0} 分 {1} 秒", totalSec / 60, totalSec % 60);
    }

    private void UpdateStatus()
    {
        string extra = script.Events.Count > 0
            ? string.Format(CultureInfo.InvariantCulture, " · {0} 步", script.Events.Count)
            : "";
        string file = string.IsNullOrEmpty(currentPath) ? "" : " · " + Path.GetFileName(currentPath);
        switch (state)
        {
            case AppState.Recording:
                status.Text = string.Format(CultureInfo.InvariantCulture,
                    "录制中 · 已捕获 {0} · 可切换到其他窗口操作", recorder.Count);
                break;
            case AppState.Playing:
            {
                int step = player.LastPlayedIndex >= 0 ? player.LastPlayedIndex + 1 : 0;
                int total = Math.Max(player.TotalEvents, script.Events.Count);
                int round = player.CurrentLoop + 1;
                string roundText = player.TotalLoops <= 0
                    ? string.Format(CultureInfo.InvariantCulture, "第 {0} 轮（无限）", round)
                    : string.Format(CultureInfo.InvariantCulture, "第 {0}/{1} 轮", round, player.TotalLoops);
                status.Text = string.Format(CultureInfo.InvariantCulture,
                    "播放中 · {0} · 第 {1}/{2} 步 · {3}{4}{5}",
                    FormatPlayedDuration(), step, total, roundText, extra, file);
                break;
            }
            default:
                status.Text = "空闲 · " + hotkeyRecord.ToDisplay() + " 录制 / " +
                    hotkeyStop.ToDisplay() + " 停止 / " + hotkeyPlay.ToDisplay() + " 播放 / " +
                    hotkeyPanic.ToDisplay() + " 紧急" + extra + file;
                break;
        }
        UiTheme.StyleStatus(status, state);
        delayBox.Enabled = state == AppState.Idle && GetSelectedEventIndex() >= 0;
    }

    private void RefreshEventList()
    {
        int selectedEvent = GetSelectedEventIndex();
        refreshingUi = true;
        stepList.BeginUpdate();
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
            if (i == playingIndex) item.BackColor = playStepColor;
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

    private void SyncNameFromLibraryBox()
    {
        string name = (scriptLibraryBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name)) name = "untitled";
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            name = Path.GetFileNameWithoutExtension(name);
        script.Name = name;
        nameBox.Text = name;
        if (scriptLibraryBox.Text != name)
        {
            refreshingUi = true;
            scriptLibraryBox.Text = name;
            refreshingUi = false;
        }
    }

    private void SyncScriptMetaFromUi()
    {
        SyncNameFromLibraryBox();
        script.CoordMode = coordBox.SelectedIndex == 1 ? CoordMode.Screen : CoordMode.Window;
    }

    private void SyncUiFromScript()
    {
        refreshingUi = true;
        string name = string.IsNullOrEmpty(script.Name) ? "untitled" : script.Name;
        nameBox.Text = name;
        scriptLibraryBox.Text = name;
        coordBox.SelectedIndex = script.CoordMode == CoordMode.Screen ? 1 : 0;
        refreshingUi = false;
        RefreshEventList();
        UpdateStatus();
    }

    private void RefreshScriptLibrary()
    {
        string keepText = (scriptLibraryBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(keepText)) keepText = script.Name ?? "untitled";
        refreshingUi = true;
        scriptLibraryBox.Items.Clear();
        try
        {
            foreach (string path in AppSettings.ListScriptFiles())
                scriptLibraryBox.Items.Add(Path.GetFileNameWithoutExtension(path));
        }
        catch (Exception ex)
        {
            refreshingUi = false;
            status.Text = "● 读取脚本库失败：" + ex.Message;
            status.ForeColor = Color.Firebrick;
            return;
        }
        string prefer = !string.IsNullOrEmpty(currentPath)
            ? Path.GetFileNameWithoutExtension(currentPath)
            : keepText;
        int idx = scriptLibraryBox.FindStringExact(prefer);
        if (idx >= 0) scriptLibraryBox.SelectedIndex = idx;
        else scriptLibraryBox.Text = string.IsNullOrEmpty(prefer) ? "untitled" : prefer;
        refreshingUi = false;
    }

    private void AutoLoadStartupScript()
    {
        AppSettings.EnsureScriptsDirectory();
        RefreshScriptLibrary();

        string[] files = null;
        try { files = AppSettings.ListScriptFiles(); }
        catch (IOException) { files = new string[0]; }
        catch (UnauthorizedAccessException) { files = new string[0]; }

        if (files == null || files.Length == 0)
        {
            status.Text = "● 空闲 · 脚本库为空，新脚本会保存到 " + AppSettings.ScriptsDirectory;
            return;
        }

        string prefer = AppSettings.LastScriptName;
        string path = null;
        if (!string.IsNullOrEmpty(prefer))
        {
            string candidate = AppSettings.ScriptPath(prefer);
            if (File.Exists(candidate)) path = candidate;
        }
        if (path == null) path = files[0];

        refreshingUi = true;
        int idx = scriptLibraryBox.FindStringExact(Path.GetFileNameWithoutExtension(path));
        if (idx >= 0) scriptLibraryBox.SelectedIndex = idx;
        refreshingUi = false;

        LoadScriptFromPath(path);
    }

    private bool LoadSelectedLibraryScript()
    {
        string name = null;
        if (scriptLibraryBox.SelectedItem != null)
            name = scriptLibraryBox.SelectedItem.ToString();
        else
            name = (scriptLibraryBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name) || string.Equals(name, "untitled", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "请先选择一个已保存的脚本。", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        string path = AppSettings.ScriptPath(name);
        if (!File.Exists(path))
        {
            MessageBox.Show(this, "找不到脚本：\r\n" + path, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        return LoadScriptFromPath(path);
    }

    private bool LoadScriptFromPath(string path)
    {
        if (state != AppState.Idle) StopAll();
        try
        {
            MacroScript loaded = MacroScript.LoadFile(path);
            script.Version = loaded.Version;
            script.Name = loaded.Name;
            script.CoordMode = loaded.CoordMode;
            script.ClearEvents();
            foreach (MacroEvent item in loaded.Events) script.Events.Add(item);
            currentPath = path;
            AppSettings.SaveLastScript(Path.GetFileNameWithoutExtension(path));
            SyncUiFromScript();
            refreshingUi = true;
            int idx = scriptLibraryBox.FindStringExact(Path.GetFileNameWithoutExtension(path));
            if (idx >= 0) scriptLibraryBox.SelectedIndex = idx;
            refreshingUi = false;
            status.Text = "● 已加载：" + path + " · " + script.Events.Count + " 步";
            status.ForeColor = Color.ForestGreen;
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法打开脚本：\r\n" + ex.Message, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void SaveToScriptLibrary(string sourcePath)
    {
        try
        {
            AppSettings.EnsureScriptsDirectory();
            string name = Path.GetFileName(sourcePath);
            if (string.IsNullOrEmpty(name)) name = (script.Name ?? "macro") + ".json";
            string target = Path.Combine(AppSettings.ScriptsDirectory, name);
            if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                File.Copy(sourcePath, target, true);
            else
                script.SaveFile(target);
            RefreshScriptLibrary();
            refreshingUi = true;
            int idx = scriptLibraryBox.FindStringExact(Path.GetFileNameWithoutExtension(target));
            if (idx >= 0) scriptLibraryBox.SelectedIndex = idx;
            else scriptLibraryBox.Text = Path.GetFileNameWithoutExtension(target);
            refreshingUi = false;
        }
        catch (Exception ex)
        {
            status.Text = "● 已保存，但写入脚本库失败：" + ex.Message;
            status.ForeColor = Color.DarkOrange;
        }
    }

    private void DeleteSelectedScript()
    {
        if (state != AppState.Idle) StopAll();

        string name = null;
        if (scriptLibraryBox.SelectedItem != null)
            name = scriptLibraryBox.SelectedItem.ToString();
        else
            name = (scriptLibraryBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(currentPath))
            name = Path.GetFileNameWithoutExtension(currentPath);

        if (string.IsNullOrEmpty(name) || string.Equals(name, "untitled", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "请先选择要删除的已保存脚本。", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            name = Path.GetFileNameWithoutExtension(name);

        string path = Path.Combine(AppSettings.ScriptsDirectory, name + ".json");
        if (!File.Exists(path) && !string.IsNullOrEmpty(currentPath) &&
            string.Equals(Path.GetFileNameWithoutExtension(currentPath), name, StringComparison.OrdinalIgnoreCase))
            path = currentPath;

        if (!File.Exists(path))
        {
            MessageBox.Show(this, "找不到脚本文件：\r\n" + path, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            RefreshScriptLibrary();
            return;
        }

        DialogResult confirm = MessageBox.Show(this,
            "确定删除脚本？\r\n" + path,
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        try
        {
            File.Delete(path);
            if (!string.IsNullOrEmpty(currentPath) &&
                string.Equals(Path.GetFullPath(currentPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            {
                currentPath = null;
                script.Name = "untitled";
                script.ClearEvents();
                SyncUiFromScript();
            }
            RefreshScriptLibrary();
            status.Text = "● 已删除：" + name;
            status.ForeColor = Color.ForestGreen;
            UpdateStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "删除失败：\r\n" + ex.Message, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RenameScript()
    {
        SyncNameFromLibraryBox();
        string newName = (script.Name ?? "").Trim();
        if (string.IsNullOrEmpty(newName) || string.Equals(newName, "untitled", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "请输入脚本名称。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        foreach (char c in Path.GetInvalidFileNameChars())
        {
            if (newName.IndexOf(c) >= 0)
            {
                MessageBox.Show(this, "名称包含非法字符。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        script.Name = newName;
        if (!string.IsNullOrEmpty(currentPath))
        {
            string dir = Path.GetDirectoryName(currentPath) ?? "";
            string ext = Path.GetExtension(currentPath);
            if (string.IsNullOrEmpty(ext)) ext = ".json";
            string target = Path.Combine(dir, newName + ext);
            if (!string.Equals(Path.GetFullPath(target), Path.GetFullPath(currentPath), StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(target))
                {
                    MessageBox.Show(this, "同名文件已存在：" + target, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try
                {
                    SyncScriptMetaFromUi();
                    script.SaveFile(currentPath);
                    File.Move(currentPath, target);
                    currentPath = target;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "重命名失败：\r\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }
            else
            {
                SyncScriptMetaFromUi();
                script.SaveFile(currentPath);
            }
        }

        status.Text = string.IsNullOrEmpty(currentPath)
            ? "● 已改名：" + script.Name + "（尚未保存到文件）"
            : "● 已重命名：" + currentPath;
        status.ForeColor = Color.ForestGreen;
        UpdateStatus();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!InstallInputHooks() && Visible)
        {
            MessageBox.Show(this,
                "无法注册键盘钩子：" + new Win32Exception(Marshal.GetLastWin32Error()).Message,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        if (mouseHook == IntPtr.Zero && Visible)
        {
            MessageBox.Show(this,
                "鼠标钩子注册失败，仅能录制键盘。\r\n" + new Win32Exception(Marshal.GetLastWin32Error()).Message,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        timer.Start();
        RegisterGlobalHotkeys(true);
        RefreshScriptLibrary();
    }

    private bool InstallInputHooks()
    {
        RemoveInputHooks();
        IntPtr module = Native.HookModule();
        keyboardHook = Native.SetWindowsHookEx(Native.WhKeyboardLl, keyboardHookProc, module, 0);
        mouseHook = Native.SetWindowsHookEx(Native.WhMouseLl, mouseHookProc, module, 0);
        if (keyboardHook == IntPtr.Zero)
            keyboardHook = Native.SetWindowsHookEx(Native.WhKeyboardLl, keyboardHookProc, IntPtr.Zero, 0);
        if (mouseHook == IntPtr.Zero)
            mouseHook = Native.SetWindowsHookEx(Native.WhMouseLl, mouseHookProc, IntPtr.Zero, 0);
        return keyboardHook != IntPtr.Zero;
    }

    private void RemoveInputHooks()
    {
        if (keyboardHook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(keyboardHook);
            keyboardHook = IntPtr.Zero;
        }
        if (mouseHook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(mouseHook);
            mouseHook = IntPtr.Zero;
        }
    }

    private void StartRecording()
    {
        string error;
        if (!TryStartRecording(out error) && !string.IsNullOrEmpty(error) && Visible)
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    internal bool TryStartRecording(out string error)
    {
        error = null;
        if (pickHandler != null) { pickHandler = null; EndPickVisuals(); }
        if (state == AppState.Playing)
            player.EmergencyStop();
        SyncScriptMetaFromUi();
        IntPtr window = Native.GetForegroundWindow();
        if (window == IntPtr.Zero || IsOwnWindow(window)) window = IntPtr.Zero;
        recorder.Start(script.CoordMode, script.CoordMode == CoordMode.Window ? window : IntPtr.Zero);
        recorder.SeedHeldModifiers(clock.ElapsedMilliseconds);
        state = AppState.Recording;
        lastRecordStatusMs = 0;
        UpdateStatus();
        return true;
    }

    private void StopAll()
    {
        bool justRecorded = false;
        bool wasPlaying = state == AppState.Playing;
        string played = wasPlaying ? FormatPlayedDuration() : null;
        if (state == AppState.Recording)
        {
            List<MacroEvent> captured = recorder.Stop();
            script.ClearEvents();
            foreach (MacroEvent item in captured) script.Events.Add(item);
            justRecorded = script.Events.Count > 0;
            if (editorExpanded) RefreshEventList();
        }
        player.Stop(true);
        state = AppState.Idle;
        UpdateStatus();
        if (justRecorded && !editorExpanded)
            status.Text = "● 录制完成 · " + script.Events.Count + " 步 · 点「编辑步骤」可查看";
        else if (wasPlaying && played != null)
            status.Text = "● 已停止 · " + played;
    }

    private void EmergencyStop()
    {
        bool wasPlaying = state == AppState.Playing;
        string played = wasPlaying ? FormatPlayedDuration() : null;
        if (state == AppState.Recording) recorder.Stop();
        player.EmergencyStop();
        state = AppState.Idle;
        UpdateStatus();
        status.Text = wasPlaying && played != null ? "● 已紧急停止 · " + played : "● 已紧急停止";
        status.ForeColor = Color.Firebrick;
    }

    private void StartPlayback()
    {
        string error;
        if (!TryStartPlayback(out error) && !string.IsNullOrEmpty(error) && Visible)
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    internal bool TryStartPlayback(out string error)
    {
        error = null;
        if (pickHandler != null) { pickHandler = null; EndPickVisuals(); }
        if (state == AppState.Recording) StopAll();
        SyncScriptMetaFromUi();
        if (script.Events.Count == 0)
        {
            error = "没有可播放的事件，请先录制或打开脚本。";
            return false;
        }

        int loops = (int)loopsBox.Value;
        double speed = (double)speedBox.Value;
        IntPtr playWindow = Native.GetForegroundWindow();
        if (playWindow == IntPtr.Zero) playWindow = Handle;
        CoordMode mode = script.CoordMode;
        player.Configure(script.Events, loops, speed, delegate(MacroEvent e, out int screenX, out int screenY)
        {
            if (mode == CoordMode.Screen)
            {
                screenX = e.X;
                screenY = e.Y;
                return true;
            }
            IntPtr window = Native.GetForegroundWindow();
            if (window == IntPtr.Zero) window = playWindow;
            if (window != IntPtr.Zero && Native.ClientToScreenPoint(window, e.X, e.Y, out screenX, out screenY))
                return true;
            screenX = e.X;
            screenY = e.Y;
            return true;
        });
        playStartedMs = clock.ElapsedMilliseconds;
        player.Start(playStartedMs);
        state = AppState.Playing;
        RefreshEventList();
        UpdateStatus();
        return true;
    }

    private void OnTimerTick()
    {
        long now = clock.ElapsedMilliseconds;
        if (now - lastCursorLabelMs >= 30)
        {
            lastCursorLabelMs = now;
            cursorLabel.Text = string.Format(CultureInfo.InvariantCulture, "鼠标 X {0}, Y {1}", hookCursorX, hookCursorY);
            if (pickHandler != null) UpdatePickTip();
            else if (pickTipHideAt > 0 && now >= pickTipHideAt)
            {
                pickTipHideAt = 0;
                pickTip.Hide();
            }
        }
        if (state == AppState.Recording)
        {
            if (script.CoordMode == CoordMode.Window && now - lastRecordStatusMs >= 200)
            {
                System.Drawing.Point cursor = Cursor.Position;
                RetargetWindowUnderCursor(new Native.Point { X = cursor.X, Y = cursor.Y });
            }
            if (now - lastRecordStatusMs >= 200)
            {
                lastRecordStatusMs = now;
                UpdateStatus();
            }
            return;
        }
        if (state != AppState.Playing) return;

        int before = player.LastPlayedIndex;
        if (!player.Tick(now))
        {
            state = AppState.Idle;
            RefreshEventList();
            status.Text = "● 播放失败，已紧急停止 · " + FormatPlayedDuration() + "。请检查目标程序权限。";
            status.ForeColor = Color.Firebrick;
            return;
        }
        if (!player.IsPlaying)
        {
            state = AppState.Idle;
            RefreshEventList();
            UpdateStatus();
            status.Text = "● 播放完成 · 共 " + script.Events.Count + " 步 · " + FormatPlayedDuration();
            status.ForeColor = Color.ForestGreen;
            return;
        }
        if (player.LastPlayedIndex != before)
        {
            HighlightPlayingStep(player.LastPlayedIndex);
            UpdateStatus();
        }
        else UpdateStatus();
    }

    private void HighlightPlayingStep(int eventIndex)
    {
        for (int i = 0; i < stepList.Items.Count; i++)
        {
            ListViewItem item = stepList.Items[i];
            int idx = GetEventIndex(item);
            item.BackColor = idx == eventIndex ? playStepColor : stepList.BackColor;
            if (idx == eventIndex)
            {
                item.Selected = true;
                stepList.EnsureVisible(i);
            }
        }
    }

    private void SaveScript()
    {
        SyncScriptMetaFromUi();
        AppSettings.EnsureScriptsDirectory();
        string name = (script.Name ?? "").Trim();
        if (string.IsNullOrEmpty(name))
            name = (scriptLibraryBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name)) name = "untitled";
        script.Name = name;
        string path = AppSettings.ScriptPath(name);
        try
        {
            script.SaveFile(path);
            currentPath = path;
            AppSettings.SaveLastScript(name);
            RefreshScriptLibrary();
            refreshingUi = true;
            int idx = scriptLibraryBox.FindStringExact(name);
            if (idx >= 0) scriptLibraryBox.SelectedIndex = idx;
            else scriptLibraryBox.Text = name;
            refreshingUi = false;
            status.Text = "● 已保存到脚本库：" + path;
            status.ForeColor = Color.ForestGreen;
            UpdateStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存失败：\r\n" + ex.Message, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenScript()
    {
        using (OpenFileDialog dialog = new OpenFileDialog())
        {
            dialog.Filter = "宏脚本 (*.json)|*.json|所有文件 (*.*)|*.*";
            dialog.InitialDirectory = AppSettings.ScriptsDirectory;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (LoadScriptFromPath(dialog.FileName))
                SaveToScriptLibrary(dialog.FileName);
        }
    }

    private void ClearScript()
    {
        if (state != AppState.Idle) StopAll();
        script.ClearEvents();
        RefreshEventList();
        UpdateStatus();
    }

    private IntPtr KeyboardHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return Native.CallNextHookEx(keyboardHook, code, wParam, lParam);
        Native.KeyboardHookData data = (Native.KeyboardHookData)Marshal.PtrToStructure(lParam, typeof(Native.KeyboardHookData));
        int message = wParam.ToInt32();
        bool down = message == Native.WmKeyDown || message == Native.WmSysKeyDown;
        bool up = message == Native.WmKeyUp || message == Native.WmSysKeyUp;
        if (!down && !up) return Native.CallNextHookEx(keyboardHook, code, wParam, lParam);

        int vk = (int)data.VirtualKey;
        bool injected = (data.Flags & (Native.LlkhfInjected | Native.LlkhfLowerInjected)) != 0;
        if (down && vk == 0x1B && pickHandler != null)
        {
            pickHandler = null;
            BeginInvoke((Action)delegate { ShowPickCancelled(); });
            return (IntPtr)1;
        }
        if (!injected && state == AppState.Recording && !recorder.IsControlHotkey(vk))
        {
            recorder.TryKeyboard(data.Flags, message, vk, (ushort)data.ScanCode, (data.Flags & 1) != 0, clock.ElapsedMilliseconds);
        }
        return Native.CallNextHookEx(keyboardHook, code, wParam, lParam);
    }

    private IntPtr MouseHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
        Native.MouseHookData data = (Native.MouseHookData)Marshal.PtrToStructure(lParam, typeof(Native.MouseHookData));
        int message = wParam.ToInt32();
        hookCursorX = data.Point.X;
        hookCursorY = data.Point.Y;
        if (pickSwallowUp && (message == Native.WmLButtonUp || message == Native.WmRButtonUp))
        {
            pickSwallowUp = false;
            return (IntPtr)1;
        }
        if (pickHandler != null && (message == Native.WmLButtonDown || message == Native.WmRButtonDown))
        {
            Action<int, int> handler = pickHandler;
            pickHandler = null;
            if (message == Native.WmRButtonDown)
            {
                pickSwallowUp = true;
                BeginInvoke((Action)delegate { ShowPickCancelled(); });
                return (IntPtr)1;
            }
            IntPtr window = Native.WindowFromPoint(data.Point);
            IntPtr root = window == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(window, Native.GaRoot);
            if (IsOwnWindow(root != IntPtr.Zero ? root : window))
            {
                BeginInvoke((Action)delegate { ShowPickCancelled(); });
                return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
            }
            pickSwallowUp = true;
            int x = data.Point.X, y = data.Point.Y;
            BeginInvoke((Action)delegate
            {
                EndPickVisuals();
                ShowPickTip(string.Format(CultureInfo.InvariantCulture, "✔ 已选取 ({0}, {1})", x, y), UiTheme.Ok, 1500);
                handler(x, y);
            });
            return (IntPtr)1;
        }
        if (state != AppState.Recording) return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
        recorder.TryMouse(data.Flags, message, data.Point.X, data.Point.Y, (int)data.MouseData, clock.ElapsedMilliseconds);
        return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
    }

    private void StartPick(string what, Action<int, int> onPicked)
    {
        if (state != AppState.Idle)
        {
            status.Text = "● 请先停止录制或播放，再取坐标";
            status.ForeColor = UiTheme.Warn;
            return;
        }
        if (delayEditIndex >= 0) CommitDelayEdit();
        pickHandler = onPicked;
        pickTipHideAt = 0;
        status.Text = "◎ " + what + "：左键点击屏幕任意位置，右键或 Esc 取消";
        status.BackColor = UiTheme.Warn;
        status.ForeColor = Color.White;
        pickButton.Text = "取坐标中";
        pickButton.BackColor = UiTheme.Warn;
        pickButton.ForeColor = Color.White;
        UpdatePickTip();
    }

    private void UpdatePickTip()
    {
        Point c = Cursor.Position;
        pickTip.ShowAt(c.X, c.Y,
            string.Format(CultureInfo.InvariantCulture, "◎ 左键选取  X {0}, Y {1}\r\n右键 / Esc 取消", hookCursorX, hookCursorY),
            UiTheme.Warn);
    }

    private void ShowPickTip(string text, Color back, int ms)
    {
        Point c = Cursor.Position;
        pickTip.ShowAt(c.X, c.Y, text, back);
        pickTipHideAt = clock.ElapsedMilliseconds + ms;
    }

    private void EndPickVisuals()
    {
        pickButton.Text = "取坐标";
        UiTheme.StyleButton(pickButton, ButtonRole.Ghost);
        pickTip.Hide();
        UpdateStatus();
    }

    private void ShowPickCancelled()
    {
        EndPickVisuals();
        status.Text = "● 已取消取坐标";
    }

    private void CopyPickedPoint(int x, int y)
    {
        string text = string.Format(CultureInfo.InvariantCulture, "{0}, {1}", x, y);
        bool copied = true;
        try { Clipboard.SetText(text); }
        catch (ExternalException) { copied = false; }
        UpdateStatus();
        status.Text = "● 屏幕坐标 (" + text + ")" + (copied ? "，已复制" : "");
        status.ForeColor = UiTheme.Ok;
    }

    private void EditEventPoint(MacroEvent target, int screenX, int screenY)
    {
        int index = script.Events.IndexOf(target);
        if (index < 0 || state != AppState.Idle) return;
        if (!editorExpanded) SetEditorExpanded(true);
        int x = screenX, y = screenY;
        if (script.CoordMode == CoordMode.Window)
        {
            Native.Point p = new Native.Point { X = screenX, Y = screenY };
            IntPtr window = Native.WindowFromPoint(p);
            IntPtr root = window == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(window, Native.GaRoot);
            if (root != IntPtr.Zero) window = root;
            if (window != IntPtr.Zero && Native.ScreenToClient(window, ref p))
            {
                x = p.X;
                y = p.Y;
            }
        }
        ApplyEventPoint(index, x, y);
    }

    private void ApplyEventPoint(int index, int x, int y)
    {
        bool partner = script.SetPoint(index, x, y);
        RefreshEventList();
        SelectEventIndex(index);
        UpdateStatus();
        status.Text = string.Format(CultureInfo.InvariantCulture, "● 第 {0} 行坐标已改为 ({1}, {2})", index + 1, x, y)
            + (partner ? "，同一次点击的弹起/按下也已同步" : "") + " · 记得保存";
        status.ForeColor = UiTheme.Ok;
    }

    private void RetargetWindowUnderCursor(Native.Point point)
    {
        IntPtr window = Native.WindowFromPoint(point);
        if (window == IntPtr.Zero) return;
        IntPtr root = Native.GetAncestor(window, Native.GaRoot);
        if (root != IntPtr.Zero) window = root;
        if (IsOwnWindow(window)) return;
        recorder.Retarget(window);
    }

    private bool IsOwnWindow(IntPtr window)
    {
        if (window == IntPtr.Zero) return false;
        uint processId;
        Native.GetWindowThreadProcessId(window, out processId);
        return processId == (uint)Process.GetCurrentProcess().Id;
    }

    internal void TriggerHotkeyForTest(int id)
    {
        OnGlobalHotkey(id);
    }

    internal AppState StateForTest { get { return state; } }
    internal MacroScript ScriptForTest { get { return script; } }
    internal Recorder RecorderForTest { get { return recorder; } }
    internal Player PlayerForTest { get { return player; } }

    internal void SetStateForTest(AppState value) { state = value; }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        timer.Stop();
        if (state == AppState.Recording) recorder.Stop();
        player.EmergencyStop();
        UnregisterGlobalHotkeys();
        RemoveInputHooks();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            pickTip.Dispose();
        }
        base.Dispose(disposing);
    }
}

// 跟随鼠标的取坐标提示：置顶、不抢焦点、鼠标可穿透，不会挡住要点的位置
internal sealed class PickTip : Form
{
    private readonly Label label = new Label();

    internal PickTip()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Opacity = 0.95;
        label.AutoSize = true;
        label.Font = UiTheme.BodyBold;
        label.ForeColor = Color.White;
        label.Padding = new Padding(10, 6, 10, 6);
        label.Location = new Point(0, 0);
        Controls.Add(label);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x80 | 0x20 | 0x08000000; // TOOLWINDOW | TRANSPARENT | NOACTIVATE
            return cp;
        }
    }

    internal void ShowAt(int cursorX, int cursorY, string text, Color back)
    {
        if (label.Text != text) label.Text = text;
        BackColor = back;
        label.BackColor = back;
        Size size = label.PreferredSize;
        Rectangle area = Screen.FromPoint(new Point(cursorX, cursorY)).WorkingArea;
        int x = cursorX + 20, y = cursorY + 22;
        if (x + size.Width > area.Right) x = cursorX - size.Width - 12;
        if (y + size.Height > area.Bottom) y = cursorY - size.Height - 12;
        SetBounds(x, y, size.Width, size.Height);
        if (!Visible) Show();
    }
}
