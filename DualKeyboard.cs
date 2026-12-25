using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Serialization;

internal enum DualLinkMode
{
    CanvasFlow,
    MirrorSync,
    CrossEcho
}

public sealed class DualLayoutSettings
{
    public int LinkMode = (int)DualLinkMode.CanvasFlow;
    // Relative position of Hi75C with respect to 65X at (0, 0), in keycap units (1u).
    // Default: 65X on the left, Hi75C on the right with a 1.0u gap, vertically centered.
    public float Hi75OffsetX = 17.25f;
    public float Hi75OffsetY = -0.5f;

    internal DualLinkMode Mode
    {
        get { return Enum.IsDefined(typeof(DualLinkMode), LinkMode) ? (DualLinkMode)LinkMode : DualLinkMode.CanvasFlow; }
        set { LinkMode = (int)value; }
    }

    internal DualLayoutSettings Copy()
    {
        return new DualLayoutSettings
        {
            LinkMode = LinkMode,
            Hi75OffsetX = Hi75OffsetX,
            Hi75OffsetY = Hi75OffsetY
        };
    }

    internal void ApplyPreset(string preset)
    {
        switch (preset)
        {
            case "65-left":
                Hi75OffsetX = 17.25f;
                Hi75OffsetY = -0.5f;
                break;
            case "75-left":
                Hi75OffsetX = -17.25f;
                Hi75OffsetY = -0.5f;
                break;
            case "65-top":
                Hi75OffsetX = 0f;
                Hi75OffsetY = 6.0f;
                break;
            case "75-top":
                Hi75OffsetX = 0f;
                Hi75OffsetY = -7.0f;
                break;
        }
    }

