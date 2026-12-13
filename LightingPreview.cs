using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class KeyboardPreview : Control
{
    internal const int Heart = 13, Music = 14, Aurora = 15;
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly Timer frame = new Timer { Interval = 33 };
    private readonly Key[][] rows;
    private readonly Font keyFont = new Font("Segoe UI", 7.5f);
    private int effect;
    internal int Effect
    {
        get { return effect; }
        set { if (effect != value) { effect = value; animationTime = 0; } }
    }
    internal int Speed = 3;
    internal int Brightness = 255;
    internal Color Tint { get; set; }
    internal float AudioLevel;
    private double animationTime;

    private struct Key
    {
        internal string Name;
        internal float Start, Width;
        internal int LightIndex;
        internal Key(string name, float start, float width, int lightIndex) { Name = name; Start = start; Width = width; LightIndex = lightIndex; }
    }

    internal KeyboardPreview()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.Graphic;
        Tint = Color.DeepSkyBlue;
        AccessibleName = "随设置变化的键盘灯光预览";
        rows = new[]
        {
            Row("Esc 1 2 3 4 5 6 7 8 9 0 - = ⌫:2", 0,17,18,19,20,21,22,23,24,25,26,27,28,29),
            Row("Tab:1.5 Q W E R T Y U I O P [ ] \\:1.5 PgUp", 37,38,39,40,41,42,43,44,45,46,47,48,49,50,32),
            Row("Caps:1.75 A S D F G H J K L ; ' Enter:2.25 PgDn", 58,59,60,61,62,63,64,65,66,67,68,69,71,53),
            Row("Shift:2.25 Z X C V B N M , . / Shift:1.75 ↑", 76,78,79,80,81,82,83,84,85,86,87,89,90),
            Row("Ctrl:1.25 Win:1.25 Alt:1.25 Space:6.25 Alt Fn Ctrl ← ↓ →", 95,96,97,98,99,100,103,104,105,106)
        };
        frame.Tick += delegate
        {
            double delta = elapsed.Elapsed.TotalSeconds;
            elapsed.Restart();
            animationTime += Math.Min(delta, .1) * (.55 + .22 * Speed);
            Invalidate();
        };
    }

    private static Key[] Row(string definition, params int[] lightIndices)
    {
        var parts = definition.Split(' ');
        var row = new Key[parts.Length];
        float position = 0;
        for (int index = 0; index < row.Length; index++)
        {
            var pieces = parts[index].Split(':');
            float width = pieces.Length == 2 ? float.Parse(pieces[1], System.Globalization.CultureInfo.InvariantCulture) : 1;
            if (index == parts.Length - 1 && (pieces[0] == "PgUp" || pieces[0] == "PgDn" || pieces[0] == "↑") || pieces[0] == "←")
                position += .25f;
            row[index] = new Key(pieces[0], position, width, lightIndices[index]);
            position += width;
        }
        return row;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (Visible) { elapsed.Restart(); frame.Start(); }
        else frame.Stop();
        base.OnVisibleChanged(e);
    }

    private static double Limit(double value) { return Math.Max(0, Math.Min(1, value)); }
    private static Color Mix(Color a, Color b, double t)
    {
        t = Limit(t);
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    private static Color Spectrum(double phase)
    {
        return Color.FromArgb(
            (int)(135 + 120 * Math.Cos(phase)),
            (int)(135 + 120 * Math.Cos(phase - 2.094)),
            (int)(135 + 120 * Math.Cos(phase + 2.094)));
    }

    private Color Light(double x, int row, double t, out double amount)
    {
        double distance = Math.Sqrt(Math.Pow((x - 7.7) / 2.2, 2) + Math.Pow(row - 2, 2));
        double wave = .5 + .5 * Math.Cos(x * .58 - t * 3 + row * .48);
        Color shade = Effect == 2 || Effect == 9 || Effect == 12 ? Spectrum(x * .44 + row * .26 - t * 2.2) : Tint;
        amount = .7;
        switch (Effect)
        {
            case Heart:
                string[] shape = { "0110110", "1111111", "1111111", "0111110", "0001000" };
                int column = (int)Math.Floor(x - 4.3);
                bool inHeart = column >= 0 && column < 7 && shape[row][column] == '1';
                double loop = t % 4.1;
                double tip = 19 * loop / 2.2 - 2.4;
                double trail = tip - x;
                double arrowRow = 3.75 - x * .20;
                bool shaft = trail >= -.5 && trail <= 4.6 && Math.Abs(row - arrowRow) < .42;
                bool head = trail >= -.55 && trail <= 1.5 && Math.Abs(row - arrowRow) < .32 + Math.Max(0, trail) * .65;
                if ((shaft || head) && loop < 2.3) { amount = head ? 1 : .84; return Color.FromArgb(255, 211, 103); }
                amount = inHeart ? .65 + .25 * Math.Cos(t * 4) : .12;
                return inHeart ? Color.FromArgb(255, 57, 108) : Color.White;
            case Music:
                double pulse = AudioLevel * Limit(1.2 - distance * .17 + AudioLevel * .6);
                amount = .12 + .88 * pulse;
                return Mix(Color.White, Mix(Color.FromArgb(38, 237, 226), Color.FromArgb(239, 93, 255), AudioLevel), Limit(pulse * 2));
            case Aurora:
                amount = .13 + .87 * wave * wave;
                return Mix(Color.FromArgb(40, 198, 220), Color.FromArgb(171, 105, 255), .5 + .5 * Math.Cos(row - t + x * .25));
            case 0: amount = .25 + .75 * wave; break;
            case 1: amount = .16 + .8 * wave * wave; break;
            case 2: return shade;
            case 3: amount = .25 + .75 * (.5 + .5 * Math.Cos(x * .92 + t * 3 - row)); break;
            case 4: amount = Limit(1 - Math.Abs(x - (t * 7 % 16)) * .85 - Math.Abs(row - (int)(t * 2) % 5) * .8); break;
            case 5: amount = .08 + .92 * (.5 + .5 * Math.Cos(t * 2.5)); break;
            case 6: amount = 1; return shade;
            case 7: amount = Limit(1 - Math.Abs(distance - t * 2.4 % 4.6) * 1.35); break;
            case 8: amount = (.5 + .5 * Math.Cos(distance * 2 + t * 4 + row * 1.4)); break;
            case 9: amount = .38 + .62 * wave; return shade;
            case 10: amount = Limit(1 - Math.Abs(Math.Abs(x - 7.7) - t * 6.0 % 8.2) * .95); break;
            case 11:
                double index = row * 16 + (row % 2 == 0 ? x : 16 - x);
                double tail = (t * 24 - index + 80) % 80;
                amount = Limit(1 - tail / 13);
                break;
            case 12: amount = .2 + .8 * Limit(1 - Math.Abs(distance - (4.6 - t * 2.4 % 4.6)) * .9); return shade;
        }
        return shade;
    }

    internal byte[] MakeFrame()
    {
        var frameData = new byte[436];
        for (int row = 0; row < rows.Length; row++)
        foreach (var key in rows[row])
        {
            double amount;
            var tint = Light(key.Start + key.Width / 2, row, animationTime, out amount);
            var rgb = Mix(Color.Black, tint, amount * Brightness / 255.0);
            int index = key.LightIndex * 4;
            frameData[index] = rgb.R;
            frameData[index + 1] = rgb.G;
            frameData[index + 2] = rgb.B;
            frameData[index + 3] = 255;
        }
        return frameData;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(Color.FromArgb(229, 237, 234));
        float unit = Math.Min((ClientSize.Width - 12) / 16.25f, (ClientSize.Height - 10) / 5f);
        if (unit < 3) return;
        g.TranslateTransform((ClientSize.Width - unit * 16.25f) / 2, (ClientSize.Height - unit * 5) / 2);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(Color.Black))
        using (var text = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.None })
        {
            var background = Color.FromArgb(29, 45, 46);
            for (int row = 0; row < rows.Length; row++)
            foreach (var key in rows[row])
            {
                double amount;
                Color light = Light(key.Start + key.Width / 2, row, animationTime, out amount);
                var fill = Mix(background, light, amount * Brightness / 255.0);
                var box = new RectangleF(key.Start * unit + 2, row * unit + 2, key.Width * unit - 4, unit - 4);
                brush.Color = fill;
                g.FillRectangle(brush, box);
                if (unit >= 19)
                {
                    brush.Color = fill.GetBrightness() > .55 ? Color.FromArgb(16, 28, 31) : Color.WhiteSmoke;
                    g.DrawString(key.Name, keyFont, brush, box, text);
                }
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { frame.Dispose(); keyFont.Dispose(); }
        base.Dispose(disposing);
    }
}

