using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Serialization;

public sealed class EffectFrame
{
    public int DurationMs = 500;
    public byte[] Colors = new byte[436];

    internal EffectFrame Copy()
    {
        return new EffectFrame { DurationMs = DurationMs, Colors = (byte[])Colors.Clone() };
    }

    internal void Paint(int led, Color color)
    {
        int offset = led * 4;
        if (offset < 0) return;
        if (Colors.Length < offset + 4) Array.Resize(ref Colors, Math.Max(offset + 4, KeyboardHi75C.LedCount * 4));
        Colors[offset] = color.R;
        Colors[offset + 1] = color.G;
        Colors[offset + 2] = color.B;
        Colors[offset + 3] = 255;
    }

    internal static EffectFrame ForModel(KeyboardModel model)
    {
        return new EffectFrame { Colors = new byte[KeyboardProfile.For(model).FrameBytes] };
    }
}

public sealed class CustomEffect
{
    public string Id = Guid.NewGuid().ToString("N");
    public string Name = "";
    public List<EffectFrame> Frames = new List<EffectFrame>();

    internal CustomEffect Copy(bool asNew)
    {
        return new CustomEffect { Id = asNew ? Guid.NewGuid().ToString("N") : Id, Name = Name, Frames = Frames.Select(frame => frame.Copy()).ToList() };
    }

    internal EffectFrame At(double timeMs)
    {
        int elapsed = (int)(timeMs % Frames.Sum(frame => frame.DurationMs));
        foreach (var frame in Frames)
        {
            if (elapsed < frame.DurationMs) return frame;
            elapsed -= frame.DurationMs;
        }
        return Frames[0];
    }
}

public sealed class EffectLibrary
{
    public List<CustomEffect> Effects = new List<CustomEffect>();
    public EffectFrame BoardFrame;