    internal static DualLayoutSettings Load(string path)
    {
        if (!File.Exists(path)) return new DualLayoutSettings();
        using (var input = File.OpenRead(path))
        {
            var loaded = (DualLayoutSettings)new XmlSerializer(typeof(DualLayoutSettings)).Deserialize(input);
            if (!Enum.IsDefined(typeof(DualLinkMode), loaded.LinkMode))
                loaded.LinkMode = (int)DualLinkMode.CanvasFlow;
            loaded.Hi75OffsetX = Math.Max(-40f, Math.Min(40f, loaded.Hi75OffsetX));
            loaded.Hi75OffsetY = Math.Max(-25f, Math.Min(25f, loaded.Hi75OffsetY));
            return loaded;
        }
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = File.Create(temp))
                new XmlSerializer(typeof(DualLayoutSettings)).Serialize(output, this);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal sealed class DualLayoutCanvas : Control
{
    private const float Width65 = 16.25f, Height65 = 5.0f;
    private const float Width75 = 16.25f, Height75 = 6.0f;
    private const float GridStep = 0.25f;
    private float offsetX, offsetY;
    private int dragging; // 0 = none, 1 = 65X, 2 = Hi75C
    private Point dragStartMouse;
    private float dragStartOffX, dragStartOffY;
    internal event Action LayoutChanged;

    internal float Hi75OffsetX { get { return offsetX; } set { offsetX = Clamp(Snap(value), -35f, 35f); Invalidate(); } }
    internal float Hi75OffsetY { get { return offsetY; } set { offsetY = Clamp(Snap(value), -20f, 20f); Invalidate(); } }

    internal DualLayoutCanvas(float x, float y)
    {
        offsetX = x;
        offsetY = y;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        AccessibleName = "双键盘摆放位置画布";
    }

    private static float Snap(float value) { return (float)Math.Round(value / GridStep) * GridStep; }
    private static float Clamp(float value, float min, float max) { return Math.Max(min, Math.Min(max, value)); }

    private void GetViewport(out float scale, out float originX, out float originY)
    {
        float minX = Math.Min(0, offsetX);
        float minY = Math.Min(0, offsetY);
        float maxX = Math.Max(Width65, offsetX + Width75);
        float maxY = Math.Max(Height65, offsetY + Height75);
        float worldW = Math.Max(36f, maxX - minX + 6f);
        float worldH = Math.Max(14f, maxY - minY + 6f);
        scale = Math.Min((ClientSize.Width - 28f) / worldW, (ClientSize.Height - 28f) / worldH);
        scale = Math.Max(5f, Math.Min(18f, scale));
        float centerX = (minX + maxX) / 2f;
        float centerY = (minY + maxY) / 2f;
        originX = ClientSize.Width / 2f - centerX * scale;
        originY = ClientSize.Height / 2f - centerY * scale;
    }

    private RectangleF BoardRect(bool is75, float scale, float originX, float originY)
    {
        float x = is75 ? offsetX : 0f;
        float y = is75 ? offsetY : 0f;
        float w = is75 ? Width75 : Width65;
        float h = is75 ? Height75 : Height65;
        return new RectangleF(originX + x * scale, originY + y * scale, w * scale, h * scale);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        float scale, ox, oy;
        GetViewport(out scale, out ox, out oy);
        var r75 = BoardRect(true, scale, ox, oy);
        var r65 = BoardRect(false, scale, ox, oy);
        if (r75.Contains(e.Location)) dragging = 2;
        else if (r65.Contains(e.Location)) dragging = 1;
        else return;
        dragStartMouse = e.Location;
        dragStartOffX = offsetX;
        dragStartOffY = offsetY;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging == 0) return;
        float scale, ox, oy;
        GetViewport(out scale, out ox, out oy);
        float dx = (e.X - dragStartMouse.X) / scale;
        float dy = (e.Y - dragStartMouse.Y) / scale;
        if (dragging == 2)
        {
            offsetX = Clamp(Snap(dragStartOffX + dx), -35f, 35f);
            offsetY = Clamp(Snap(dragStartOffY + dy), -20f, 20f);
        }
        else
        {
            // Dragging 65X moves Hi75C inversely in relative coordinates.
            offsetX = Clamp(Snap(dragStartOffX - dx), -35f, 35f);
            offsetY = Clamp(Snap(dragStartOffY - dy), -20f, 20f);
        }
        Invalidate();
        var changed = LayoutChanged;
        if (changed != null) changed();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (dragging != 0)
        {
            dragging = 0;
            Capture = false;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new RectangleF(0, 0, ClientSize.Width, ClientSize.Height);
        using (var bg = new LinearGradientBrush(bounds, Color.FromArgb(24, 33, 58), Color.FromArgb(14, 20, 36), 35))
        using (var path = LightingTheme.Rounded(bounds, 12))
            g.FillPath(bg, path);

        float scale, ox, oy;
        GetViewport(out scale, out ox, out oy);

        // Draw subtle alignment grid
        using (var gridPen = new Pen(Color.FromArgb(30, 140, 170, 220)))
        {
            float step = scale * 2f;
            if (step >= 10f)
            {
                for (float gx = ox % step; gx < ClientSize.Width; gx += step)
                    g.DrawLine(gridPen, gx, 8, gx, ClientSize.Height - 8);
                for (float gy = oy % step; gy < ClientSize.Height; gy += step)
                    g.DrawLine(gridPen, 8, gy, ClientSize.Width - 8, gy);
            }
        }

        DrawBoard(g, BoardRect(false, scale, ox, oy), "TANNSEN 65X", "65% · 5 行",
            Color.FromArgb(62, 118, 255), dragging == 1);
        DrawBoard(g, BoardRect(true, scale, ox, oy), "LEOBOG Hi75C", "75% · 6 行 + 旋钮",
            Color.FromArgb(52, 209, 191), dragging == 2);

        // Draw connecting direction arrow between board centers
        var c65 = CenterOf(BoardRect(false, scale, ox, oy));
        var c75 = CenterOf(BoardRect(true, scale, ox, oy));
        using (var linkPen = new Pen(Color.FromArgb(120, 255, 255, 255), 1.5f) { DashStyle = DashStyle.Dash })
            g.DrawLine(linkPen, c65, c75);
    }

    private static PointF CenterOf(RectangleF r) { return new PointF(r.Left + r.Width / 2f, r.Top + r.Height / 2f); }

    private void DrawBoard(Graphics g, RectangleF rect, string title, string detail, Color accent, bool active)
    {
        using (var path = LightingTheme.Rounded(rect, 9))
        using (var fill = new SolidBrush(Color.FromArgb(active ? 75 : 48, accent)))
        using (var edge = new Pen(active ? Color.White : accent, active ? 2.2f : 1.6f))
        using (var titleFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold))
        using (var subFont = new Font("Microsoft YaHei UI", 8f))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.FillPath(fill, path);
            g.DrawPath(edge, path);
            var topHalf = new RectangleF(rect.X, rect.Y + rect.Height * 0.16f, rect.Width, rect.Height * 0.40f);
            var botHalf = new RectangleF(rect.X, rect.Y + rect.Height * 0.54f, rect.Width, rect.Height * 0.34f);
            g.DrawString(title, titleFont, Brushes.White, topHalf, format);
            using (var subBrush = new SolidBrush(Color.FromArgb(205, 224, 245)))
                g.DrawString(detail, subFont, subBrush, botHalf, format);
        }
    }
}

internal sealed class DualLayoutDialog : Form
{
    private readonly DualLayoutCanvas canvas;
    private readonly ComboBox modeCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly NumericUpDown offsetXInput = new NumericUpDown { Minimum = -35, Maximum = 35, DecimalPlaces = 2, Increment = 0.25M, Width = 78 };
    private readonly NumericUpDown offsetYInput = new NumericUpDown { Minimum = -20, Maximum = 20, DecimalPlaces = 2, Increment = 0.25M, Width = 78 };
    private bool syncing;
    internal DualLayoutSettings Settings { get; private set; }
    internal event Action<DualLayoutSettings> PreviewChanged;

