using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

internal enum AiLightPattern { Solid, Sweep, Pulse, Wave, ColorSweep }
internal enum AiLightZone { TopRow, TypingArea, HomeRow, WholeBoard, EnterAndArrows, Space, Custom }

public sealed class AiStateStyle
{
    public int Pattern;
    public int Zone;
    public int ColorArgb;
    public int Speed;
    public int Brightness;
    public int[] Keys = new int[0];

    internal AiStateStyle Copy()
    {
        var copy = (AiStateStyle)MemberwiseClone();
        copy.Keys = (int[])Keys.Clone();
        return copy;
    }
}

public sealed class AiLightProfile
{
    public AiStateStyle[] States;
    public bool AutoFollowClients = true;
    public bool DetectTyping = true;
    public bool DetectCodexTurns = true;

    internal static readonly string[] PatternNames = { "常亮", "往返扫描", "呼吸", "流动波纹", "变色扫描" };
    internal static readonly string[] ZoneNames = { "数字键整排", "字母和符号", "ASDF 整排", "全键盘", "回车和方向键", "空格键", "自选键位" };
    internal static readonly string[] Templates = { "默认", "霓虹扫描", "柔光呼吸", "彩虹扫描", "纯色常亮", "自定义" };
    internal static readonly AiLightProfile Defaults = CreateDefault();

    internal AiStateStyle For(AiPhase phase) { return States[(int)phase]; }

    internal AiLightProfile Copy()
    {
        return new AiLightProfile
        {
            States = States.Select(style => style.Copy()).ToArray(),
            AutoFollowClients = AutoFollowClients,
            DetectTyping = DetectTyping,
            DetectCodexTurns = DetectCodexTurns
        };
    }

    private static AiLightProfile CreateDefault()
    {
        return new AiLightProfile
        {
            States = new[]
            {
                Style(AiLightPattern.Pulse, AiLightZone.Space, Color.SlateBlue, 2, 35),
                Style(AiLightPattern.ColorSweep, AiLightZone.TopRow, Color.CornflowerBlue, 8, 100),
                Style(AiLightPattern.Wave, AiLightZone.WholeBoard, Color.Turquoise, 7, 84),
                Style(AiLightPattern.Pulse, AiLightZone.EnterAndArrows, Color.Gold, 5, 100),
                Style(AiLightPattern.Wave, AiLightZone.TypingArea, Color.DeepPink, 7, 100),
                Style(AiLightPattern.Solid, AiLightZone.HomeRow, Color.LimeGreen, 5, 100)
            }
        };
    }

    private static AiStateStyle Style(AiLightPattern pattern, AiLightZone zone, Color color, int speed, int brightness)
    {
        return new AiStateStyle { Pattern = (int)pattern, Zone = (int)zone, ColorArgb = color.ToArgb(), Speed = speed, Brightness = brightness };
    }

    internal static AiStateStyle ApplyTemplate(int template, AiPhase phase, AiStateStyle current)
    {
        if (template == 0) return Defaults.For(phase).Copy();
        var style = current.Copy();
        switch (template)
        {
            case 1: style.Pattern = (int)AiLightPattern.Sweep; style.Speed = 8; style.Brightness = 100; break;
            case 2: style.Pattern = (int)AiLightPattern.Pulse; style.Speed = 3; style.Brightness = 65; break;
            case 3: style.Pattern = (int)AiLightPattern.ColorSweep; style.Speed = 7; style.Brightness = 100; break;
            case 4: style.Pattern = (int)AiLightPattern.Solid; style.Brightness = 100; break;
        }
        return style;
    }

    internal static AiLightProfile Load(string path)
    {
        if (!File.Exists(path)) return Defaults.Copy();
        using (var input = File.OpenRead(path))
        {
            var data = (AiLightProfile)new XmlSerializer(typeof(AiLightProfile)).Deserialize(input);
            var profiles = Defaults.Copy();
            profiles.AutoFollowClients = data.AutoFollowClients;
            profiles.DetectTyping = data.DetectTyping;
            profiles.DetectCodexTurns = data.DetectCodexTurns;
            var states = data.States ?? new AiStateStyle[0];
            for (int i = 0; i < Math.Min(states.Length, profiles.States.Length); i++)
            {
                var style = states[i];
                if (style == null || !Enum.IsDefined(typeof(AiLightPattern), style.Pattern) ||
                    !Enum.IsDefined(typeof(AiLightZone), style.Zone)) continue;
                style.Speed = Math.Max(1, Math.Min(10, style.Speed));
                style.Brightness = Math.Max(0, Math.Min(100, style.Brightness));
                style.Keys = (style.Keys ?? new int[0]).Where(led => led >= 0 && led < KeyboardHi75C.LedCount).Distinct().ToArray();
                profiles.States[i] = style;
            }
            return profiles;
        }
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = File.Create(staging)) new XmlSerializer(typeof(AiLightProfile)).Serialize(output, this);
            if (File.Exists(path)) File.Replace(staging, path, null);
            else File.Move(staging, path);
        }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }
}
