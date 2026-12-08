using System;
using System.Drawing;
using System.Windows.Forms;

internal static class UiTheme
{
    // 浅色工作台：石板灰 + 青绿强调（避开紫系/奶油陶土套路）
    internal static readonly Color Bg = Color.FromArgb(245, 247, 250);
    internal static readonly Color Panel = Color.FromArgb(255, 255, 255);
    internal static readonly Color Card = Color.FromArgb(255, 255, 255);
    internal static readonly Color Border = Color.FromArgb(214, 220, 229);
    internal static readonly Color Fg = Color.FromArgb(32, 41, 54);
    internal static readonly Color FgMuted = Color.FromArgb(110, 122, 138);
    internal static readonly Color Accent = Color.FromArgb(15, 140, 140);
    internal static readonly Color AccentSoft = Color.FromArgb(224, 242, 241);
    internal static readonly Color Danger = Color.FromArgb(196, 74, 74);
    internal static readonly Color DangerSoft = Color.FromArgb(252, 232, 232);
    internal static readonly Color Ok = Color.FromArgb(46, 125, 90);
    internal static readonly Color OkSoft = Color.FromArgb(226, 242, 232);
    internal static readonly Color Warn = Color.FromArgb(180, 110, 30);
    internal static readonly Color WarnSoft = Color.FromArgb(255, 243, 224);
    internal static readonly Color InputBg = Color.FromArgb(252, 253, 255);
    internal static readonly Color ListAlt = Color.FromArgb(248, 250, 252);

    internal static readonly Font Body = new Font("Microsoft YaHei UI", 9F);
    internal static readonly Font BodyBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
    internal static readonly Font Small = new Font("Microsoft YaHei UI", 8F);
    internal static readonly Font Title = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);

    internal static Color Lighten(Color c, int d)
    {
        return Color.FromArgb(Math.Min(255, c.R + d), Math.Min(255, c.G + d), Math.Min(255, c.B + d));
    }

    internal static Color Darken(Color c, int d)
    {
        return Color.FromArgb(Math.Max(0, c.R - d), Math.Max(0, c.G - d), Math.Max(0, c.B - d));
    }

    internal static void ApplyForm(Form form)
    {
        form.BackColor = Bg;
        form.ForeColor = Fg;
        form.Font = Body;
    }

    internal static void StyleTabPage(TabPage page)
    {
        page.BackColor = Bg;
        page.ForeColor = Fg;
        page.Padding = new Padding(8);
    }

    internal static void StyleGroup(GroupBox box)
    {
        box.ForeColor = FgMuted;
        box.Font = BodyBold;
        box.BackColor = Card;
        box.Padding = new Padding(8, 6, 8, 8);
    }

    internal static void StyleLabel(Label label, bool muted)
    {
        label.ForeColor = muted ? FgMuted : Fg;
        label.BackColor = Color.Transparent;
        label.Font = muted ? Small : Body;
    }

    internal static void StyleInput(Control control)
    {
        control.BackColor = InputBg;
        control.ForeColor = Fg;
        control.Font = Body;
        TextBox tb = control as TextBox;
        if (tb != null)
        {
            tb.BorderStyle = BorderStyle.FixedSingle;
            return;
        }
        ComboBox cb = control as ComboBox;
        if (cb != null)
        {
            cb.FlatStyle = FlatStyle.Flat;
            return;
        }
        NumericUpDown num = control as NumericUpDown;
        if (num != null)
        {
            num.BorderStyle = BorderStyle.FixedSingle;
            return;
        }
    }

    internal static void StyleButton(Button button, ButtonRole role)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 1;
        button.UseVisualStyleBackColor = false;
        button.Cursor = Cursors.Hand;
        button.Font = BodyBold;
        button.Padding = new Padding(4, 2, 4, 2);

        switch (role)
        {
            case ButtonRole.Primary:
                button.BackColor = Accent;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Darken(Accent, 12);
                button.FlatAppearance.MouseOverBackColor = Lighten(Accent, 16);
                button.FlatAppearance.MouseDownBackColor = Darken(Accent, 18);
                break;
            case ButtonRole.Success:
                button.BackColor = Ok;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Darken(Ok, 10);
                button.FlatAppearance.MouseOverBackColor = Lighten(Ok, 14);
                button.FlatAppearance.MouseDownBackColor = Darken(Ok, 16);
                break;
            case ButtonRole.Danger:
                button.BackColor = Danger;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Darken(Danger, 10);
                button.FlatAppearance.MouseOverBackColor = Lighten(Danger, 14);
                button.FlatAppearance.MouseDownBackColor = Darken(Danger, 16);
                break;
            case ButtonRole.Ghost:
                button.BackColor = Panel;
                button.ForeColor = Fg;
                button.FlatAppearance.BorderColor = Border;
                button.FlatAppearance.MouseOverBackColor = AccentSoft;
                button.FlatAppearance.MouseDownBackColor = Lighten(Border, 8);
                break;
            default:
                button.BackColor = Color.FromArgb(236, 240, 245);
                button.ForeColor = Fg;
                button.FlatAppearance.BorderColor = Border;
                button.FlatAppearance.MouseOverBackColor = Lighten(Border, 18);
                button.FlatAppearance.MouseDownBackColor = Border;
                break;
        }
    }

    internal static void StyleStatus(Label status, AppState state)
    {
        status.Font = BodyBold;
        status.AutoEllipsis = true;
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.Padding = new Padding(10, 0, 10, 0);
        switch (state)
        {
            case AppState.Recording:
                status.BackColor = WarnSoft;
                status.ForeColor = Warn;
                break;
            case AppState.Playing:
                status.BackColor = OkSoft;
                status.ForeColor = Ok;
                break;
            default:
                status.BackColor = AccentSoft;
                status.ForeColor = Darken(Accent, 20);
                break;
        }
    }

    internal static void StyleListView(ListView list)
    {
        list.BackColor = Panel;
        list.ForeColor = Fg;
        list.BorderStyle = BorderStyle.FixedSingle;
        list.Font = Body;
    }

    internal static void StyleCheckBox(CheckBox box)
    {
        box.ForeColor = Fg;
        box.BackColor = Color.Transparent;
        box.Font = Body;
    }
}

internal enum ButtonRole
{
    Normal,
    Primary,
    Success,
    Danger,
    Ghost
}
