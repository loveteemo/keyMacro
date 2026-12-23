using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

internal sealed class UpdateInfo
{
    internal string Version;
    internal string Notes;
    internal string Sha256;
    internal string FileUrl;
}

internal static class AppUpdate
{
    internal const string LatestUrl = "https://blog.loveteemo.com/web/software/latest?app=KeyMacro";

    internal static int CompareVersion(string a, string b)
    {
        string[] pa = (a ?? "").Split('.');
        string[] pb = (b ?? "").Split('.');
        int n = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < n; i++)
        {
            int x = 0, y = 0;
            if (i < pa.Length) int.TryParse(pa[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out x);
            if (i < pb.Length) int.TryParse(pb[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out y);
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }

    internal static UpdateInfo FetchLatest(out string error)
    {
        error = null;
        try
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            using (WebClient client = new WebClient())
            {
                client.Encoding = Encoding.UTF8;
                client.Headers[HttpRequestHeader.UserAgent] = "KeyMacro/" + Program.Version;
                string json = client.DownloadString(LatestUrl);
                UpdateInfo info;
                if (!TryParseLatest(json, out info, out error)) return null;
                return info;
            }
        }
        catch (Exception)
        {
            error = "检查失败：网络不可用或发布服务未就绪";
            return null;
        }
    }

    internal static bool TryParseLatest(string json, out UpdateInfo info, out string error)
    {
        info = null;
        error = null;
        try
        {
            JsonReader reader = new JsonReader(json ?? "");
            reader.Expect('{');
            int code = -1;
            string msg = "";
            UpdateInfo data = new UpdateInfo();
            bool first = true;
            while (true)
            {
                reader.SkipWs();
                if (reader.Peek() == '}') { reader.Read(); break; }
                if (!first) reader.Expect(',');
                first = false;
                string key = reader.ReadString();
                reader.Expect(':');
                if (key == "code") code = reader.ReadInt();
                else if (key == "msg" || key == "message") msg = reader.ReadString();
                else if (key == "data") ReadData(reader, data);
                else reader.SkipValue();
            }
            if (code != 0 || string.IsNullOrEmpty(data.Version))
            {
                error = string.IsNullOrEmpty(msg) ? "后台暂无发布版本" : msg;
                return false;
            }
            info = data;
            return true;
        }
        catch (Exception)
        {
            error = "检查失败：发布信息无法识别";
            return false;
        }
    }

    internal static bool AllowedDownloadUrl(string url)
    {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps) return false;
        string host = uri.Host ?? "";
        if (!string.Equals(host, "loveteemo.com", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(host, "blog.loveteemo.com", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(host, "www.loveteemo.com", StringComparison.OrdinalIgnoreCase))
            return false;
        return uri.AbsolutePath.StartsWith("/web/software/", StringComparison.OrdinalIgnoreCase);
    }

    internal static string NormalizeUrl(string url)
    {
        url = (url ?? "").Trim();
        if (url.StartsWith("/web/software/", StringComparison.OrdinalIgnoreCase))
            return "https://blog.loveteemo.com" + url;
        return url;
    }

    internal static bool IsSha256(string value)
    {
        if (value == null || value.Length != 64) return false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!hex) return false;
        }
        return true;
    }

    internal static string Sha256File(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }

    internal static void Download(string url, string dest)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        using (WebClient client = new WebClient())
        {
            client.Headers[HttpRequestHeader.UserAgent] = "KeyMacro/" + Program.Version;
            client.DownloadFile(url, dest);
        }
    }

    internal static bool LooksLikeExe(string path)
    {
        if (!File.Exists(path)) return false;
        using (FileStream stream = File.OpenRead(path))
        {
            if (stream.Length < 64) return false;
            return stream.ReadByte() == 0x4D && stream.ReadByte() == 0x5A;
        }
    }

    internal static void LaunchReplace(string downloaded, string targetExe)
    {
        string dir = Path.GetDirectoryName(targetExe) ?? ".";
        string plain = Path.Combine(dir, "KeyMacro.exe");
        string script = Path.Combine(Path.GetTempPath(), "keymacro-update-" + Guid.NewGuid().ToString("N") + ".cmd");
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("set n=0");
        sb.AppendLine(":retry");
        sb.AppendLine("ping -n 2 127.0.0.1 >nul");
        sb.AppendLine("copy /Y " + Quote(downloaded) + " " + Quote(targetExe) + " >nul");
        sb.AppendLine("if errorlevel 1 (");
        sb.AppendLine("  set /a n+=1");
        sb.AppendLine("  if %n% lss 30 goto retry");
        sb.AppendLine("  exit /b 1");
        sb.AppendLine(")");
        if (!string.Equals(plain, targetExe, StringComparison.OrdinalIgnoreCase))
            sb.AppendLine("if exist " + Quote(plain) + " copy /Y " + Quote(downloaded) + " " + Quote(plain) + " >nul");
        sb.AppendLine("start \"\" " + Quote(targetExe));
        sb.AppendLine("del " + Quote(downloaded) + " >nul");
        sb.AppendLine("del \"%~f0\" >nul");
        File.WriteAllText(script, sb.ToString(), Encoding.Default);
        Process.Start(new ProcessStartInfo
        {
            FileName = script,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = dir
        });
    }

    private static string Quote(string path)
    {
        return "\"" + (path ?? "").Replace("\"", "") + "\"";
    }

    private static void ReadData(JsonReader reader, UpdateInfo data)
    {
        reader.SkipWs();
        if (reader.Peek() != '{') { reader.SkipValue(); return; }
        reader.Expect('{');
        bool first = true;
        while (true)
        {
            reader.SkipWs();
            if (reader.Peek() == '}') { reader.Read(); break; }
            if (!first) reader.Expect(',');
            first = false;
            string key = reader.ReadString();
            reader.Expect(':');
            if (key == "version") data.Version = reader.ReadString();
            else if (key == "release_notes") data.Notes = reader.ReadString();
            else if (key == "sha256") data.Sha256 = reader.ReadString();
            else if (key == "file_url") data.FileUrl = reader.ReadString();
            else reader.SkipValue();
        }
    }
}

