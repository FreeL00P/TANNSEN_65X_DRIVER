using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal static class LightingTheme
{
    internal static readonly Color Page = Color.FromArgb(242, 245, 250);
    internal static readonly Color Ink = Color.FromArgb(24, 33, 56);
    internal static readonly Color Muted = Color.FromArgb(77, 90, 119);
    internal static readonly Color Border = Color.FromArgb(217, 224, 237);
    internal static readonly Color Accent = Color.FromArgb(65, 73, 188);
    internal static readonly Color Tint = Color.FromArgb(234, 237, 255);

    internal static void Window(Form form)
    {
        form.BackColor = Page;
        form.ForeColor = Ink;
    }

    internal static void Button(Button button, bool primary = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        button.BackColor = primary ? Accent : Color.White;
        button.ForeColor = primary ? Color.White : Ink;
        button.FlatAppearance.BorderColor = primary ? Accent : Border;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(52, 60, 169) : Tint;
        button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(44, 51, 145) : Color.FromArgb(221, 226, 253);
    }

    internal static void StyleDialog(Form form, Button primary)
    {
        Window(form);
        StyleControls(form, primary);
    }

    private static void StyleControls(Control parent, Button primary)
    {
        foreach (Control child in parent.Controls)
        {
            var button = child as Button;
            if (button != null && button.UseVisualStyleBackColor) Button(button, button == primary);
            StyleControls(child, primary);
        }
    }

    internal static GraphicsPath Rounded(RectangleF box, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        if (box.Width <= d || box.Height <= d)
        {
            path.AddRectangle(box);
            return path;
        }
        path.AddArc(box.Left, box.Top, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Top, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.Left, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class LightingCard : Panel
{
    internal LightingCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Fill;
        BackColor = LightingTheme.Page;
        Padding = new Padding(17, 13, 17, 13);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        var bounds = new RectangleF(.5f, .5f, ClientSize.Width - 1, ClientSize.Height - 1);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = LightingTheme.Rounded(bounds, 13))
        using (var border = new Pen(LightingTheme.Border))
        {
            e.Graphics.FillPath(Brushes.White, path);
            e.Graphics.DrawPath(border, path);
        }
    }
}