    internal DualLayoutDialog(DualLayoutSettings current)
    {
        Settings = current.Copy();
        Text = "双键盘摆放与光效互动";
        Font = new Font("Microsoft YaHei UI", 10);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 495);
        MinimumSize = new Size(600, 470);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 6 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        Controls.Add(root);

        var modeRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        modeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        modeRow.Controls.Add(new Label { Text = "互动方式", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        modeCombo.Items.AddRange(new object[]
        {
            "跨键盘大画布流动（灯效与按键波纹跨过间隙连续传播）",
            "双键盘同步镜像（两把键盘同步播放并对称呼应按键）",
            "跨键盘双向接力（敲击任意键盘，另一把键盘同步接力涟漪）"
        });
        modeCombo.SelectedIndex = (int)Settings.Mode;
        modeCombo.SelectedIndexChanged += delegate { PushLiveUpdate(); };
        modeRow.Controls.Add(modeCombo, 1, 0);
        root.Controls.Add(modeRow, 0, 0);

        var presets = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 2, 0, 0) };
        presets.Controls.Add(new Label { Text = "快速摆放", AutoSize = true, Margin = new Padding(0, 7, 8, 0) });
        presets.Controls.Add(PresetButton("65X 左 · Hi75C 右", "65-left"));
        presets.Controls.Add(PresetButton("Hi75C 左 · 65X 右", "75-left"));
        presets.Controls.Add(PresetButton("65X 上 · Hi75C 下", "65-top"));
        presets.Controls.Add(PresetButton("Hi75C 上 · 65X 下", "75-top"));
        root.Controls.Add(presets, 0, 1);

        canvas = new DualLayoutCanvas(Settings.Hi75OffsetX, Settings.Hi75OffsetY) { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 6) };
        canvas.LayoutChanged += delegate { SyncFromCanvas(); PushLiveUpdate(); };
        root.Controls.Add(canvas, 0, 2);

        var fine = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
        fine.Controls.Add(new Label { Text = "Hi75C 相对 65X 位置（单位：键宽 u）   水平 X：", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
        fine.Controls.Add(offsetXInput);
        fine.Controls.Add(new Label { Text = "   垂直 Y：", AutoSize = true, Margin = new Padding(6, 6, 4, 0) });
        fine.Controls.Add(offsetYInput);
        offsetXInput.ValueChanged += delegate { SyncFromInputs(); PushLiveUpdate(); };
        offsetYInput.ValueChanged += delegate { SyncFromInputs(); PushLiveUpdate(); };
        root.Controls.Add(fine, 0, 3);

        root.Controls.Add(new Label
        {
            Text = "提示：直接用鼠标拖动上方任意一把键盘即可按真实桌面位置摆放，实体键盘会同步预览。",
            ForeColor = LightingTheme.Muted,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 0)
        }, 0, 4);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 4, 0, 0) };
        var ok = new Button { Text = "保存摆放", AutoSize = true, DialogResult = DialogResult.OK, MinimumSize = new Size(92, 34) };
        var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel, MinimumSize = new Size(80, 34) };
        actions.Controls.Add(ok);
        actions.Controls.Add(cancel);
        root.Controls.Add(actions, 0, 5);

        AcceptButton = ok;
        CancelButton = cancel;
        SyncFromCanvas();
        LightingTheme.StyleDialog(this, ok);
    }

    private Button PresetButton(string text, string key)
    {
        var btn = new Button { Text = text, AutoSize = true, Height = 29 };
        btn.Click += delegate
        {
            Settings.ApplyPreset(key);
            canvas.Hi75OffsetX = Settings.Hi75OffsetX;
            canvas.Hi75OffsetY = Settings.Hi75OffsetY;
            SyncFromCanvas();
            PushLiveUpdate();
        };
        return btn;
    }

    private void SyncFromCanvas()
    {
        syncing = true;
        try
        {
            offsetXInput.Value = (decimal)canvas.Hi75OffsetX;
            offsetYInput.Value = (decimal)canvas.Hi75OffsetY;
        }
        finally { syncing = false; }
    }

    private void SyncFromInputs()
    {
        if (syncing) return;
        canvas.Hi75OffsetX = (float)offsetXInput.Value;
        canvas.Hi75OffsetY = (float)offsetYInput.Value;
    }

    private void PushLiveUpdate()
    {
        Settings.LinkMode = Math.Max(0, modeCombo.SelectedIndex);
        Settings.Hi75OffsetX = canvas.Hi75OffsetX;
        Settings.Hi75OffsetY = canvas.Hi75OffsetY;
        var notify = PreviewChanged;
        if (notify != null) notify(Settings.Copy());
    }
}