    internal static readonly string DefaultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tannsen65XLighting", "effects.xml");
    internal static string PathFor(KeyboardModel model, string customPath = null)
    {
        if (customPath != null) return customPath;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tannsen65XLighting", KeyboardProfile.For(model).LibraryFileName);
    }
    private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(EffectLibrary));

    private static bool IsValidFrameLength(int length) { return length == 436 || length == 504; }

    internal static EffectLibrary Load(string path)
    {
        if (!File.Exists(path)) return new EffectLibrary();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 9000000 };
        using (var reader = XmlReader.Create(path, settings))
        {
            var library = (EffectLibrary)Serializer.Deserialize(reader);
            if (library.Effects.Count > 128 ||
                library.Effects.Any(effect => effect == null || String.IsNullOrWhiteSpace(effect.Id) ||
                    String.IsNullOrWhiteSpace(effect.Name) || effect.Name.Length > 48 ||
                    effect.Frames == null || effect.Frames.Count < 1 || effect.Frames.Count > 64 ||
                    effect.Frames.Any(frame => frame == null || frame.Colors == null || !IsValidFrameLength(frame.Colors.Length) ||
                        frame.DurationMs < 250 || frame.DurationMs > 10000)) ||
                library.Effects.Select(effect => effect.Id).Distinct().Count() != library.Effects.Count ||
                (library.BoardFrame != null && (library.BoardFrame.Colors == null || !IsValidFrameLength(library.BoardFrame.Colors.Length))))
                throw new InvalidDataException("自定义灯效文件格式异常。");
            return library;
        }
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew))
            {
                Serializer.Serialize(stream, this);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

internal sealed class CustomEffectEditor : Form
{
    private readonly TextBox name = new TextBox { MaxLength = 48, Width = 245, AccessibleName = "灯效名称" };
    private readonly ListBox timeline = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, AccessibleName = "动画帧" };
    private readonly NumericUpDown duration = new NumericUpDown { Minimum = 250, Maximum = 10000, Increment = 50, Width = 85, AccessibleName = "帧时长（毫秒）" };
    private readonly KeyboardPreview surface = new KeyboardPreview { Dock = DockStyle.Fill, Brightness = 255 };
    private readonly KeyboardModel model;
    private readonly Label status = new Label { Dock = DockStyle.Fill };
    private readonly Button play = new Button { Text = "播放动画", AutoSize = true };
    private readonly Button brush = new Button { AutoSize = true };
    private readonly LivePreviewOutput output;
    private readonly CustomEffect draft;
    private readonly Func<CustomEffect, bool> save;
    private Color paint = Color.FromArgb(255, 57, 108);
    private bool loading, playing, closing;
    internal CustomEffect Saved { get; private set; }

    internal CustomEffectEditor(CustomEffect source, Func<CustomEffect, bool> save, KeyboardModel model = KeyboardModel.Tannsen65X)
    {
        this.save = save;
        this.model = model;
        surface.SetModel(model);
        draft = source == null ? new CustomEffect() : source.Copy(false);
        if (source == null) draft.Frames.Add(EffectFrame.ForModel(model));
        name.Text = source == null ? "我的灯效" : draft.Name;
        output = new LivePreviewOutput(surface);
        output.Failed += error => status.Text = "键盘连接失败：" + error.Message;
        Text = "自定义灯效编辑器";
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.FromArgb(246, 248, 247);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(800, 530);
        MinimumSize = new Size(760, 520);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 6, ColumnCount = 1, Padding = new Padding(18, 14, 18, 14) };
        foreach (int height in new[] { 42, 171, 47 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        Controls.Add(layout);
        layout.Controls.Add(Bar(new Label { Text = "灯效名称", AutoSize = true, Margin = new Padding(3, 8, 8, 0) }, name), 0, 0);
        layout.Controls.Add(surface, 0, 1);
        surface.KeyClicked += PaintKey;

        SetBrush(paint);
        brush.Click += delegate
        {
            using (var picker = new ColorDialog { Color = paint, FullOpen = true })
                if (picker.ShowDialog(this) == DialogResult.OK) SetBrush(picker.Color);
        };
        var colors = Bar(brush);
        foreach (var tint in new[] { Color.White, Color.Red, Color.Orange, Color.Gold, Color.LimeGreen, Color.DeepSkyBlue, Color.MediumPurple, Color.Black })
        {
            Color swatch = tint;
            var choice = new Button { Width = 33, Height = 29, FlatStyle = FlatStyle.Flat, BackColor = swatch, AccessibleName = swatch == Color.Black ? "熄灭键灯" : swatch.Name };
            choice.Click += delegate { SetBrush(swatch); };
            colors.Controls.Add(choice);
        }
        colors.Controls.Add(Action("填满", () => Fill(paint)));
        colors.Controls.Add(Action("清空", () => Fill(Color.Black)));
        layout.Controls.Add(colors, 0, 2);
        var frames = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        frames.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155));
        frames.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        frames.Controls.Add(timeline, 0, 0);
        var frameButtons = Bar(
            Action("新增空白帧", () => AddFrame(false)), Action("复制当前帧", () => AddFrame(true)),
            Action("上移", () => MoveFrame(-1)), Action("下移", () => MoveFrame(1)),
            Action("删除当前帧", DeleteFrame),
            new FlowLayoutPanel
            {
                AutoSize = true, WrapContents = false, Margin = new Padding(0),
                Controls = { new Label { Text = "时长（毫秒）", AutoSize = true, Margin = new Padding(4, 8, 4, 0) }, duration }
            });
        frameButtons.WrapContents = true;
        frames.Controls.Add(frameButtons, 1, 0);
        layout.Controls.Add(frames, 0, 3);
        timeline.SelectedIndexChanged += delegate { if (!loading) SelectFrame(); };
        duration.ValueChanged += delegate
        {
            if (loading || playing || timeline.SelectedIndex < 0) return;
            draft.Frames[timeline.SelectedIndex].DurationMs = (int)duration.Value;
            RefreshTimeline(timeline.SelectedIndex);
        };
        play.Click += delegate { TogglePlay(); };
        layout.Controls.Add(Bar(play, Action("保存到首页", () => Save(false)),
            Action("另存为新灯效", () => Save(true)), Action("取消", Close)), 0, 4);
        layout.Controls.Add(status, 0, 5);
        RefreshTimeline(0);
        Shown += delegate { output.Start(); };
    }

    private static FlowLayoutPanel Bar(params Control[] controls)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        row.Controls.AddRange(controls);
        return row;
    }

    private static Button Action(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true, Height = 31 };
        button.Click += delegate { action(); };
        return button;
    }

    private void SetBrush(Color value)
    {
        paint = value;
        brush.Text = value == Color.Black ? "熄灭键灯" : "画笔颜色";
        brush.BackColor = value;
        brush.ForeColor = value.R * .2126 + value.G * .7152 + value.B * .0722 < 136 ? Color.White : Color.Black;
    }

    private void PaintKey(int led)
    {
        if (timeline.SelectedIndex < 0 || playing) return;
        draft.Frames[timeline.SelectedIndex].Paint(led, paint);
        surface.Invalidate();
    }

    private void SelectFrame()
    {
        if (timeline.SelectedIndex < 0) return;
        var frame = draft.Frames[timeline.SelectedIndex];
        loading = true;
        duration.Value = frame.DurationMs;
        loading = false;
        if (!playing) surface.SetCustom(null, frame);
        status.Text = playing ? "正在实体键盘循环播放。" : "点击键位上色，实体键盘会即时更新。";
    }

    private void RefreshTimeline(int index)
    {
        loading = true;
        timeline.Items.Clear();
        for (int i = 0; i < draft.Frames.Count; i++)
            timeline.Items.Add(String.Format("第 {0:00} 帧  ·  {1} ms", i + 1, draft.Frames[i].DurationMs));
        timeline.SelectedIndex = index;
        loading = false;
        SelectFrame();
    }

    private void Fill(Color value)
    {
        if (playing) TogglePlay();
        var frame = draft.Frames[timeline.SelectedIndex];
        foreach (int key in surface.LightIndices) frame.Paint(key, value);
        surface.Invalidate();
    }

    private void AddFrame(bool duplicate)
    {
        if (draft.Frames.Count >= 64) { status.Text = "每个灯效最多 64 帧。"; return; }
        if (playing) TogglePlay();
        int index = timeline.SelectedIndex;
        draft.Frames.Insert(index + 1, duplicate ? draft.Frames[index].Copy() : EffectFrame.ForModel(model));
        RefreshTimeline(index + 1);
    }

    private void MoveFrame(int direction)
    {
        int index = timeline.SelectedIndex, target = index + direction;
        if (target < 0 || target >= draft.Frames.Count) return;
        if (playing) TogglePlay();
        var frame = draft.Frames[index];
        draft.Frames.RemoveAt(index);
        draft.Frames.Insert(target, frame);
        RefreshTimeline(target);
    }

    private void DeleteFrame()
    {
        if (draft.Frames.Count <= 1) { status.Text = "至少保留一帧。"; return; }
        if (playing) TogglePlay();
        int index = timeline.SelectedIndex;
        draft.Frames.RemoveAt(index);
        RefreshTimeline(Math.Min(index, draft.Frames.Count - 1));
    }

    private void TogglePlay()
    {
        playing = !playing;
        play.Text = playing ? "停止播放" : "播放动画";
        timeline.Enabled = duration.Enabled = !playing;
        if (playing) surface.SetCustom(draft, null);
        SelectFrame();
    }

    private void Save(bool asNew)
    {
        string label = name.Text.Trim();
        if (label.Length == 0) { status.Text = "请输入灯效名称。"; return; }
        var result = draft.Copy(asNew);
        result.Name = label;
        if (!save(result)) return;
        Saved = result;
        Close();
    }