internal sealed class LivePreviewOutput
{
    private readonly KeyboardPreview preview;
    private Task session = Task.FromResult(0);
    private bool stopRequested;
    internal bool IsActive { get { return !session.IsCompleted; } }
    internal event Action<Exception> Failed;

    internal LivePreviewOutput(KeyboardPreview preview) { this.preview = preview; }

    internal void Start()
    {
        if (IsActive) return;
        stopRequested = false;
        session = StreamFrames();
    }

    internal Task Stop()
    {
        stopRequested = true;
        return session;
    }

    private async Task StreamFrames()
    {
        try
        {
            using (var device = await Task.Run(() => Keyboard65X.Open()))
            {
                if (stopRequested) return;
                ExceptionDispatchInfo failure = null;
                try
                {
                    await device.StartLive();
                    byte[] previous = null;
                    while (!stopRequested)
                    {
                        byte[] frame = preview.MakeFrame();
                        if (previous == null || !frame.SequenceEqual(previous))
                        {
                            await device.WriteLiveFrame(frame);
                            previous = frame;
                        }
                        await Task.Delay(40);
                    }
                }
                catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }
                await device.StopLive();
                if (failure != null) failure.Throw();
            }
        }
        catch (Exception error)
        {
            var failed = Failed;
            if (failed != null) failed(error);
        }
    }
}

