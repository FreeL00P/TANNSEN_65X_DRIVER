using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal enum EffectCategory { All, Board, Flow, Chase, Patterns, Nature, Layout, Audio, Interaction, Custom }

internal sealed partial class KeyboardPreview : Control
{
    internal const int Heart = 13, Music = 14, Aurora = 15, Orbit = 16, SpaceLaunch = 17,
        ArrowCascade = 18, Meteor = 19, Rain = 20, Fireflies = 21, MusicWings = 22, MusicRise = 23,
        Chess = 24, Tide = 25, Scanner = 26, Hourglass = 27, Comet = 28, GameKeys = 29, PageBeacon = 30,
        Pendulum = 31, PaperPlane = 32, Runway = 33, ArrowOrbit = 34, TwinTrains = 35, Brackets = 36,
        Countdown = 37, Lightning = 38, Sunrise = 39, Diamond = 40, Gem = 41, BorderChase = 42,
        PageWaterfall = 43, MusicHeart = 44, MusicRunway = 45, MusicStars = 46,
        Lanterns = 47, Snow = 48, Petals = 49, Fireworks = 50, RainbowArch = 51, Corners = 52,
        Navigation = 53, Lake = 54, Lighthouses = 55, MusicOrbit = 56, MusicLadder = 57, MusicMosaic = 58,
        Butterfly = 59, PixelRocket = 60, PixelSmile = 61, Peacock = 62, PixelNote = 63, MoonPhases = 64,
        StarGate = 65, EnergyWalls = 66, LaserMaze = 67, Race = 68, ArrowBlades = 69, PagePortal = 70,
        MatrixRain = 71, CloudStorm = 72, Koi = 73, Pinwheel = 74, PolarNight = 75,
        MusicTunnel = 76, MusicTiles = 77, MusicEclipse = 78, KeyRipple = 79, TypingTrail = 80, KeyBurst = 81,
        NebulaDrift = 82, Starfield = 83, NeonGradient = 84, RainbowImpact = 85, FingerFireworks = 86,
        FingerLightning = 87, KeyAfterglow = 88, AuroraRipple = 89;
    internal static readonly string[] CreativeNames = new[]
    {
        "一箭穿心", "音乐律动", "极光扫过", "星环公转", "空格起航", "方向键接力",
        "流星雨", "雨滴涟漪", "萤火点点", "音乐双翼", "音乐音量柱", "双色棋盘",
        "潮汐往返", "雷达扫描", "沙漏循环", "彗星双尾", "WASD 导航", "翻页信标",
        "钟摆", "纸飞机", "空格跑道", "方向键旋涡", "双轨列车", "括号合拢",
        "数字倒数", "折线闪电", "日出日落", "菱形回声", "宝石追逐", "键盘环游",
        "翻页瀑布", "音乐心跳", "音乐跑道", "音乐星点", "花灯对舞", "落雪", "落樱",
        "烟花散开", "彩虹桥", "四角接力", "导航岛", "湖光叠浪", "双塔灯语",
        "音乐光环", "音乐阶梯", "音乐拼图", "霓虹蝴蝶", "像素火箭", "眨眼笑脸", "孔雀开屏",
        "跳跃音符", "月相轮转", "星门跃迁", "冷暖交锋", "激光迷宫", "外圈竞速", "四向光刃",
        "翻页传送门", "代码雨", "云海电光", "锦鲤巡游", "旋转风车", "极夜流光",
        "音乐霓虹隧道", "音乐跳格", "音乐日蚀", "按键涟漪", "打字拖尾", "按键星爆",
        "星云漂移", "静夜星空", "霓虹渐层", "彩虹冲击波", "指尖烟花", "指尖闪电", "逐键余辉", "极光叠涟漪"
    }.Concat(AdditionalNames()).Concat(MusicShowNames()).ToArray();
    internal static bool IsCreative(int id) { return id >= Heart && id < Heart + CreativeNames.Length; }
    internal static bool IsInteractive(int id)
    {
        return id >= KeyRipple && id <= KeyBurst || id >= RainbowImpact && id <= AuroraRipple ||
            id >= KeyRay && id <= KeyOrbit;
    }
    internal static bool UsesAudio(int id)
    {
        return id == Music || id == MusicWings || id == MusicRise || id >= MusicHeart && id <= MusicStars ||
            id >= MusicOrbit && id <= MusicMosaic || id >= MusicTunnel && id <= MusicEclipse ||
            id >= BeatFlash && id <= EdgeMeter || id >= PrismDrop && id <= GravityLens;
    }

    internal static EffectCategory Category(int id)
    {
        if (UsesAudio(id)) return EffectCategory.Audio;
        if (IsInteractive(id)) return EffectCategory.Interaction;
        switch (id)
        {
            case Aurora: case Tide: case Diamond: case Lake: case StarGate: case EnergyWalls:
            case Pinwheel: case PolarNight: case NeonGradient: return EffectCategory.Flow;
            case Scanner: case Comet: case Pendulum: case PaperPlane: case TwinTrains: case Lightning: case Gem:
            case LaserMaze: case MatrixRain: return EffectCategory.Chase;
            case Heart: case Chess: case Hourglass: case Lanterns: case Brackets: case Fireworks: case RainbowArch:
            case Butterfly: case PixelRocket: case PixelSmile: case Peacock: case PixelNote: return EffectCategory.Patterns;
            case Orbit: case Meteor: case Rain: case Fireflies: case Sunrise: case Snow: case Petals:
            case MoonPhases: case CloudStorm: case Koi: case NebulaDrift: case Starfield: return EffectCategory.Nature;
            case SpaceLaunch: case ArrowCascade: case GameKeys: case PageBeacon: case Runway:
            case ArrowOrbit: case Countdown: case BorderChase: case PageWaterfall:
            case Corners: case Navigation: case Lighthouses: case Race: case ArrowBlades: case PagePortal: return EffectCategory.Layout;
            default: return AdditionalCategory(id);
        }
    }
    internal const int BoardModeBase = 1000;
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly Timer frame = new Timer { Interval = 33 };
    private readonly object renderLock = new object();
    private KeyboardModel model;
    private bool dualMode;
    private DualLayoutSettings dualLayout = new DualLayoutSettings();
    private BoardSpec spec65X, specHi75C, activeSpec;
    private Key[][] rows;
    private PointF?[] ledPositions;
    private int[] arrowIndices, perimeter, clockwiseArrows, numberKeysDescending, zigzag, wasdIndices;
    private int spaceIndex, pageUpIndex, pageDownIndex, escIndex, homeRowIndex, ledCount;
    private readonly Stopwatch pressClock = Stopwatch.StartNew();
    private readonly List<PressGlow> presses = new List<PressGlow>();
    private readonly Font keyFont = new Font("Segoe UI Semibold", 8.0f);
    private CustomEffect custom;
    private EffectFrame singleFrame;
    internal event Action<int> KeyClicked;
    internal event Action<KeyboardModel, int> BoardKeyClicked;
    internal KeyboardModel Model { get { return model; } }
    internal bool DualMode { get { return dualMode; } }
    internal DualLayoutSettings DualLayout { get { return dualLayout; } }
    internal int LedCount { get { return ledCount; } }
    internal System.Collections.Generic.IEnumerable<int> LightIndices { get { return rows.SelectMany(row => row.Select(key => key.LightIndex)); } }
    private int effect;
    internal int Effect
    {
        get { return effect; }
        set { if (effect != value) { effect = value; presses.Clear(); elapsed.Restart(); } }
    }
    internal int Speed = 3;
    internal int Brightness = 255;
    internal int TrailMilliseconds = 700;
    internal Color Tint { get; set; }
    internal Color? CreativeAccent { get; set; }
    internal float AudioLevel;
    internal float AudioBeat;
    private double AnimationTime { get { return elapsed.Elapsed.TotalSeconds * (.55 + .22 * Speed); } }

    private struct Key
    {
        internal string Name;
        internal float Start, Width;
        internal int LightIndex;
        internal Key(string name, float start, float width, int lightIndex) { Name = name; Start = start; Width = width; LightIndex = lightIndex; }
    }

    private sealed class BoardSpec
    {
        internal KeyboardModel Model;
        internal Key[][] Rows;
        internal PointF?[] LedPositions;
        internal int[] ArrowIndices, Perimeter, ClockwiseArrows, NumberKeysDescending, Zigzag, WasdIndices;
        internal int SpaceIndex, PageUpIndex, PageDownIndex, EscIndex, HomeRowIndex, LedCount;
    }

    private struct PressGlow
    {
        internal KeyboardModel SourceModel;
        internal PointF Position, Previous;
        internal PointF WorldPosition, PreviousWorld;
        internal double Time;
        internal bool Connected;
    }