internal sealed class AboutDialog : Form
{
    private readonly Form ownerForm;
    private readonly Func<bool> isIdle;
    private readonly Label status = new Label();
    private readonly TextBox notes = new TextBox();
    private readonly Button updateButton = new Button();
    private UpdateInfo pending;
    private bool busy;

    internal AboutDialog(Form owner, Func<bool> idle)
    {
        ownerForm = owner;
        isIdle = idle;
        Text = "关于 KeyMacro";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(420, 280);
        ShowInTaskbar = false;
        UiTheme.ApplyForm(this);
        if (owner != null && owner.Icon != null) Icon = owner.Icon;

        Label title = new Label
        {
            Text = "KeyMacro " + Program.Version,
            AutoSize = true,
            Location = new Point(18, 16)
        };
        title.Font = UiTheme.Title;
        title.ForeColor = UiTheme.Fg;

        Label intro = new Label
        {
            Text = "按键精灵录制 · 作者 teemo",
            AutoSize = true,
            Location = new Point(18, 44)
        };
        UiTheme.StyleLabel(intro, true);

        status.SetBounds(18, 72, 384, 22);
        UiTheme.StyleLabel(status, false);
        status.Text = "正在查看最新版本...";

        notes.SetBounds(18, 100, 384, 120);
        notes.Multiline = true;
        notes.ReadOnly = true;
        notes.ScrollBars = ScrollBars.Vertical;
        notes.BorderStyle = BorderStyle.FixedSingle;
        UiTheme.StyleInput(notes);

        updateButton.Text = "更新到最新版";
        updateButton.SetBounds(18, 232, 120, 32);
        updateButton.Enabled = false;
        updateButton.Click += delegate { StartUpdate(); };
        UiTheme.StyleButton(updateButton, ButtonRole.Primary);

        Button closeButton = new Button { Text = "关闭", Location = new Point(318, 232), Size = new Size(84, 32) };
        closeButton.Click += delegate { Close(); };
        UiTheme.StyleButton(closeButton, ButtonRole.Ghost);

        Controls.AddRange(new Control[] { title, intro, status, notes, updateButton, closeButton });
        Shown += delegate { LoadLatest(); };
    }

    private void LoadLatest()
    {
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            string error;
            UpdateInfo info = AppUpdate.FetchLatest(out error);
            try
            {
                BeginInvoke((Action)delegate { ShowLatest(info, error); });
            }
            catch (InvalidOperationException) { }
        });
    }

    private void ShowLatest(UpdateInfo info, string error)
    {
        if (IsDisposed) return;
        if (info == null)
        {
            status.Text = error ?? "暂时无法查看最新版本";
            notes.Text = "";
            updateButton.Enabled = false;
            return;
        }
        if (AppUpdate.CompareVersion(info.Version, Program.Version) <= 0)
        {
            pending = null;
            status.Text = "当前已是最新版本";
            notes.Text = "";
            updateButton.Enabled = false;
            return;
        }
        pending = info;
        status.Text = "最新版本 " + info.Version;
        notes.Text = (info.Notes ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
        updateButton.Enabled = true;
    }

    private void StartUpdate()
    {
        if (busy || pending == null) return;
        if (isIdle != null && !isIdle())
        {
            status.Text = "请先停止录制或播放，再更新";
            return;
        }
        string url = AppUpdate.NormalizeUrl(pending.FileUrl);
        string sha = (pending.Sha256 ?? "").Trim().ToLowerInvariant();
        string version = pending.Version ?? "";
        if (!AppUpdate.AllowedDownloadUrl(url) || !AppUpdate.IsSha256(sha) ||
            !System.Text.RegularExpressions.Regex.IsMatch(version, @"^\d+(\.\d+){0,3}$"))
        {
            status.Text = "发布信息不完整，暂时无法更新";
            return;
        }

        string dir = Path.GetDirectoryName(Application.ExecutablePath) ?? ".";
        string temp = Path.Combine(dir, "KeyMacro-update-" + version + ".tmp");
        busy = true;
        updateButton.Enabled = false;
        updateButton.Text = "下载中";
        status.Text = "正在下载 " + version + "...";
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            string fail = null;
            try
            {
                AppUpdate.Download(url, temp);
                if (!AppUpdate.LooksLikeExe(temp) || AppUpdate.Sha256File(temp) != sha)
                    fail = "安装包校验未通过，请稍后重试";
            }
            catch (Exception ex)
            {
                fail = "下载失败：" + ex.Message;
            }
            try
            {
                BeginInvoke((Action)delegate { FinishUpdate(temp, fail); });
            }
            catch (InvalidOperationException)
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
            }
        });
    }

    private void FinishUpdate(string temp, string fail)
    {
        busy = false;
        updateButton.Text = "更新到最新版";
        if (fail != null)
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
            status.Text = fail;
            updateButton.Enabled = pending != null;
            return;
        }
        try
        {
            AppUpdate.LaunchReplace(temp, Application.ExecutablePath);
            status.Text = "下载完成，正在重启...";
            if (ownerForm != null) ownerForm.Close();
            else Close();
        }
        catch (Exception ex)
        {
            status.Text = "无法启动更新：" + ex.Message;
            updateButton.Enabled = true;
        }
    }
}