#if DIAGNOSTICS
    internal async Task Exercise()
    {
        SetBrush(Color.Red);
        PaintKey(98);
        await WaitForLed(98, Color.Red);
        var sent = output.LastSentFrame;
        for (int led = 0; led < sent.Length / 4; led++)
        {
            if (led != 98 && (sent[led * 4] != 0 || sent[led * 4 + 1] != 0 || sent[led * 4 + 2] != 0))
                throw new InvalidOperationException("A second key was lit in the single-key hardware test.");
        }
        AddFrame(true);
        if (draft.Frames[1].Colors[98 * 4] != 255) throw new InvalidOperationException("Frame duplication lost its color.");
        SetBrush(Color.Blue);
        PaintKey(98);
        duration.Value = 750;
        await WaitForLed(98, Color.Blue);
        Console.WriteLine("Keyboard acknowledged one illuminated key, with all other RGB entries zero.");
        TogglePlay();
        await WaitForLed(98, Color.Red);
        await WaitForLed(98, Color.Blue);
        using (var bitmap = new Bitmap(Width, Height))
        {
            DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
            bitmap.Save("work/editor-test.png");
        }
        name.Text = "Editor test";
        Save(false);
    }

    private async Task WaitForLed(int led, Color expected)
    {
        int index = led * 4;
        for (int retry = 0; retry < 65; retry++)
        {
            var frame = output.LastSentFrame;
            if (frame != null && frame[index] == expected.R && frame[index + 1] == expected.G &&
                frame[index + 2] == expected.B) return;
            await Task.Delay(30);
        }
        throw new InvalidOperationException("The editor color was not acknowledged by the keyboard. " + status.Text);
    }
#endif

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!output.IsActive) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        Enabled = false;
        await output.Stop();
        Close();
    }
}