    internal KeyboardPreview(KeyboardModel initialModel = KeyboardModel.Tannsen65X)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.Graphic;
        Tint = Color.DeepSkyBlue;
        AccessibleName = "随设置变化的键盘灯光预览";
        spec65X = BuildSpec(KeyboardModel.Tannsen65X);
        specHi75C = BuildSpec(KeyboardModel.LeobogHi75C);
        ApplyLayout(initialModel);
        frame.Tick += delegate { Invalidate(); };
    }

    internal void SetModel(KeyboardModel value)
    {
        lock (renderLock)
        {
            if (model == value && !dualMode && rows != null) return;
            dualMode = false;
            ApplyLayout(value);
            presses.Clear();
        }
        Invalidate();
    }

    internal void SetDualMode(bool enabled, DualLayoutSettings layout = null)
    {
        lock (renderLock)
        {
            dualMode = enabled;
            if (layout != null) dualLayout = layout.Copy();
            presses.Clear();
        }
        Invalidate();
    }

    internal void SetDualLayout(DualLayoutSettings layout)
    {
        if (layout == null) return;
        lock (renderLock) { dualLayout = layout.Copy(); }
        Invalidate();
    }

    private void ApplyLayout(KeyboardModel value)
    {
        model = value;
        BindSpec(GetSpec(value));
    }

    private BoardSpec GetSpec(KeyboardModel value)
    {
        return value == KeyboardModel.LeobogHi75C ? specHi75C : spec65X;
    }

    private void BindSpec(BoardSpec spec)
    {
        activeSpec = spec;
        rows = spec.Rows;
        ledPositions = spec.LedPositions;
        arrowIndices = spec.ArrowIndices;
        clockwiseArrows = spec.ClockwiseArrows;
        perimeter = spec.Perimeter;
        numberKeysDescending = spec.NumberKeysDescending;
        zigzag = spec.Zigzag;
        wasdIndices = spec.WasdIndices;
        spaceIndex = spec.SpaceIndex;
        pageUpIndex = spec.PageUpIndex;
        pageDownIndex = spec.PageDownIndex;
        escIndex = spec.EscIndex;
        homeRowIndex = spec.HomeRowIndex;
        ledCount = spec.LedCount;
    }

    private static BoardSpec BuildSpec(KeyboardModel value)
    {
        var spec = new BoardSpec { Model = value };
        if (value == KeyboardModel.LeobogHi75C)
        {
            spec.LedCount = KeyboardHi75C.LedCount;
            spec.Rows = new[]
            {
                Hi75Row(new[] {
                    new Key("Esc", 0f, 1f, 0),
                    new Key("F1", 1.5f, 1f, 12), new Key("F2", 2.5f, 1f, 18), new Key("F3", 3.5f, 1f, 24), new Key("F4", 4.5f, 1f, 30),
                    new Key("F5", 6.0f, 1f, 36), new Key("F6", 7.0f, 1f, 42), new Key("F7", 8.0f, 1f, 48), new Key("F8", 9.0f, 1f, 54),
                    new Key("F9", 10.5f, 1f, 60), new Key("F10", 11.5f, 1f, 66), new Key("F11", 12.5f, 1f, 72), new Key("F12", 13.5f, 1f, 78),
                    new Key("旋钮", 15.25f, 1f, 84)
                }),
                Row("` 1 2 3 4 5 6 7 8 9 0 - = ⌫:2 Del", 1,7,13,19,25,31,37,43,49,55,61,67,73,79,85),
                Row("Tab:1.5 Q W E R T Y U I O P [ ] \\:1.5 End", 2,8,14,20,26,32,38,44,50,56,62,68,74,80,86),
                Row("Caps:1.75 A S D F G H J K L ; ' Enter:2.25 PgUp", 3,9,15,21,27,33,39,45,51,57,63,69,81,87),
                Row("Shift:2.25 Z X C V B N M , . / Shift:1.75 ↑ PgDn", 4,10,16,22,28,34,40,46,52,58,64,70,82,88),
                Row("Ctrl:1.25 Win:1.25 Alt:1.25 Space:6.25 Alt Fn Ctrl ← ↓ →", 5,11,17,35,53,59,65,77,83,89)
            };
            spec.ArrowIndices = new[] { 77, 82, 89, 83 };
            spec.ClockwiseArrows = new[] { 82, 89, 83, 77 };
            spec.Perimeter = new[] { 0,12,18,24,30,36,42,48,54,60,66,72,78,84,85,86,87,88,89,83,77,65,59,53,35,17,11,5,4,3,2,1 };
            spec.NumberKeysDescending = new[] { 55,49,43,37,31,25,19,13,7,61 };
            spec.Zigzag = new[] { 25,32,33,28,51,58,35 };
            spec.WasdIndices = new[] { 14, 9, 15, 21 };
            spec.SpaceIndex = 35;
            spec.PageUpIndex = 87;
            spec.PageDownIndex = 88;
            spec.EscIndex = 0;
            spec.HomeRowIndex = 3;
        }
        else
        {
            spec.LedCount = 109;
            spec.Rows = new[]
            {
                Row("Esc 1 2 3 4 5 6 7 8 9 0 - = ⌫:2", 0,17,18,19,20,21,22,23,24,25,26,27,28,29),
                Row("Tab:1.5 Q W E R T Y U I O P [ ] \\:1.5 PgUp", 37,38,39,40,41,42,43,44,45,46,47,48,49,50,32),
                Row("Caps:1.75 A S D F G H J K L ; ' Enter:2.25 PgDn", 58,59,60,61,62,63,64,65,66,67,68,69,71,53),
                Row("Shift:2.25 Z X C V B N M , . / Shift:1.75 ↑", 76,78,79,80,81,82,83,84,85,86,87,89,90),
                Row("Ctrl:1.25 Win:1.25 Alt:1.25 Space:6.25 Alt Fn Ctrl ← ↓ →", 95,96,97,98,99,100,103,104,105,106)
            };
            spec.ArrowIndices = new[] { 104, 90, 106, 105 };
            spec.ClockwiseArrows = new[] { 90, 106, 105, 104 };
            spec.Perimeter = new[] { 0,17,18,19,20,21,22,23,24,25,26,27,28,29,32,53,90,106,105,104,103,100,99,98,97,96,95,76,58,37 };
            spec.NumberKeysDescending = new[] { 25,24,23,22,21,20,19,18,17,26 };
            spec.Zigzag = new[] { 20,42,63,81,67,86,98 };
            spec.WasdIndices = new[] { 39, 59, 60, 61 };
            spec.SpaceIndex = 98;
            spec.PageUpIndex = 32;
            spec.PageDownIndex = 53;
            spec.EscIndex = 0;
            spec.HomeRowIndex = 2;
        }
        spec.LedPositions = new PointF?[spec.LedCount];
        for (int row = 0; row < spec.Rows.Length; row++)
        foreach (var key in spec.Rows[row])
            spec.LedPositions[key.LightIndex] = new PointF(key.Start + key.Width / 2, row);
        return spec;
    }

    private PointF BoardOrigin(KeyboardModel board)
    {
        return board == KeyboardModel.LeobogHi75C
            ? new PointF(dualLayout.Hi75OffsetX, dualLayout.Hi75OffsetY)
            : new PointF(0f, 0f);
    }

    private void DualWorldBounds(out float minX, out float minY, out float maxX, out float maxY)
    {
        float ox = dualLayout.Hi75OffsetX, oy = dualLayout.Hi75OffsetY;
        minX = Math.Min(0f, ox);
        minY = Math.Min(0f, oy);
        maxX = Math.Max(16.25f, ox + 16.25f);
        maxY = Math.Max(5f, oy + 6f);
    }

    private static Key[] Hi75Row(Key[] keys) { return keys; }

    private double RowCoord(int row)
    {
        return rows.Length <= 1 ? 0 : row * (4.0 / (rows.Length - 1));
    }

    private int ArtRow(int row)
    {
        return rows.Length == 6 ? row - 1 : row;
    }

    internal void PressKey(int led)
    {
        PressKey(model, led);
    }

    internal void PressKey(KeyboardModel sourceModel, int led)
    {
        lock (renderLock)
        {
            var spec = GetSpec(sourceModel);
            if (!IsInteractive(Effect) || led < 0 || led >= spec.LedPositions.Length || !spec.LedPositions[led].HasValue) return;
            double now = pressClock.Elapsed.TotalSeconds;
            PointF local = spec.LedPositions[led].Value;
            PointF origin = dualMode ? BoardOrigin(sourceModel) : PointF.Empty;
            PointF world = new PointF(origin.X + local.X, origin.Y + local.Y);
            var previous = presses.Count == 0 ? new PressGlow() : presses[presses.Count - 1];
            bool connected = presses.Count > 0 && !world.Equals(previous.WorldPosition) && now - previous.Time <= .52;
            if (presses.Count >= 48) presses.RemoveAt(0);
            presses.Add(new PressGlow
            {
                SourceModel = sourceModel,
                Position = local,
                Previous = previous.Position,
                WorldPosition = world,
                PreviousWorld = previous.WorldPosition,
                Time = now,
                Connected = connected
            });
        }
        Invalidate();
    }

    internal void ClearKeyEffects() { lock (renderLock) { presses.Clear(); } }

    private static double SegmentDistance(PointF from, PointF to, double x, double y, double progress)
    {
        double dx = to.X - from.X, dy = (to.Y - from.Y) * 2.1;
        double px = x - from.X, py = (y - from.Y) * 2.1;
        double along = Math.Min(progress, Limit((px * dx + py * dy) / (dx * dx + dy * dy)));
        double tailX = px - along * dx, tailY = py - along * dy;
        return Math.Sqrt(tailX * tailX + tailY * tailY);
    }

    private double KeyGlow(KeyboardModel targetModel, double localX, double localRow, double now, out Color color)
    {
        double trail = TrailMilliseconds / 1000.0;
        double intensity = 0;
        color = Color.Black;
        PointF targetOrigin = dualMode ? BoardOrigin(targetModel) : PointF.Empty;
        double targetWorldX = targetOrigin.X + localX;
        double targetWorldY = targetOrigin.Y + localRow;
        DualLinkMode linkMode = dualMode ? dualLayout.Mode : DualLinkMode.CanvasFlow;
        double maxReach = dualMode && linkMode == DualLinkMode.CanvasFlow ? 34.0 : 17.0;
        double yWeight = dualMode && linkMode == DualLinkMode.CanvasFlow ? 1.45 : 2.1;

        foreach (var press in presses)
        {
            double age = now - press.Time;
            double dx, dy;
            PointF segFrom, segTo;
            double sampleX, sampleY;
            if (!dualMode)
            {
                dx = localX - press.Position.X;
                dy = (localRow - press.Position.Y) * 2.1;
                segFrom = press.Previous;
                segTo = press.Position;
                sampleX = localX;
                sampleY = localRow;
            }
            else if (linkMode == DualLinkMode.MirrorSync)
            {
                double srcNormY = press.SourceModel == KeyboardModel.LeobogHi75C ? press.Position.Y * 4.0 / 5.0 : press.Position.Y;
                double dstNormY = targetModel == KeyboardModel.LeobogHi75C ? localRow * 4.0 / 5.0 : localRow;
                dx = localX - press.Position.X;
                dy = (dstNormY - srcNormY) * 2.1;
                segFrom = press.Previous;
                segTo = press.Position;
                sampleX = localX;
                sampleY = localRow;
            }
            else if (linkMode == DualLinkMode.CrossEcho && press.SourceModel != targetModel)
            {
                // Echo enters the secondary keyboard from the edge facing the primary keyboard.
                PointF srcOrigin = BoardOrigin(press.SourceModel);
                double relX = (srcOrigin.X + 8.125) - (targetOrigin.X + 8.125);
                double relY = (srcOrigin.Y + 2.5) - (targetOrigin.Y + 2.5);
                double entryX = Math.Abs(relX) >= Math.Abs(relY) * 1.4
                    ? (relX < 0 ? 0.4 : 15.8)
                    : press.Position.X;
                double entryY = Math.Abs(relX) >= Math.Abs(relY) * 1.4
                    ? (targetModel == KeyboardModel.LeobogHi75C ? press.Position.Y * 5.0 / 4.0 : press.Position.Y * 4.0 / 5.0)
                    : (relY < 0 ? 0.2 : (targetModel == KeyboardModel.LeobogHi75C ? 4.8 : 3.8));
                dx = localX - entryX;
                dy = (localRow - entryY) * 1.8;
                segFrom = new PointF((float)entryX, (float)entryY);
                segTo = segFrom;
                sampleX = localX;
                sampleY = localRow;
                age -= 0.14; // slight relay transit delay
                if (age < 0) continue;
            }
            else
            {
                // CanvasFlow (or CrossEcho on the pressed keyboard itself)
                dx = targetWorldX - press.WorldPosition.X;
                dy = (targetWorldY - press.WorldPosition.Y) * yWeight;
                segFrom = press.PreviousWorld;
                segTo = press.WorldPosition;
                sampleX = targetWorldX;
                sampleY = targetWorldY;
            }

            double distance = Math.Sqrt(dx * dx + dy * dy);
            double strength;
            Color tint = Effect == TypingTrail || Effect == KeyAfterglow ? Color.MediumPurple :
                Effect == KeyBurst ? Color.OrangeRed : Color.DeepSkyBlue;
            if (Effect == TypingTrail)
            {
                double fade = Limit(1 - age / trail);
                strength = SoftSpot(distance, 1.6) * fade;
                if (press.Connected && fade > 0 && !(dualMode && linkMode == DualLinkMode.CrossEcho && press.SourceModel != targetModel))
                {
                    double along = Limit(age * (2.2 + 2 * Speed));
                    double line = SegmentDistance(segFrom, segTo, sampleX, sampleY, along);
                    strength = Math.Max(strength, .82 * SoftSpot(line, 1.21) * fade);
                }
            }
            else if (Effect == KeyAfterglow)
                strength = distance < .18 ? Limit(1 - age / trail) : 0;
            else if (Effect >= KeyRay && Effect <= KeyOrbit)
                strength = AdditionalKeyGlow(dx, dy, distance, age, trail, out tint);
            else
            {
                double speedScale = dualMode && linkMode == DualLinkMode.CanvasFlow ? 1.45 : 1.0;
                double travel = distance;
                if (Effect == FingerLightning) travel = Math.Abs(dx) + .2 * Math.Abs(dy);
                double behind = age - travel / ((4.5 + 2.3 * Speed) * speedScale);
                strength = behind < 0 ? .85 * SoftSpot(behind, .075) : Limit(1 - behind / trail);
                if (Effect == KeyBurst)
                {
                    double axis = Math.Min(Math.Min(Math.Abs(dx), Math.Abs(dy)), Math.Abs(Math.Abs(dx) - Math.Abs(dy)) * .7);
                    strength *= SoftSpot(axis, .86) * Limit(1 - distance / (maxReach * .55));
                }
                else if (Effect == RainbowImpact)
                {
                    strength *= .58 + .42 * Math.Pow(.5 + .5 * Math.Cos((distance - age * 9.5) * 1.5), 3);
                    tint = Spectrum(distance * .76 - age * 3.2);
                }
                else if (Effect == FingerFireworks)
                {
                    double angle = Math.Atan2(dy, dx);
                    double ray = Math.Pow(.5 + .5 * Math.Cos(angle * 6 + press.Position.X * .39), 4);
                    double spark = .42 + .58 * Math.Pow(.5 + .5 * Math.Sin(distance * 1.9 - age * 8 + angle), 2);
                    strength *= distance < .1 ? 1 : ray * spark * Limit(1 - distance / (maxReach * .75));
                    tint = Mix(Spectrum(angle * 1.85 + press.Position.X * .44), Color.Gold, spark * .34);
                }
                else if (Effect == FingerLightning)
                {
                    double fork = Math.Sin(dx * 1.04 + press.Position.Y) * 1.2 + dx * .16;
                    double firstBranch = SoftSpot(dy - fork, 1.05);
                    double secondBranch = .55 * SoftSpot(dy + fork + dx * .11, .69);
                    strength *= distance < .1 ? 1 : Math.Max(firstBranch, secondBranch);
                    tint = Mix(Color.FromArgb(121, 111, 255), Color.FromArgb(187, 240, 255), firstBranch);
                }
                else strength *= .42 + .58 * Limit(1 - distance / maxReach);
            }
            if (strength <= intensity) continue;
            intensity = strength;
            color = CreativeAccent ?? tint;
        }
        return intensity;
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
            if (index == parts.Length - 1 && (pieces[0] == "PgUp" || pieces[0] == "PgDn" || pieces[0] == "Del" || pieces[0] == "End" || pieces[0] == "↑") ||
                pieces[0] == "←" || (pieces[0] == "↑" && index == parts.Length - 2))
                position += .25f;
            row[index] = new Key(pieces[0], position, width, lightIndices[index]);
            position += width;
        }
        return row;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (Visible) frame.Start();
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

    private static Color AuroraLight(double x, double row, double t, Color? accent, out double amount)
    {
        double wave = .5 + .5 * Math.Cos(x * .58 - t * 3 + row * .48);
        amount = Limit((wave - .22) / .78);
        amount *= amount;
        return Mix(accent ?? Color.FromArgb(40, 198, 220), Color.FromArgb(171, 105, 255),
            .5 + .5 * Math.Cos(row - t + x * .25));
    }

    private static readonly string[] HeartShape = { "0110110", "1111111", "1111111", "0111110", "0001000" };
    private static readonly string[] ButterflyShape = { "110000011", "111010111", "011111110", "110111011", "010010010" };
    private static readonly string[] RocketShape = { "00100", "01110", "01110", "11111", "00100" };
    private static readonly string[] FaceShape = { "0111110", "1000001", "1000001", "1010101", "0101010" };
    private static readonly string[] NoteShape = { "0001110", "0001010", "0001000", "0111000", "0110000" };

    private static double SoftSpot(double distance, double radius)
    {
        double strength = Limit(1 - Math.Abs(distance) / radius);
        return strength * strength * (3 - 2 * strength);
    }

    private static double Tail(double position, int index, int length, double width)
    {
        return index < 0 ? 0 : Limit(1 - (position - index + length) % length / width);
    }

    private static bool IsHeartKey(double x, int row)
    {
        return Pixel(HeartShape, x - 4.3, row);
    }

    private static bool Pixel(string[] image, double x, int row)
    {
        int column = (int)Math.Floor(x);
        return row >= 0 && row < image.Length && column >= 0 && column < image[row].Length && image[row][column] == '1';
    }

    private Color Light(Key key, int rawRow, double t, out double amount, double? overrideX = null, double? overrideRow = null)
    {
        double x = overrideX ?? (key.Start + key.Width / 2);
        double row = overrideRow ?? RowCoord(rawRow);
        int artRow = overrideRow.HasValue ? (int)Math.Round(overrideRow.Value) : ArtRow(rawRow);
        if (Effect == AiStatusEffect) return AiStatusLight(key, x, rawRow, out amount);
        if (Effect >= PrismDrop && Effect <= GravityLens) return MusicShowLight(key, x, row, t, out amount);
        if (Effect >= OceanWave && Effect <= EdgeMeter) return AdditionalLight(key, x, row, artRow, t, out amount);
        double distance = Math.Sqrt(Math.Pow((x - 7.7) / 2.2, 2) + Math.Pow(row - 2, 2));
        double wave = .5 + .5 * Math.Cos(x * .58 - t * 3 + row * .48);
        int effectiveEffect = Effect >= BoardModeBase ? MapHi75BoardPreview(Effect - BoardModeBase) : Effect;
        bool rainbowBoard = Effect >= BoardModeBase
            ? !KeyboardHi75C.ModeSupportsColor(Effect - BoardModeBase)
            : (Effect == 2 || Effect == 9 || Effect == 12);
        Color shade = rainbowBoard ? Spectrum(x * .44 + row * .26 - t * 2.2) : Tint;
        amount = .7;
        switch (effectiveEffect)
        {
            case Heart:
                bool inHeart = IsHeartKey(x, artRow);
                double loop = t % 4.1;
                double tip = 19 * loop / 2.2 - 2.4;
                double trail = tip - x;
                double arrowRow = 3.75 - x * .20;
                bool shaft = trail >= -.5 && trail <= 4.6 && Math.Abs(row - arrowRow) < .42;
                bool head = trail >= -.55 && trail <= 1.5 && Math.Abs(row - arrowRow) < .32 + Math.Max(0, trail) * .65;
                if ((shaft || head) && loop < 2.3) { amount = head ? 1 : .84; return Color.FromArgb(255, 211, 103); }
                amount = inHeart ? .65 + .25 * Math.Cos(t * 4) : 0;
                return CreativeAccent ?? Color.FromArgb(255, 57, 108);
            case Music:
                double pulse = AudioLevel * Limit(1.2 - distance * .17 + AudioLevel * .6);
                amount = pulse;
                return Mix(CreativeAccent ?? Color.FromArgb(38, 237, 226), Color.FromArgb(239, 93, 255), AudioLevel);
            case Aurora:
                return AuroraLight(x, row, t, CreativeAccent, out amount);
            case Orbit:
                double angle = Math.Atan2(row - 2, (x - 8) / 3.4);
                double ring = Limit(1 - Math.Abs(Math.Sqrt(Math.Pow((x - 8) / 3.4, 2) + Math.Pow(row - 2, 2)) - 1.85));
                double satellite = Math.Pow(.5 + .5 * Math.Cos(angle - t * 2.1), 5);
                amount = ring * (.18 + .82 * satellite);
                return Mix(CreativeAccent ?? Color.FromArgb(71, 101, 255), Color.FromArgb(229, 246, 255), satellite);
            case SpaceLaunch:
                double launch = t % 3.2;
                double height = launch * 3.2;
                double plume = Limit(1 - Math.Abs(x - 6.9) / (1.65 + row * .52));
                double climb = Limit(1 - Math.Abs((4 - row) - height) * .65);
                amount = key.LightIndex == spaceIndex ? Limit(1 - launch / 1.5) : plume * climb;
                return Mix(CreativeAccent ?? Color.OrangeRed, Color.White, climb * .78);
            case ArrowCascade:
                int arrow = (int)(t * 1.8) % 4;
                int arrowId = arrowIndices[arrow];
                double sweep = (t * 7.2) % 17;
                amount = key.LightIndex == arrowId ? 1 : .82 * Limit(1 - Math.Abs((arrow == 0 ? 16 - x : x) - sweep) * .27);
                return CreativeAccent ?? Color.FromArgb(59, 246, 188);
            case Meteor:
                double fall = (t * 3.4 + Math.Floor(x / 2) * 2.17) % 9;
                double tailLength = fall - row;
                amount = tailLength < -.45 ? 0 : Limit(1 - Math.Abs(tailLength) * .28);
                return Mix(CreativeAccent ?? Color.FromArgb(104, 129, 255), Color.White, Limit(1 - Math.Abs(tailLength)));
            case Rain:
                double rainTime = t % 4.2;
                double dropX = 3.2 + 9.5 * (.5 + .5 * Math.Cos(Math.Floor(t / 4.2) * 2.4));
                double ripple = Math.Sqrt(Math.Pow((x - dropX) / 2.4, 2) + Math.Pow(row - 2, 2));
                amount = Limit(1 - Math.Abs(ripple - rainTime * 1.65) * 1.3) * Limit(1 - rainTime / 4.8);
                return CreativeAccent ?? Color.FromArgb(62, 184, 255);
            case Fireflies:
                double flicker = Math.Pow(.5 + .5 * Math.Cos(t * (1.7 + key.LightIndex % 5 * .29) + key.LightIndex * 2.399), 7);
                amount = Limit((flicker - .11) / .89);
                return Mix(CreativeAccent ?? Color.FromArgb(155, 244, 82), Color.FromArgb(255, 222, 81), flicker);
            case MusicWings:
                double aerial = Math.Abs(x - 8) / 8 + Math.Abs(2 - row) * .11;
                amount = Limit((AudioLevel * 1.46 - aerial) * 4.5);
                return Mix(CreativeAccent ?? Color.FromArgb(230, 88, 249), Color.FromArgb(65, 225, 250), Limit(aerial));
            case MusicRise:
                double contour = .64 + .36 * Math.Cos((x - 8) * .52);
                double lift = AudioLevel * (3.5 + 2.0 * contour);
                amount = Limit(lift - (4 - row));
                return Mix(CreativeAccent ?? Color.FromArgb(62, 234, 135), Color.FromArgb(255, 130, 75), (4 - row) / 4.0);
            case Chess:
                bool square = ((rawRow + (int)x + (int)(t / 1.45)) & 1) == 0;
                amount = square ? .46 + .49 * wave : .33 + .36 * (1 - wave);
                return square ? CreativeAccent ?? Color.FromArgb(78, 222, 229) : Color.FromArgb(215, 101, 254);
            case Tide:
                double shore = 8 + 8 * Math.Sin(t * .85);
                double surf = Limit(1 - Math.Abs(x - shore - row * .48) * .38);
                amount = x > shore ? surf : .29 + .71 * surf;
                return Mix(CreativeAccent ?? Color.FromArgb(20, 194, 171), Color.White, Math.Pow(surf, 3));
            case Scanner:
                double beam = Math.Abs((t * 5.6 % 32) - 16);
                double scan = Limit(1 - Math.Abs(x - beam) * .36);
                amount = scan;
                return Mix(CreativeAccent ?? Color.FromArgb(255, 62, 120), Color.White, .45 * scan * scan);
            case Hourglass:
                double pour = t % 5.8 / 5.8;
                double fromNeck = Math.Abs(row - 2);
                bool inGlass = Math.Abs(x - 8) <= .6 + fromNeck * 1.74;
                double flow = Math.Abs(row - 2) < .35 ? .5 + .35 * Math.Cos(t * 9) : row < 2
                    ? Limit(1 - pour * 2 + .25 * row) : Limit(pour * 2 - (4 - row) * .55);
                amount = inGlass ? flow : 0;
                return CreativeAccent ?? Color.FromArgb(255, 202, 92);
            case Comet:
                double nose = (t * 5.8 % 22) - 3;
                double cyanTail = Limit(1 - Math.Abs(x - nose) * .30 - Math.Abs(row - 1) * .42);
                double peachTail = Limit(1 - Math.Abs(x - (16 - nose)) * .30 - Math.Abs(row - 3) * .42);
                amount = Math.Max(cyanTail, peachTail);
                return cyanTail >= peachTail ? CreativeAccent ?? Color.FromArgb(83, 233, 255) : Color.FromArgb(255, 148, 102);
            case GameKeys:
                bool movement = Array.IndexOf(wasdIndices, key.LightIndex) >= 0;
                bool direction = Array.IndexOf(clockwiseArrows, key.LightIndex) >= 0;
                amount = movement || direction ? .66 + .34 * wave : key.LightIndex == spaceIndex ? .51 + .34 * wave : 0;
                return movement ? CreativeAccent ?? Color.FromArgb(78, 251, 137) : direction ? Color.FromArgb(105, 146, 255) : Color.White;
            case PageBeacon:
                bool fromTop = (int)(t / 2.9) % 2 == 0;
                int marker = fromTop ? pageUpIndex : pageDownIndex;
                double line = Limit(1 - Math.Abs((15.8 - x) - (t % 2.9) * 6.0) * .46 - Math.Abs(row - (fromTop ? 1 : 2)) * .48);
                amount = key.LightIndex == marker ? .65 + .35 * wave : line;
                return CreativeAccent ?? (fromTop ? Color.FromArgb(126, 170, 255) : Color.FromArgb(255, 132, 188));
            case Pendulum:
                double swing = Math.Sin(t * 1.45);
                double pivotLine = 8 + swing * row * 1.82;
                double cord = SoftSpot(x - pivotLine, .82 + row * .12);
                amount = cord * (.22 + row * .17);
                return Mix(CreativeAccent ?? Color.FromArgb(82, 151, 255), Color.FromArgb(255, 220, 119), row / 4.0);
            case PaperPlane:
                double flight = t % 4.3;
                double planeNose = flight * 5.35 - 3.2;
                double planeBack = planeNose - x;
                double planeY = 3 - .58 * flight;
                double wing = planeBack >= -.65 && planeBack < 4.4
                    ? SoftSpot(row - planeY, .58 + .25 * Math.Max(0, planeBack)) * Limit(1.04 - planeBack * .145) : 0;
                double contrail = planeBack >= 4.1 && planeBack < 7.8 ? .28 * SoftSpot(row - planeY - .44, .68) * Limit((7.8 - planeBack) / 3.7) : 0;
                amount = Math.Max(wing, contrail);
                return wing > contrail ? CreativeAccent ?? Color.FromArgb(220, 242, 255) : Color.FromArgb(67, 123, 255);
            case Runway:
                double takeoff = t % 3.6;
                double laneX = 6.9 + Math.Max(0, takeoff - 1.1) * 3.8;
                double lanes = Math.Max(SoftSpot(x - laneX - 1.65, .83), SoftSpot(x - laneX + 1.65, .83));
                amount = key.LightIndex == spaceIndex ? Limit(1 - takeoff / 1.55)
                    : lanes * SoftSpot(4 - row - takeoff * 1.65, 1.1) * Limit(1.8 - takeoff * .38);
                return key.LightIndex == spaceIndex ? Color.FromArgb(255, 206, 104) : CreativeAccent ?? Color.FromArgb(76, 237, 204);
            case ArrowOrbit:
                double arrowPhase = t * 2.1 % clockwiseArrows.Length;
                int arrowIndex = Array.IndexOf(clockwiseArrows, key.LightIndex);
                double orbitGlow = Tail(arrowPhase, arrowIndex, clockwiseArrows.Length, 2.05);
                double turn = t * 1.8;
                double rotor = SoftSpot(x - (13.4 + 1.95 * Math.Cos(turn)), 1.3) *
                    SoftSpot(row - (3.0 + 1.1 * Math.Sin(turn)), 1.02);
                amount = Math.Max(orbitGlow, .68 * rotor);
                return Mix(CreativeAccent ?? Color.FromArgb(49, 224, 244), Color.FromArgb(173, 118, 255), orbitGlow);
            case TwinTrains:
                double train = t * 5.1 % 23;
                bool topRail = artRow == 1, botRail = artRow == 3;
                double railDistance = train - (topRail ? x + 2 : 18 - x);
                amount = (topRail || botRail) && railDistance >= -.62 ? Limit(1 - railDistance / 4.8) : 0;
                return topRail ? CreativeAccent ?? Color.FromArgb(82, 227, 158) : Color.FromArgb(255, 126, 84);
            case Brackets:
                double gap = 2 + 5.6 * (.5 + .5 * Math.Cos(t * 1.8));
                double edge = Math.Abs(x - 8);
                double vertical = SoftSpot(edge - gap, 1.03);
                double hook = artRow == 1 || artRow == 3 ? SoftSpot(edge - gap + .82, 1.02) : 0;
                amount = artRow >= 1 && artRow <= 3 ? Math.Max(vertical, hook) : 0;
                return x < 8 ? CreativeAccent ?? Color.FromArgb(91, 165, 255) : Color.FromArgb(239, 111, 225);
            case Countdown:
                double count = t * 1.75 % 11;
                int digit = Array.IndexOf(numberKeysDescending, key.LightIndex);
                double delay = count - digit;
                amount = digit >= 0 && delay >= -.16 ? Limit(1 - Math.Max(0, delay) / 1.65)
                    : key.LightIndex == spaceIndex ? SoftSpot(count - 10.3, .8) : 0;
                return Mix(CreativeAccent ?? Color.FromArgb(81, 231, 152), Color.FromArgb(255, 123, 69), count / 10);
            case Lightning:
                double zig = t % 3.4 * 3.0;
                int step = Array.IndexOf(zigzag, key.LightIndex);
                double shock = SoftSpot(zig - 6.0, 1.65) * SoftSpot(x - 6.9, 2.8);
                amount = step >= 0 ? SoftSpot(step - zig, 2.1) : rawRow == rows.Length - 1 ? shock * .75 : 0;
                return Mix(CreativeAccent ?? Color.FromArgb(125, 140, 255), Color.FromArgb(240, 238, 255), amount * .9);
            case Sunrise:
                double solarY = 4.25 - 3.8 * (.5 - .5 * Math.Cos(t * 1.15));
                double sun = Math.Sqrt(Math.Pow((x - 8) / 2.15, 2) + Math.Pow(row - solarY, 2));
                amount = Limit(1 - sun / 1.65);
                return Mix(CreativeAccent ?? Color.FromArgb(245, 83, 70), Color.FromArgb(255, 232, 123), amount);
            case Diamond:
                double diamond = Math.Abs(x - 8) / 2.15 + Math.Abs(row - 2);
                double radius = t * 2.35 % 8;
                double front = SoftSpot(diamond - radius, 1.18);
                double echo = .51 * SoftSpot(diamond - radius + 2.1, .84);
                amount = Math.Max(front, echo);
                return front > echo ? CreativeAccent ?? Color.FromArgb(69, 228, 231) : Color.FromArgb(140, 123, 255);
            case Gem:
                double chase = t * 3.0;
                double firstGem = SoftSpot(x - (8 + 5.5 * Math.Cos(chase)), 1.55) *
                    SoftSpot(row - (2 + 1.5 * Math.Sin(chase)), 1.35);
                double secondGem = SoftSpot(x - (8 - 5.5 * Math.Cos(chase)), 1.55) *
                    SoftSpot(row - (2 - 1.5 * Math.Sin(chase)), 1.35);
                amount = Math.Max(firstGem, secondGem);
                return firstGem >= secondGem ? CreativeAccent ?? Color.FromArgb(103, 250, 171) : Color.FromArgb(236, 126, 255);
            case BorderChase:
                double around = t * 8 % perimeter.Length;
                int borderKey = Array.IndexOf(perimeter, key.LightIndex);
                amount = Tail(around, borderKey, perimeter.Length, 6.0);
                return Mix(CreativeAccent ?? Color.FromArgb(255, 133, 99), Color.FromArgb(255, 235, 163), amount);
            case PageWaterfall:
                double pageFlow = t % 4.6;
                double pageLine = 15.7 - 4.7 * pageFlow;
                double falling = SoftSpot(row - (pageFlow * 1.2 + .65), 1.25) * SoftSpot(x - pageLine, 3.05);
                amount = key.LightIndex == pageUpIndex ? SoftSpot(pageFlow, 1.3)
                    : key.LightIndex == pageDownIndex ? SoftSpot(pageFlow - .83, 1.42) : falling;
                return Mix(CreativeAccent ?? Color.FromArgb(48, 175, 255), Color.FromArgb(142, 245, 221), row / 4.0);
            case MusicHeart:
                amount = IsHeartKey(x, artRow) ? AudioLevel * (.58 + .42 * Limit(AudioLevel * 2 - distance * .33)) : 0;
                return Mix(CreativeAccent ?? Color.FromArgb(255, 61, 122), Color.FromArgb(255, 147, 137), AudioLevel);
            case MusicRunway:
                double meter = AudioLevel * 7.8;
                bool rail = artRow == 1 || artRow == 3;
                amount = key.LightIndex == spaceIndex ? AudioLevel : rail ? Limit(meter - Math.Abs(x - 7.6)) * AudioLevel : 0;
                return Mix(CreativeAccent ?? Color.FromArgb(100, 244, 172), Color.FromArgb(251, 124, 92), Math.Abs(x - 7.6) / 8.0);
            case MusicStars:
                double star = .5 + .5 * Math.Sin(key.LightIndex * 2.399 + t * 2.2);
                amount = Limit((star + AudioLevel * .9 - 1) * 2.7) * AudioLevel;
                return Mix(CreativeAccent ?? Color.FromArgb(150, 119, 255), Color.FromArgb(124, 245, 255), star);
            case Lanterns:
                double lanternMotion = Math.Sin(t * 1.45);
                double lanternY = 2 + lanternMotion * .83;
                double leftLantern = SoftSpot(x - 4.2 - lanternMotion, 1.45) * SoftSpot(row - lanternY, 1.45);
                double rightLantern = SoftSpot(x - 11.8 + lanternMotion, 1.45) * SoftSpot(row - 4 + lanternY, 1.45);
                amount = Math.Max(leftLantern, rightLantern);
                return leftLantern >= rightLantern ? CreativeAccent ?? Color.FromArgb(253, 75, 83) : Color.FromArgb(255, 190, 82);
            case Snow:
                int snowColumn = (int)(x / 1.15);
                double snowY = (t * (.72 + snowColumn % 3 * .16) + snowColumn * 2.37) % 7 - 1;
                double flake = SoftSpot(row - snowY, .82);
                amount = flake * (.55 + .45 * Math.Cos(snowColumn * 1.9 + t * 1.15));
                return CreativeAccent ?? Color.FromArgb(178, 227, 255);
            case Petals:
                double petalTime = (t + (int)(x / 2.8) * 1.48) % 4.8;
                double petalX = Math.Floor(x / 2.8) * 2.8 + 1.4 + Math.Sin(petalTime * 2.8) * .87;
                amount = SoftSpot(x - petalX, .82) * SoftSpot(row - (petalTime * 1.19 - .6), .88);
                return Mix(CreativeAccent ?? Color.FromArgb(255, 87, 160), Color.FromArgb(255, 187, 196), petalTime / 4.8);
            case Fireworks:
                double burstTime = t % 4.2;
                double burstX = 8 + 4.5 * Math.Sin(Math.Floor(t / 4.2) * 2.4);
                double fuse = burstTime < 1.05 ? SoftSpot(x - burstX, .72) * SoftSpot(row - (4 - burstTime * 2.85), .91) : 0;
                double burstDistance = Math.Sqrt(Math.Pow((x - burstX) / 2, 2) + Math.Pow(row - 1, 2));
                double burst = burstTime >= 1.05 ? SoftSpot(burstDistance - (burstTime - 1.05) * 2.2, .94) * Limit((4.2 - burstTime) / 3.15) : 0;
                amount = Math.Max(fuse, burst);
                return Mix(CreativeAccent ?? Color.FromArgb(255, 174, 75), Color.FromArgb(255, 102, 205), burstTime / 4.2);
            case RainbowArch:
                double arch = Math.Sqrt(Math.Pow((x - 8) / 2.25, 2) + Math.Pow(4.15 - row, 2));
                amount = SoftSpot(arch - 2.86, 1.16) * (.48 + .52 * (.5 + .5 * Math.Cos(x * .48 - t * 3.2)));
                Color rainbow = Spectrum(x * .38 - t * 1.42);
                return CreativeAccent.HasValue ? Mix(rainbow, CreativeAccent.Value, .42) : rainbow;
            case Corners:
                double cornersPhase = t % 5.6;
                int quadrant = (int)(cornersPhase / 1.4);
                double cornerX = quadrant == 0 || quadrant == 3 ? .8 : 15.45;
                double cornerY = quadrant < 2 ? .1 : 3.9;
                double spread = .5 + 2.9 * (cornersPhase % 1.4);
                amount = SoftSpot(Math.Abs(x - cornerX) + Math.Abs(row - cornerY) * 1.9, spread) *
                    (.86 - .36 * (cornersPhase % 1.4));
                return CreativeAccent ?? Spectrum(quadrant * 1.55);
            case Navigation:
                bool arrowKey = Array.IndexOf(clockwiseArrows, key.LightIndex) >= 0;
                bool pageKey = key.LightIndex == pageUpIndex || key.LightIndex == pageDownIndex;
                double nav = t % 3.2;
                amount = arrowKey ? .44 + .56 * SoftSpot(nav - 2.15, 1.4)
                    : pageKey ? .24 + .76 * SoftSpot(nav - (key.LightIndex == pageUpIndex ? .53 : 1.28), .78) : 0;
                return pageKey ? Color.FromArgb(104, 156, 255) : CreativeAccent ?? Color.FromArgb(81, 242, 168);
            case Lake:
                double lakeTime = t * 1.8 % 7.1;
                double leftWater = Math.Abs(x - 3.6) / 2.1 + Math.Abs(row - 2) * .73;
                double rightWater = Math.Abs(x - 12.4) / 2.1 + Math.Abs(row - 2) * .73;
                double leftWave = SoftSpot(leftWater - lakeTime, .95);
                double rightWave = SoftSpot(rightWater - (lakeTime + 3.4) % 7.1, 1.06);
                amount = Math.Max(leftWave, rightWave * .76);
                return Mix(CreativeAccent ?? Color.FromArgb(46, 194, 239), Color.FromArgb(71, 244, 187), rightWave);
            case Lighthouses:
                double signal = t % 3.9;
                bool rightTower = (int)(t / 3.9) % 2 == 1;
                double towerX = rightTower ? 15.65 : .45;
                double beamX = Math.Abs(x - towerX);
                double beamY = rightTower ? 1.25 : .4;
                bool source = rightTower ? key.LightIndex == pageUpIndex : key.LightIndex == escIndex;
                amount = source ? SoftSpot(signal, 1.55) : SoftSpot(beamX - signal * 5.4, 2.8) *
                    SoftSpot(row - beamY - beamX * .12, .93) * Limit(1 - signal / 3.9);
                return source ? Color.FromArgb(255, 230, 174) : CreativeAccent ?? Color.FromArgb(101, 176, 255);
            case MusicOrbit:
                double audioRing = 1 + AudioLevel * 2.8;
                amount = SoftSpot(distance - audioRing, .86) * AudioLevel;
                return Mix(CreativeAccent ?? Color.FromArgb(101, 215, 255), Color.FromArgb(249, 98, 203), AudioLevel);
            case MusicLadder:
                double stair = (x < 8.1 ? x : 16.2 - x) / 2.1 + (4 - row) * .56;
                amount = Limit((AudioLevel * 6.4 - stair) * 1.4) * AudioLevel;
                return Mix(CreativeAccent ?? Color.FromArgb(92, 245, 170), Color.FromArgb(255, 165, 80), row / 4.0);
            case MusicMosaic:
                double tile = .5 + .5 * Math.Cos(Math.Floor(x / 1.8) * 2.1 + row * 2.8 - t * 1.75);
                amount = Limit((AudioLevel * 1.27 - tile) * 3.9) * AudioLevel;
                return Mix(CreativeAccent ?? Color.FromArgb(137, 134, 255), Color.FromArgb(69, 247, 221), tile);
            case Butterfly:
                double wingBeat = .5 + .5 * Math.Cos(t * 2.8);
                double wingX = (x - 8) / (.73 + .34 * wingBeat) + 4.5;
                bool butterfly = Pixel(ButterflyShape, wingX, artRow);
                double wingFade = Limit(Math.Abs(x - 8) / 4.5);
                amount = butterfly ? .62 + .38 * wingBeat * wingFade : 0;
                return Mix(CreativeAccent ?? Color.FromArgb(235, 85, 254), Color.FromArgb(75, 237, 244), wingFade);
            case PixelRocket:
                double rocketTime = t % 4.35;
                int liftRows = (int)(rocketTime * 1.9) - 1;
                double rocketX = x - (5.5 + rocketTime * .52);
                bool rocket = Pixel(RocketShape, rocketX, artRow + liftRows);
                double burn = SoftSpot(x - (8 + rocketTime * .52), 1.14) *
                    SoftSpot(row + liftRows - 4.5, 1.5) * Limit(1 - rocketTime / 4.35);
                amount = rocket ? .92 : burn;
                return rocket && artRow + liftRows < 4 ? CreativeAccent ?? Color.FromArgb(97, 213, 254)
                    : Mix(Color.OrangeRed, Color.Gold, burn);
            case PixelSmile:
                double faceX = x - (4.2 + Math.Sin(t * .78) * .75);
                int eyeColumn = (int)Math.Floor(faceX);
                bool wink = t % 4.2 >= 3.36 && t % 4.2 <= 3.95;
                bool eye = artRow == 1 && (eyeColumn == 2 || eyeColumn == 4 && !wink);
                bool smile = artRow == 4 && eyeColumn == 3;
                amount = eye || smile ? .96 : Pixel(FaceShape, faceX, artRow) ? .70 : 0;
                return eye ? Color.FromArgb(255, 151, 107) : CreativeAccent ?? Color.FromArgb(255, 215, 105);
            case Peacock:
                double fanX = (x - 8) / 2.55, fanY = 4.4 - row;
                double fanAngle = Math.Atan2(fanX, fanY);
                double openFan = .37 + .77 * (.5 + .5 * Math.Sin(t * 1.63));
                double feather = Math.Pow(Math.Abs(Math.Cos(fanAngle * 7.3)), 4);
                double arc = SoftSpot(Math.Sqrt(fanX * fanX + fanY * fanY) - 3.24, 1.36);
                amount = Math.Abs(fanAngle) < openFan ? arc * (.24 + .76 * feather) : 0;
                if (key.LightIndex == spaceIndex) amount = .59 + .38 * wave;
                return Mix(CreativeAccent ?? Color.FromArgb(64, 225, 177), Spectrum(fanAngle * 2.4 + t), feather);
            case PixelNote:
                double noteBounce = t % 3.6;
                int noteOffset = (int)Math.Round(-1.35 * Math.Sin(noteBounce / 3.6 * Math.PI));
                double noteX = x - (4.05 + noteBounce * 1.6);
                bool note = Pixel(NoteShape, noteX, artRow - noteOffset);
                bool noteEcho = Pixel(NoteShape, noteX + 2.3, artRow - noteOffset);
                amount = note ? .93 : noteEcho ? .26 : 0;
                return note ? CreativeAccent ?? Color.FromArgb(144, 251, 109) : Color.FromArgb(89, 189, 255);
            case MoonPhases:
                double moonX = (x - 7.9) / 2.9;
                double moonY = (row - 1.9) / 1.66;
                double disk = 1.12 - moonX * moonX - moonY * moonY;
                double terminator = Math.Cos(t * .93);
                double moonlight = moonX * Math.Sin(t * .93) + Math.Sqrt(Math.Max(0, disk)) * terminator;
                amount = disk >= 0 ? Limit(moonlight * 3) * Limit(disk * 5) : 0;
                return Mix(CreativeAccent ?? Color.FromArgb(162, 190, 255), Color.FromArgb(250, 238, 213), amount);
            case StarGate:
                double gateRadius = t * 2.65 % 6.7;
                double gate = SoftSpot(distance - gateRadius, .75);
                double gateBehind = SoftSpot(distance - gateRadius + 1.25, .71);
                double gateSpark = .4 + .6 * Math.Pow(.5 + .5 * Math.Cos(key.LightIndex * 1.21 + t * 4.2), 2);
                amount = Math.Max(gate * gateSpark, gateBehind * .55);
                return gate > gateBehind ? CreativeAccent ?? Color.FromArgb(81, 225, 255) : Color.FromArgb(195, 88, 255);
            case EnergyWalls:
                double impact = t % 4.5;
                double wallLeft = impact * 4.9, wallRight = 16 - wallLeft;
                double coolWall = SoftSpot(x - wallLeft - row * .27, 1.8);
                double warmWall = SoftSpot(x - wallRight + (4 - row) * .27, 1.8);
                double flash = SoftSpot(impact - 1.62, .63) * SoftSpot(x - 8.2, 2.64);
                amount = Math.Max(Math.Max(coolWall, warmWall), flash);
                return Mix(Mix(CreativeAccent ?? Color.FromArgb(44, 181, 255), Color.FromArgb(255, 100, 68), warmWall / (.01 + coolWall + warmWall)),
                    Color.White, .78 * flash);
            case LaserMaze:
                double laserX = 8 + 7.8 * Math.Sin(t * 1.21);
                double laserY = 2 + 2.2 * Math.Cos(t * 1.84);
                double verticalLaser = SoftSpot(x - laserX - (row - 2) * .28, .93);
                double horizontalLaser = SoftSpot(row - laserY, .53) * SoftSpot(x - laserX, 5.2);
                amount = Math.Max(verticalLaser, horizontalLaser * .82);
                return Mix(CreativeAccent ?? Color.FromArgb(255, 68, 166), Color.FromArgb(94, 254, 139), horizontalLaser);
            case Race:
                int track = Array.IndexOf(perimeter, key.LightIndex);
                double raceA = Tail(t * 9.4 % perimeter.Length, track, perimeter.Length, 4.4);
                double raceB = Tail((t * 7.7 + perimeter.Length * .46) % perimeter.Length, track, perimeter.Length, 4.1);
                amount = Math.Max(raceA, raceB);
                return raceA >= raceB ? CreativeAccent ?? Color.FromArgb(60, 232, 255) : Color.FromArgb(255, 109, 63);
            case ArrowBlades:
                double bladeTime = t % 5.4;
                int bladeDirection = (int)(bladeTime / 1.35);
                double bladeProgress = (bladeTime % 1.35) * 1.3;
                double bladeDistance = Math.Abs(x - 14.72) / 4.2 + Math.Abs(row - 3.5) * .48;
                bool bladeSide = bladeDirection == 0 ? row <= 3 : bladeDirection == 1 ? x >= 14.2 :
                    bladeDirection == 2 ? rawRow == rows.Length - 1 : x <= 14.1;
                amount = key.LightIndex == clockwiseArrows[bladeDirection] ? .98
                    : bladeSide ? .91 * SoftSpot(bladeDistance - bladeProgress, .66) : 0;
                return CreativeAccent ?? Spectrum(bladeDirection * 1.38 + bladeProgress * .26);
            case PagePortal:
                double portalTime = t % 4.4;
                int entry = portalTime < 2.2 ? pageUpIndex : pageDownIndex;
                int exit = entry == pageUpIndex ? pageDownIndex : pageUpIndex;
                double portalTravel = portalTime % 2.2;
                double transfer = Math.Max(0, Math.Sin(portalTravel / 2.2 * Math.PI));
                double tunnelX = 15.7 - transfer * 5.9;
                amount = key.LightIndex == entry ? SoftSpot(portalTravel, .84)
                    : key.LightIndex == exit ? SoftSpot(portalTravel - 1.72, .75)
                    : transfer * SoftSpot(x - tunnelX, 2.1) * SoftSpot(row - (entry == pageUpIndex ? 1.55 : 2.1), .95);
                return Mix(CreativeAccent ?? Color.FromArgb(116, 91, 255), Color.FromArgb(46, 238, 226), transfer);
            case MatrixRain:
                int stream = (int)(x + .14);
                double glyph = (t * (2.1 + stream % 4 * .46) + stream * 2.77) % 8.5 - 1;
                double afterGlyph = glyph - row;
                amount = afterGlyph < -.3 ? 0 : SoftSpot(afterGlyph, 2.65);
                return Mix(CreativeAccent ?? Color.FromArgb(59, 222, 116), Color.FromArgb(211, 255, 183), SoftSpot(afterGlyph, .52));
            case CloudStorm:
                double storm = t % 5.8;
                double cloudCenter = 3.5 + storm * 1.65;
                double cloud = SoftSpot(row - .68, 1.13) * SoftSpot(x - cloudCenter, 3.44);
                double bolt = SoftSpot(storm - 2.95, 1.16) * SoftSpot(x - cloudCenter + row * .69, .76);
                amount = Math.Max(cloud * .67, bolt);
                return Mix(CreativeAccent ?? Color.FromArgb(84, 115, 243), Color.FromArgb(234, 216, 255), bolt);
            case Koi:
                double swim = t * 1.46;
                double fishX = 8 + 5.75 * Math.Cos(swim);
                double fishY = 2 + 1.64 * Math.Sin(swim);
                double fishHead = SoftSpot(x - fishX, 1.25) * SoftSpot(row - fishY, 1.02);
                double fishTail = SoftSpot(x - (8 + 5.75 * Math.Cos(swim - .44)), 1.07) *
                    SoftSpot(row - (2 + 1.64 * Math.Sin(swim - .44)), .86);
                amount = Math.Max(fishHead, .68 * fishTail);
                return Mix(CreativeAccent ?? Color.FromArgb(251, 108, 56), Color.FromArgb(253, 221, 163), fishHead);
            case Pinwheel:
                double spinAngle = Math.Atan2(row - 2, (x - 8) / 3.05);
                double vane = Math.Pow(.5 + .5 * Math.Cos(spinAngle * 4 - t * 3.65 - distance * .7), 4);
                amount = vane * Limit(1 - distance / 4.85);
                Color spinColor = Spectrum(spinAngle + t * .48);
                return CreativeAccent.HasValue ? Mix(spinColor, CreativeAccent.Value, .45) : spinColor;
            case PolarNight:
                double curtain = 1.7 + 1.32 * Math.Sin(x * .44 + t * 1.23);
                double ribbon = SoftSpot(row - curtain, 1.08);
                double reflection = .41 * SoftSpot(row - curtain - 1.75, .71);
                amount = Math.Max(ribbon, reflection) * (.48 + .52 * (.5 + .5 * Math.Sin(x * .8 - t * 2.8)));
                return Mix(CreativeAccent ?? Color.FromArgb(45, 251, 189), Color.FromArgb(116, 118, 250), Limit((x - 2) / 12));
            case MusicTunnel:
                double tunnelDist = Math.Max(Math.Abs(x - 8) / 2.8, Math.Abs(row - 2));
                double tunnelRing = AudioLevel * 3.57;
                amount = AudioLevel * (SoftSpot(tunnelDist - tunnelRing, .93) + .32 * SoftSpot(tunnelDist - tunnelRing + .94, .71));
                return Mix(CreativeAccent ?? Color.FromArgb(53, 227, 255), Color.FromArgb(244, 83, 222), Limit(tunnelDist / 3));
            case MusicTiles:
                int block = ((int)(x * .65) + rawRow * 7) % 11;
                double tileThreshold = .25 + .75 * (.5 + .5 * Math.Cos(block * 2.29 + t * 2.08));
                amount = AudioLevel * SoftSpot(AudioLevel - tileThreshold, .25);
                return CreativeAccent ?? Spectrum(block * .65 + row * .22);
            case MusicEclipse:
                double eclipseDistance = Math.Sqrt(Math.Pow((x - 8) / 2.6, 2) + Math.Pow(row - 2, 2));
                double halo = SoftSpot(eclipseDistance - (1.58 + AudioLevel * 1.45), .85);
                amount = halo * AudioLevel;
                return Mix(CreativeAccent ?? Color.FromArgb(255, 146, 68), Color.FromArgb(255, 235, 162), halo);
            case NebulaDrift:
                double cloudX = 7.9 + 5.5 * Math.Sin(t * .61);
                double mistY = 2 + 1.0 * Math.Cos(t * .93 + x * .21);
                double cloudGas = SoftSpot(x - cloudX, 4.8) * SoftSpot(row - mistY, 2.2);
                double farGas = .44 * SoftSpot(x + cloudX - 15.6, 3.8) * SoftSpot(row + mistY - 3.9, 1.52);
                amount = Math.Max(cloudGas, farGas);
                return Mix(CreativeAccent ?? Color.FromArgb(163, 83, 255), Color.FromArgb(65, 237, 222), Limit(.35 + (x - cloudX) / 9));
            case Starfield:
                double twinkle = Math.Pow(.5 + .5 * Math.Cos(t * (1.0 + key.LightIndex % 7 * .18) + key.LightIndex * 2.39996), 12);
                double starLife = Limit((Math.Sin(t * .41 + key.LightIndex * 1.28) - .12) / .88);
                amount = twinkle * starLife;
                return Mix(CreativeAccent ?? Color.FromArgb(111, 160, 255), Color.FromArgb(231, 248, 255), twinkle);
            case NeonGradient:
                double neon = .5 + .5 * Math.Sin(x * .49 - t * 1.88 + row * .71);
                amount = Limit((neon - .29) / .71);
                return Mix(CreativeAccent ?? Color.FromArgb(255, 61, 169), Color.FromArgb(48, 164, 255), Limit(x / 16 + .19 * Math.Sin(t)));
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
                double index = rawRow * 16 + (rawRow % 2 == 0 ? x : 16 - x);
                double totalSpan = rows.Length * 16;
                double tail = (t * 24 - index + totalSpan) % totalSpan;
                amount = Limit(1 - tail / 13);
                break;
            case 12: amount = .2 + .8 * Limit(1 - Math.Abs(distance - (4.6 - t * 2.4 % 4.6)) * .9); return shade;
        }
        return shade;
    }

    private static int MapHi75BoardPreview(int hi75ModeIndex)
    {
        switch (hi75ModeIndex)
        {
            case 0: return 6;  // 常亮 -> Static
            case 1: return 5;  // 呼吸 -> Breathing
            case 2: return 0;  // 随波逐流 -> Wave
            case 3: return 7;  // 如影随形 -> Ripple
            case 4: return 4;  // 一触即发 -> Single-key
            case 5: return 2;  // 光谱循环 -> Spectrum
            case 6: return 8;  // 繁星点点 -> Starlight
            case 7: return 1;  // 踏雪无痕 -> Shimmer
            case 8: return 9;  // 彩泉涌动 -> Fountain
            case 9: return 10; // 激光射线 -> Cross beam
            case 10: return 11; // 峰回路转 -> Snake
            case 11: return 1;  // 波光粼粼 -> Shimmer
            case 12: return 3;  // 潮起潮落 -> Tide
            case 13: return 0;  // 斜风细雨 -> Diagonal wave
            case 14: return 9;  // 百花争艳 -> Blossom
            case 15: return 12; // 旋转风车 -> Spiral
            case 16: return 12; // 汇聚流光 -> Converge
            default: return 6;
        }
    }

    internal void SetCustom(CustomEffect animation, EffectFrame still)
    {
        if (animation == custom && still == singleFrame) return;
        custom = animation;
        singleFrame = still;
        elapsed.Restart();
        Invalidate();
    }

    internal byte[] MakeFrame(bool fullBrightness = false)
    {
        return MakeFrameFor(model, fullBrightness);
    }

    internal byte[] MakeFrameFor(KeyboardModel targetModel, bool fullBrightness = false)
    {
        lock (renderLock)
        {
            var previousSpec = activeSpec;
            var spec = GetSpec(targetModel);
            BindSpec(spec);
            try
            {
                var selected = !dualMode ? (singleFrame ?? (custom == null ? null : custom.At(elapsed.Elapsed.TotalMilliseconds))) : null;
                return RenderFrame(AnimationTime, selected, fullBrightness, spec);
            }
            finally
            {
                if (previousSpec != null && previousSpec != spec) BindSpec(previousSpec);
            }
        }
    }

    private byte[] RenderFrame(double time, EffectFrame selected, bool fullBrightness, BoardSpec spec = null)
    {
        if (spec == null) spec = activeSpec;
        int expectedBytes = spec.LedCount * 4;
        var frameData = new byte[expectedBytes];
        if (selected != null)
        {
            Buffer.BlockCopy(selected.Colors, 0, frameData, 0, Math.Min(selected.Colors.Length, expectedBytes));
            if (fullBrightness) return frameData;
            for (int offset = 0; offset < frameData.Length; offset += 4)
            for (int channel = 0; channel < 3; channel++)
                frameData[offset + channel] = (byte)(frameData[offset + channel] * Brightness / 255);
            return frameData;
        }
        bool interactive = IsInteractive(Effect);
        double now = interactive ? pressClock.Elapsed.TotalSeconds : 0;
        if (interactive)
        {
            double lifetime = 3 + TrailMilliseconds / 1000.0;
            presses.RemoveAll(press => now - press.Time > lifetime);
        }
        bool useCanvasFlow = dualMode && dualLayout.Mode == DualLinkMode.CanvasFlow;
        float minX = 0, minY = 0, maxX = 16.25f, maxY = 5f;
        PointF origin = PointF.Empty;
        if (useCanvasFlow)
        {
            DualWorldBounds(out minX, out minY, out maxX, out maxY);
            origin = BoardOrigin(spec.Model);
        }
        double spanX = Math.Max(16.25, maxX - minX);
        double spanY = Math.Max(4.0, (maxY - minY) - 1.0);

        for (int row = 0; row < rows.Length; row++)
        foreach (var key in rows[row])
        {
            double amount;
            Color tint;
            double localX = key.Start + key.Width / 2;
            double? mappedX = null, mappedRow = null;
            if (useCanvasFlow)
            {
                mappedX = (origin.X + localX - minX) / spanX * 16.25;
                mappedRow = (origin.Y + row - minY) / spanY * 4.0;
            }
            if (interactive)
            {
                amount = KeyGlow(spec.Model, localX, row, now, out tint);
                if (Effect == AuroraRipple)
                {
                    double ambient;
                    Color baseTint = AuroraLight(mappedX ?? localX, mappedRow ?? RowCoord(row), time, null, out ambient);
                    Color upper = Mix(Color.Black, tint, amount);
                    Color lower = Mix(Color.Black, baseTint, ambient * .40);
                    tint = Color.FromArgb(Math.Max(upper.R, lower.R), Math.Max(upper.G, lower.G), Math.Max(upper.B, lower.B));
                    amount = 1;
                }
            }
            else tint = Light(key, row, time, out amount, mappedX, mappedRow);
            var rgb = Mix(Color.Black, tint, amount * (fullBrightness ? 1 : Brightness / 255.0));
            int index = key.LightIndex * 4;
            frameData[index] = rgb.R;
            frameData[index + 1] = rgb.G;
            frameData[index + 2] = rgb.B;
            frameData[index + 3] = 255;
        }
        return frameData;
    }