internal sealed class SystemAudioLevel : IDisposable
{
    private readonly IMeter meter;

    internal SystemAudioLevel()
    {
        var enumerator = (IEndpoints)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        IEndpoint endpoint = null;
        try
        {
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0, 0, out endpoint));
            var iid = typeof(IMeter).GUID;
            object instance;
            Marshal.ThrowExceptionForHR(endpoint.Activate(ref iid, 23, IntPtr.Zero, out instance));
            meter = (IMeter)instance;
        }
        finally
        {
            if (endpoint != null) Marshal.ReleaseComObject(endpoint);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    internal float Peak()
    {
        float value;
        Marshal.ThrowExceptionForHR(meter.GetPeakValue(out value));
        return value;
    }

    public void Dispose() { Marshal.ReleaseComObject(meter); }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpoints
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr endpoints);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IEndpoint endpoint);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpoint
    {
        [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMeter
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }
}

internal sealed class EffectGallery : Form
{
    private readonly KeyboardPreview preview = new KeyboardPreview { Dock = DockStyle.Fill };
    private readonly ComboBox effects = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 175 };
    private readonly Label status = new Label { Dock = DockStyle.Fill };
    private readonly Timer poll = new Timer { Interval = 25 };
    private SystemAudioLevel audio;
    private readonly LivePreviewOutput output;
    private bool closing;

    internal EffectGallery()
    {
        Text = "创意灯效预览";
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.FromArgb(246, 248, 247);
        ForeColor = Color.FromArgb(25, 47, 41);
        ClientSize = new Size(650, 355);
        MinimumSize = new Size(575, 385);
        StartPosition = FormStartPosition.CenterParent;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22), ColumnCount = 1, RowCount = 5 };
        foreach (int height in new[] { 38, 28, 44 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        Controls.Add(layout);
        layout.Controls.Add(new Label { Text = "创意灯效", AutoSize = true, Font = new Font(Font.FontFamily, 18, FontStyle.Bold) }, 0, 0);
        layout.Controls.Add(new Label { Text = "实体键盘实时播放 · 关闭此窗口后恢复板载灯光", AutoSize = true }, 0, 1);
        effects.AccessibleName = "创意灯效";
        effects.Items.AddRange(new object[] { "一箭穿心", "音乐律动", "极光扫过" });
        effects.SelectedIndexChanged += delegate { SelectEffect(); };
        layout.Controls.Add(effects, 0, 2);
        layout.Controls.Add(preview, 0, 3);
        layout.Controls.Add(status, 0, 4);
        poll.Tick += delegate
        {
            try { preview.AudioLevel = Math.Max(preview.AudioLevel * .86f, Math.Min(1, audio.Peak() * 2)); }
            catch (COMException) { StopMeter(); status.Text = "音频输出已断开，请重新选择音乐律动。"; }
        };
        output = new LivePreviewOutput(preview);
        output.Failed += error => status.Text = "实体键盘预览失败：" + error.Message;
        effects.SelectedIndex = 0;
        Shown += delegate { output.Start(); };
    }

    private void SelectEffect()
    {
        StopMeter();
        preview.Effect = KeyboardPreview.Heart + effects.SelectedIndex;
        if (preview.Effect == KeyboardPreview.Music)
        {
            try { audio = new SystemAudioLevel(); poll.Start(); status.Text = "播放一首歌，预览会随系统输出音量变化。"; }
            catch (COMException) { status.Text = "Windows 当前没有可读取的音频输出。"; }
        }
        else status.Text = "";
        preview.Invalidate();
    }

    private void StopMeter()
    {
        poll.Stop();
        if (audio != null) { audio.Dispose(); audio = null; }
        preview.AudioLevel = 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { StopMeter(); poll.Dispose(); }
        base.Dispose(disposing);
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!output.IsActive) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        StopMeter();
        await output.Stop();
        Close();
    }
}
