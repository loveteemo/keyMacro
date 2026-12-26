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
        if (string.IsNullOrEmpty(name))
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
        if (state != AppState.Idle || !AllowReplace()) { SyncUiFromScript(); return false; }
        try
        {
            MacroScript loaded = MacroScript.LoadFile(path);
            ResetHistory();
            script = loaded;
            script.Name = Path.GetFileNameWithoutExtension(path);
            ClearFilters();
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
            SyncUiFromScript();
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
            string name = Path.GetFileNameWithoutExtension(sourcePath);
            string target = AppSettings.ScriptPath(name);
            if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 1; File.Exists(target); i++) target = AppSettings.ScriptPath(name + "_" + i);
                script.Name = Path.GetFileNameWithoutExtension(target);
                script.SaveFile(target);
            }
            currentPath = target;
            AppSettings.SaveLastScript(Path.GetFileNameWithoutExtension(target));
            RefreshScriptLibrary();
            refreshingUi = true;
            int idx = scriptLibraryBox.FindStringExact(Path.GetFileNameWithoutExtension(target));
            if (idx >= 0) scriptLibraryBox.SelectedIndex = idx;
            else scriptLibraryBox.Text = Path.GetFileNameWithoutExtension(target);
            refreshingUi = false;
        }
        catch (Exception ex)
        {
            currentPath = null;
            RememberEdit();
            status.Text = "● 已打开，但写入脚本库失败：" + ex.Message;
            status.ForeColor = Color.DarkOrange;
        }
    }

    private void DeleteSelectedScript()
    {
        if (state != AppState.Idle || !AllowReplace()) return;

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
                ResetHistory();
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
            else if (!SaveScript()) return;
            MarkClean();
            AppSettings.SaveLastScript(newName);
            RefreshScriptLibrary();
        }

        status.Text = string.IsNullOrEmpty(currentPath)
            ? "● 已改名：" + script.Name + "（尚未保存到文件）"
            : "● 已重命名：" + currentPath;
        status.ForeColor = Color.ForestGreen;
        UpdateStatus();
    }

    private bool SaveScript()
    {
        if (state != AppState.Idle) return false;
        try
        {
            SyncScriptMetaFromUi();
            string name = script.Name;
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException("名称包含非法字符");
            string path = AppSettings.ScriptPath(name);
            if (File.Exists(path) && !string.Equals(path, currentPath, StringComparison.OrdinalIgnoreCase) &&
                MessageBox.Show(this, "覆盖已有脚本 " + name + "？", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
            script.SaveFile(path);
            MarkClean();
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
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存失败：\r\n" + ex.Message, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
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
        if (state != AppState.Idle || script.Events.Count == 0 || !AllowReplace()) return;
        RememberEdit();
        script.ClearEvents();
        RefreshEventList();
        UpdateStatus();
    }
}
