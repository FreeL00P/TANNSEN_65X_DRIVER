using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class AiStatusDialog
{
    private readonly KeyboardPreview effectPreview = new KeyboardPreview { Dock = DockStyle.Fill, Effect = KeyboardPreview.AiStatusEffect };
    private readonly ComboBox phaseList = new ComboBox();
    private readonly ComboBox templateList = new ComboBox();
    private readonly ComboBox patternList = new ComboBox();
    private readonly ComboBox zoneList = new ComboBox();
    private readonly Button ink = new Button { Text = "选色…", Width = 92 };
    private readonly Label hex = new Label { Anchor = AnchorStyles.Left, AutoSize = true };
    private readonly Label regionHint = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly TrackBar rate = new TrackBar { Minimum = 1, Maximum = 10, TickStyle = TickStyle.None };
    private readonly TrackBar dimmer = new TrackBar { Minimum = 0, Maximum = 100, TickStyle = TickStyle.None };
    private readonly Label rateValue = new Label { Anchor = AnchorStyles.Left, AutoSize = true };
    private readonly Label dimmerValue = new Label { Anchor = AnchorStyles.Left, AutoSize = true };
    private readonly CheckBox previewHardware = new CheckBox { Text = "实时预览到实体键盘", Checked = true, AutoSize = true };
    private bool filling, editingEffects = true;
    internal AiLightProfile Draft { get; private set; }
    internal event Action<AiPhase, AiStateStyle> HardwarePreview;
    private AiPhase EditingPhase { get { return (AiPhase)phaseList.SelectedIndex; } }

    private Control BuildEffectsPage(AiPhase initial)
    {
        var editor = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 2, RowCount = 10 };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (int size in new[] { 29, 32, 32, 32, 32, 34, 37, 37, 35 })
            editor.RowStyles.Add(new RowStyle(SizeType.Absolute, size));

        Span(editor, effectPreview, 0);
        Span(editor, regionHint, 1);
        Field(editor, "AI 状态", phaseList, 2, new[] { "空闲", "思考中", "执行中", "待用户选择", "用户输入中", "执行完毕" });
        Field(editor, "模板", templateList, 3, AiLightProfile.Templates);
        Field(editor, "动画", patternList, 4, AiLightProfile.PatternNames);
        Field(editor, "亮区", zoneList, 5, AiLightProfile.ZoneNames);

        var colorRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        colorRow.Controls.Add(ink);
        colorRow.Controls.Add(hex);
        editor.Controls.Add(new Label { Text = "颜色", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 6);
        editor.Controls.Add(colorRow, 1, 6);
        Slider(editor, "速度", rate, rateValue, 7);
        Slider(editor, "亮度", dimmer, dimmerValue, 8);
        Span(editor, previewHardware, 9);

        phaseList.SelectedIndex = (int)initial;
        LoadEffectControls();
        phaseList.SelectedIndexChanged += delegate { LoadEffectControls(); };
        templateList.SelectedIndexChanged += delegate
        {
            if (filling || templateList.SelectedIndex < 0 || templateList.SelectedIndex == AiLightProfile.Templates.Length - 1) return;
            Draft.States[(int)EditingPhase] = AiLightProfile.ApplyTemplate(templateList.SelectedIndex, EditingPhase, Draft.For(EditingPhase));
            LoadEffectControls(templateList.SelectedIndex);
        };
        patternList.SelectedIndexChanged += delegate { EditStyle(style => style.Pattern = patternList.SelectedIndex); };
        zoneList.SelectedIndexChanged += delegate
        {
            EditStyle(style =>
            {
                if (zoneList.SelectedIndex == (int)AiLightZone.Custom && style.Keys.Length == 0)
                    style.Keys = effectPreview.AiZoneLedIndices(style);
                style.Zone = zoneList.SelectedIndex;
            });
        };
        rate.ValueChanged += delegate { EditStyle(style => style.Speed = rate.Value); };
        dimmer.ValueChanged += delegate { EditStyle(style => style.Brightness = dimmer.Value); };
        ink.Click += delegate
        {
            using (var picker = new ColorDialog { FullOpen = true, Color = Color.FromArgb(Draft.For(EditingPhase).ColorArgb) })
                if (picker.ShowDialog(this) == DialogResult.OK) EditStyle(style => style.ColorArgb = picker.Color.ToArgb());
        };
        effectPreview.KeyClicked += led =>
        {
            EditStyle(style =>
            {
                var keys = (style.Zone == (int)AiLightZone.Custom ? style.Keys : effectPreview.AiZoneLedIndices(style)).ToList();
                if (!keys.Remove(led)) keys.Add(led);
                style.Keys = keys.ToArray();
                style.Zone = (int)AiLightZone.Custom;
            });
        };
        previewHardware.CheckedChanged += delegate { UpdateEffectPreview(); };
        Shown += delegate { UpdateEffectPreview(); };
        return editor;
    }

    private void EditStyle(Action<AiStateStyle> update)
    {
        if (filling) return;
        var style = Draft.For(EditingPhase).Copy();
        update(style);
        Draft.States[(int)EditingPhase] = style;
        LoadEffectControls(AiLightProfile.Templates.Length - 1);
    }

    private void LoadEffectControls(int template = -1)
    {
        var style = Draft.For(EditingPhase);
        var defaults = AiLightProfile.Defaults.For(EditingPhase);
        filling = true;
        try
        {
            bool isDefault = style.Pattern == defaults.Pattern && style.Zone == defaults.Zone &&
                style.ColorArgb == defaults.ColorArgb && style.Speed == defaults.Speed && style.Brightness == defaults.Brightness;
            templateList.SelectedIndex = template >= 0 ? template : isDefault ? 0 : AiLightProfile.Templates.Length - 1;
            patternList.SelectedIndex = style.Pattern;
            zoneList.SelectedIndex = style.Zone;
            rate.Value = style.Speed;
            rate.Enabled = style.Pattern != (int)AiLightPattern.Solid;
            dimmer.Value = style.Brightness;
            rateValue.Text = rate.Enabled ? style.Speed + " / 10" : "常亮";
            dimmerValue.Text = style.Brightness + "%";
            var color = Color.FromArgb(style.ColorArgb);
            ink.BackColor = color;
            ink.UseVisualStyleBackColor = false;
            ink.ForeColor = color.GetBrightness() > .60 ? Color.Black : Color.White;
            hex.Text = String.Format("#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
            regionHint.Text = String.Format("当前亮区 {0} 个键。点击上方键帽可增减。", effectPreview.AiZoneLedIndices(style).Length);
        }
        finally { filling = false; }
        UpdateEffectPreview();
    }

    private void UpdateEffectPreview()
    {
        if (phaseList.SelectedIndex < 0) return;
        var style = Draft.For(EditingPhase);
        effectPreview.SetAiStatus(EditingPhase, null, style);
        effectPreview.Invalidate();
        var notify = HardwarePreview;
        if (notify != null) notify(EditingPhase, editingEffects && previewHardware.Checked ? style : null);
    }

    private static void Span(TableLayoutPanel layout, Control control, int row)
    {
        layout.Controls.Add(control, 0, row);
        layout.SetColumnSpan(control, 2);
    }

    private static void Field(TableLayoutPanel layout, string label, ComboBox combo, int row, string[] items)
    {
        combo.AccessibleName = label;
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.Dock = DockStyle.Fill;
        combo.Items.AddRange(items);
        layout.Controls.Add(new Label { Text = label, Anchor = AnchorStyles.Left, AutoSize = true }, 0, row);
        layout.Controls.Add(combo, 1, row);
    }

    private static void Slider(TableLayoutPanel layout, string label, TrackBar track, Label value, int row)
    {
        track.AccessibleName = label;
        track.Dock = DockStyle.Fill;
        var rail = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        rail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rail.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
        rail.Controls.Add(track, 0, 0);
        rail.Controls.Add(value, 1, 0);
        layout.Controls.Add(new Label { Text = label, Anchor = AnchorStyles.Left, AutoSize = true }, 0, row);
        layout.Controls.Add(rail, 1, row);
    }
}