#if DIAGNOSTICS
    internal void VerifyNewAnimations()
    {
        foreach (int id in Enumerable.Range(Butterfly, CreativeNames.Length + Heart - Butterfly).Where(id => !IsInteractive(id)))
        {
            Effect = id;
            var samples = Enumerable.Range(0, 20).Select(step =>
            {
                AudioLevel = step % 4 == 0 ? .81f : .43f;
                return RenderFrame(step * .28, null, true);
            }).Where(frame => frame.Where((value, index) => index % 4 != 3).Any(value => value != 0)).ToArray();
            if (samples.Length < 3 || samples.Skip(1).All(frame => frame.SequenceEqual(samples[0])))
                throw new InvalidOperationException("Effect does not produce a visible animation: " + CreativeNames[id - Heart]);
        }
        AudioLevel = 0;
    }
#endif

    private float KeyUnit { get { return Math.Min((ClientSize.Width - 37) / 16.25f, (ClientSize.Height - 31) / (float)rows.Length); } }

    private void GetDualViewport(out float unit, out float originX, out float originY)
    {
        float minX, minY, maxX, maxY;
        DualWorldBounds(out minX, out minY, out maxX, out maxY);
        float w = Math.Max(16.25f, maxX - minX);
        float h = Math.Max(5f, maxY - minY);
        unit = Math.Min((ClientSize.Width - 34f) / w, (ClientSize.Height - 28f) / h);
        originX = (ClientSize.Width - unit * w) / 2f - minX * unit;
        originY = (ClientSize.Height - unit * h) / 2f - minY * unit;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (dualMode)
        {
            float unit, ox, oy;
            GetDualViewport(out unit, out ox, out oy);
            if (unit < 3) return;
            float worldX = (e.X - ox) / unit;
            float worldY = (e.Y - oy) / unit;
            foreach (var spec in new[] { spec65X, specHi75C })
            {
                PointF boardOrigin = BoardOrigin(spec.Model);
                float lx = worldX - boardOrigin.X;
                int row = (int)Math.Floor(worldY - boardOrigin.Y);
                if (row < 0 || row >= spec.Rows.Length) continue;
                foreach (var key in spec.Rows[row])
                {
                    if (lx >= key.Start && lx < key.Start + key.Width)
                    {
                        var boardClicked = BoardKeyClicked;
                        if (boardClicked != null) boardClicked(spec.Model, key.LightIndex);
                        else if (KeyClicked != null) KeyClicked(key.LightIndex);
                        return;
                    }
                }
            }
            return;
        }
        var clicked = KeyClicked;
        float singleUnit = KeyUnit;
        if (clicked == null || singleUnit < 3) return;
        float x = (e.X - (ClientSize.Width - singleUnit * 16.25f) / 2) / singleUnit;
        int singleRow = (int)Math.Floor((e.Y - (ClientSize.Height - singleUnit * rows.Length) / 2) / singleUnit);
        if (singleRow < 0 || singleRow >= rows.Length) return;
        foreach (var key in rows[singleRow])
        {
            if (x >= key.Start && x < key.Start + key.Width)
            {
                var boardClicked = BoardKeyClicked;
                if (boardClicked != null) boardClicked(model, key.LightIndex);
                clicked(key.LightIndex);
                return;
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(Parent == null ? LightingTheme.Page : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var surface = new RectangleF(0, 0, ClientSize.Width, ClientSize.Height);
        using (var backdrop = new LinearGradientBrush(surface, Color.FromArgb(29, 39, 68), Color.FromArgb(14, 20, 37), 32))
        using (var stage = LightingTheme.Rounded(surface, 15))
            g.FillPath(backdrop, stage);

        if (dualMode)
        {
            float unit, ox, oy;
            GetDualViewport(out unit, out ox, out oy);
            if (unit < 3) return;
            PaintBoard(g, spec65X, MakeFrameFor(KeyboardModel.Tannsen65X), ox, oy, unit, "65X");
            PointF off75 = BoardOrigin(KeyboardModel.LeobogHi75C);
            PaintBoard(g, specHi75C, MakeFrameFor(KeyboardModel.LeobogHi75C), ox + off75.X * unit, oy + off75.Y * unit, unit, "Hi75C");
            return;
        }

        float singleUnit = KeyUnit;
        if (singleUnit < 3) return;
        float startX = (ClientSize.Width - singleUnit * 16.25f) / 2;
        float startY = (ClientSize.Height - singleUnit * rows.Length) / 2;
        PaintBoard(g, activeSpec, MakeFrame(), startX, startY, singleUnit, null);
    }

    private void PaintBoard(Graphics g, BoardSpec spec, byte[] colors, float startX, float startY, float unit, string badge)
    {
        var state = g.Save();
        try
        {
            g.TranslateTransform(startX, startY);
            float pad = Math.Min(8f, unit * 0.35f);
            var tray = new RectangleF(-pad, -pad, unit * 16.25f + pad * 2, unit * spec.Rows.Length + pad * 2);
            using (var shell = LightingTheme.Rounded(tray, Math.Min(12f, unit * 0.45f)))
            using (var shellFill = new SolidBrush(Color.FromArgb(13, 20, 38)))
            using (var shellEdge = new Pen(Color.FromArgb(60, 72, 105)))
            {
                g.FillPath(shellFill, shell);
                g.DrawPath(shellEdge, shell);
            }
            using (var brush = new SolidBrush(Color.Black))
            using (var rim = new Pen(Color.FromArgb(65, 78, 110)))
            using (var text = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                var background = Color.FromArgb(35, 45, 70);
                float gap = Math.Max(0.8f, Math.Min(2f, unit * 0.08f));
                for (int row = 0; row < spec.Rows.Length; row++)
                foreach (var key in spec.Rows[row])
                {
                    int led = key.LightIndex * 4;
                    var fill = Color.FromArgb(Math.Max(background.R, colors[led]), Math.Max(background.G, colors[led + 1]), Math.Max(background.B, colors[led + 2]));
                    var box = new RectangleF(key.Start * unit + gap, row * unit + gap * 0.75f, key.Width * unit - gap * 2, unit - gap * 2);
                    using (var cap = LightingTheme.Rounded(box, Math.Min(4.5f, unit * .15f)))
                    {
                        brush.Color = fill;
                        g.FillPath(brush, cap);
                        rim.Color = Color.FromArgb(Math.Max(64, (int)fill.R), Math.Max(75, (int)fill.G), Math.Max(105, (int)fill.B));
                        g.DrawPath(rim, cap);
                    }
                    if (unit >= 19)
                    {
                        brush.Color = fill.R * .2126 + fill.G * .7152 + fill.B * .0722 > 139 ? LightingTheme.Ink : Color.FromArgb(236, 241, 255);
                        g.DrawString(key.Name, keyFont, brush, box, text);
                    }
                }
            }
            if (badge != null && unit >= 7)
            {
                using (var badgeFont = new Font("Segoe UI Semibold", Math.Max(7f, Math.Min(9f, unit * 0.45f))))
                using (var badgeBrush = new SolidBrush(Color.FromArgb(170, 210, 228, 255)))
                    g.DrawString(badge, badgeFont, badgeBrush, 0, -pad - badgeFont.Height + 2);
            }
        }
        finally { g.Restore(state); }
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
    private readonly object wakeLock = new object();
    private readonly List<TaskCompletionSource<bool>> wakes = new List<TaskCompletionSource<bool>>();
    private Task session = Task.FromResult(0);
    private bool stopRequested;
    internal bool IsActive { get { return !session.IsCompleted; } }
    internal int AcknowledgedAiVersion { get; private set; }
#if DIAGNOSTICS
    internal int LastSentEffect { get; private set; }
    internal byte[] LastSentFrame { get; private set; }
#endif
    internal event Action<Exception> Failed;

    internal LivePreviewOutput(KeyboardPreview preview)
    {
        this.preview = preview;
        AcknowledgedAiVersion = -1;
#if DIAGNOSTICS
        LastSentEffect = -1;
#endif
    }

    internal void Start()
    {
        if (IsActive) return;
        stopRequested = false;
        AcknowledgedAiVersion = -1;
        session = StreamFrames();
    }

    internal Task Stop()
    {
        stopRequested = true;
        Wake();
        return session;
    }

    internal void Wake()
    {
        lock (wakeLock)
        {
            foreach (var wake in wakes) wake.TrySetResult(true);
            wakes.Clear();
        }
    }

    private TaskCompletionSource<bool> RegisterWake()
    {
        var wake = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (wakeLock) { wakes.Add(wake); }
        return wake;
    }

    private async Task StreamFrames()
    {
        List<IKeyboardDevice> devices = null;
        try
        {
            bool dual = preview.DualMode;
            devices = await Task.Run(() => dual ? KeyboardFactory.OpenAll() : new List<IKeyboardDevice> { KeyboardFactory.Open(preview.Model) });
            if (stopRequested) return;
            await Task.WhenAll(devices.Select(device => StreamDevice(device)).ToArray());
        }
        catch (Exception error)
        {
            var failed = Failed;
            if (failed != null) failed(error);
        }
        finally
        {
            if (devices != null)
            {
                foreach (var device in devices)
                {
                    try { device.Dispose(); }
                    catch { }
                }
            }
            Wake();
        }
    }

    private async Task StreamDevice(IKeyboardDevice device)
    {
        ExceptionDispatchInfo failure = null;
        int intervalMs = device.Profile.LiveFrameIntervalMs;
        int keepAliveMs = device.Profile.LiveKeepAliveMs;
        KeyboardModel targetModel = device.Profile.Model;
        try
        {
            await device.StartLive().ConfigureAwait(false);
            byte[] previous = null;
            int previousEffect = Int32.MinValue;
            var lastSend = Stopwatch.StartNew();
            while (!stopRequested)
            {
                var wake = RegisterWake();
                byte[] frame = preview.MakeFrameFor(targetModel);
                int renderedEffect = preview.Effect;
                int aiVersion = renderedEffect == KeyboardPreview.AiStatusEffect ? preview.AiStateVersion : -1;
                bool keepAliveDue = keepAliveMs > 0 && lastSend.ElapsedMilliseconds >= keepAliveMs;
                if (previous == null || renderedEffect != previousEffect || aiVersion != AcknowledgedAiVersion || keepAliveDue || !frame.SequenceEqual(previous))
                {
                    await device.WriteLiveFrame(frame).ConfigureAwait(false);
                    lastSend.Restart();
                    AcknowledgedAiVersion = aiVersion;
#if DIAGNOSTICS
                    LastSentEffect = renderedEffect;
                    LastSentFrame = frame;
#endif
                    previous = frame;
                    previousEffect = renderedEffect;
                }
                await Task.WhenAny(wake.Task, Task.Delay(intervalMs)).ConfigureAwait(false);
            }
        }
        catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }
        await device.StopLive().ConfigureAwait(false);
        if (failure != null) failure.Throw();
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
