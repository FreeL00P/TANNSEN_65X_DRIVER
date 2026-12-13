using System;
using System.Diagnostics;
using System.Drawing;

internal sealed partial class KeyboardPreview
{
    internal const int PrismDrop = 139, QuasarRail = 140, MeteorChoir = 141, AuroraWings = 142,
        DragonPulse = 143, DiamondCrown = 144, NovaCarousel = 145, PulseCity = 146,
        NebulaLanterns = 147, CoralBloom = 148, PhotonWeave = 149, PhoenixRise = 150,
        MoonlitTide = 151, GravityLens = 152;
    internal const int AiStatusEffect = -2;
    private readonly Stopwatch beatClock = new Stopwatch();
    private readonly Stopwatch aiClock = Stopwatch.StartNew();
    private AiPhase aiPhase;
    private string aiClient;
    internal int AiStateVersion { get; private set; }

    private static string[] MusicShowNames()
    {
        return new[]
        {
            "棱镜坠落", "类星体双轨", "流星合唱", "极光羽翼", "电龙穿键", "钻石加冕", "双星漩涡",
            "节拍夜城", "星云天灯", "珊瑚爆燃", "光子编织", "凤凰涅槃", "月下潮汐", "引力透镜"
        };
    }

    internal void MarkBeat()
    {
        if (!beatClock.IsRunning || beatClock.ElapsedMilliseconds >= 170) beatClock.Restart();
    }

    internal void ClearBeat() { beatClock.Reset(); }

    internal void SetAiStatus(AiPhase phase, string client)
    {
        if (aiPhase == phase && aiClient == client) return;
        aiPhase = phase;
        aiClient = client;
        AiStateVersion++;
        aiClock.Restart();
    }

    private Color MusicShowLight(Key key, double x, int row, double t, out double amount)
    {
        double level = AudioLevel;
        double edge = AudioBeat;
        double age = beatClock.IsRunning ? beatClock.Elapsed.TotalSeconds : 10;
        double impulse = Math.Exp(-Math.Min(10, age) * 3.3) * (level + edge);
        double u = (x - 8) / 3.8, v = (row - 2) / 1.27, radius = Math.Sqrt(u * u + v * v);
        double angle = Math.Atan2(v, u);
        double noise = KeyNoise(key.LightIndex);
        amount = 0;
        if (level < .003 && edge < .003) return Color.Black;
        switch (Effect)
        {
            case PrismDrop:
                double split = SoftSpot(u, .41 + level) * SoftSpot(v + .6, 1.55);
                double refraction = SoftSpot(v - Math.Abs(u) * .80 + age * 1.8 - .8, .70) * impulse;
                amount = Math.Max(split * level, refraction) + .26 * level * SoftSpot(v + 1.3, .9) * Wave(u * 4 + t);
                return Mix(CreativeAccent ?? Color.AliceBlue, Spectrum(u * 2.2 + v * 1.8 + t), Math.Abs(u) * .65);
            case QuasarRail:
                double beam = SoftSpot(v - .35 * Math.Sin(x * .87 + t * 2.0), .35 + level * .45);
                double traffic = Math.Pow(Wave(Math.Abs(u) * 5.5 - t * 8), 5);
                amount = level * beam * (.35 + .65 * traffic) + impulse * SoftSpot(Math.Abs(u) - age * 6.5, .52);
                return Mix(CreativeAccent ?? Color.BlueViolet, Color.Aquamarine, traffic);
            case MeteorChoir:
                double fall = Cycle(noise * .85 + t * (.35 + level * .4) - row * .16 - x * .053);
                double streak = SoftSpot(fall - .19, .20) * (.31 + noise * .69);
                double strike = SoftSpot(v - 1.4 + age * 2, .43) * impulse;
                amount = Math.Max(level * streak, strike);
                return Mix(CreativeAccent ?? Color.Teal, Color.LightYellow, streak + strike);
            case AuroraWings:
                double spread = Math.Abs(u);
                double feather = SoftSpot(v + spread * (.60 + .45 * level) - Math.Sin(spread * 4 - t * 2) * .52, .58);
                double center = SoftSpot(u, .43) * SoftSpot(v, 1.5);
                amount = Math.Max(feather * level * (.40 + .60 * Wave(spread * 5 - t * 3)), center * (level + impulse));
                return Mix(CreativeAccent ?? Color.MediumSpringGreen, Color.Magenta, Wave(spread * 1.9 - t));
            case DragonPulse:
                double path = Math.Sin(x * .47 - t * 2.4) * (1 + level * .64);
                double head = 8 + 7 * Math.Sin(t * 1.7);
                double hot = SoftSpot(x - head, 2.1);
                double body = SoftSpot(v - path, .55 + .45 * level);
                amount = body * (.28 + .72 * Wave((head - x) * .78)) * level + hot * body * impulse;
                return Mix(CreativeAccent ?? Color.OrangeRed, Color.LightGoldenrodYellow, hot);
            case DiamondCrown:
                double diamond = Math.Abs(u) + Math.Abs(v);
                double shell = SoftSpot(diamond - (.82 + 1.5 * level), .50);
                double rays = Math.Pow(Wave(angle * 7 + t * 2.1), 4) * SoftSpot(radius - age * 5.2, .67);
                amount = shell * level + rays * impulse;
                return Mix(CreativeAccent ?? Color.MediumSlateBlue, Color.White, shell * .68 + rays);
            case NovaCarousel:
                double lobeA = SoftSpot(u - 1.2 * Math.Cos(t * 2), .73) * SoftSpot(v - .94 * Math.Sin(t * 2), .94);
                double lobeB = SoftSpot(u + 1.2 * Math.Cos(t * 2), .73) * SoftSpot(v + .94 * Math.Sin(t * 2), .94);
                double corona = SoftSpot(radius - age * 4.7, .49) * impulse;
                amount = level * Math.Max(lobeA, lobeB) + corona;
                return Mix(Mix(CreativeAccent ?? Color.Cyan, Color.DeepPink, lobeB / (.01 + lobeA + lobeB)), Color.White, corona);
            case PulseCity:
                double floor = 4.4 - level * (2.8 + 2.1 * KeyNoise((int)(x * 1.55))) - impulse;
                double windows = .46 + .54 * Wave(noise * 17 + t * 3);
                amount = level * Limit((row - floor) * 1.28) * windows + .45 * impulse * SoftSpot(row - floor, 1);
                return Mix(CreativeAccent ?? Color.DarkOrchid, Color.Gold, Limit((row - floor) / 3 + windows * .18));
            case NebulaLanterns:
                double lift = Cycle(t * .34 + KeyNoise((int)x + 87) - row * .19);
                double lantern = SoftSpot(lift - .20, .17) * (.18 + .82 * Wave(u * 5 + t));
                double glow = SoftSpot(radius - 1.45, 1.38) * .28;
                amount = level * Math.Max(glow, lantern) + impulse * SoftSpot(radius - age * 3.7, .46) * .58;
                return Mix(CreativeAccent ?? Color.Indigo, Color.Coral, lantern + impulse);
            case CoralBloom:
                double petals = Math.Pow(Wave(angle * 5.0 + t - radius * 2.3), 3);
                double blooming = SoftSpot(radius - (.50 + level * 1.7 + impulse * .45), 1.02);
                amount = (level + impulse * .33) * blooming * (.16 + .84 * petals);
                return Mix(CreativeAccent ?? Color.DeepPink, Color.Orange, petals);
            case PhotonWeave:
                double crossingA = Math.Pow(Wave(x * .71 + v * 2.4 - t * 4), 6);
                double crossingB = Math.Pow(Wave(x * .68 - v * 2.4 + t * 4), 6);
                double intersection = crossingA * crossingB;
                amount = level * Math.Max(crossingA, crossingB) * .80 + impulse * intersection;
                return Mix(Mix(CreativeAccent ?? Color.MediumVioletRed, Color.SpringGreen, crossingB), Color.White, intersection);
            case PhoenixRise:
                double ascend = SoftSpot(v - 1.65 + age * 5.8, .75) * impulse;
                double tail = SoftSpot(u, .7 + level * .67) * Limit((v + 1.4) / 3);
                double wing = SoftSpot(v + Math.Abs(u) * 1.28 - .58 - Math.Sin(u * 2.0 + t * 3) * .51, .79);
                amount = Math.Max(level * (.82 * wing + .39 * tail), ascend * (wing + tail));
                return Mix(CreativeAccent ?? Color.Red, Color.Gold, Limit(wing + ascend));
            case MoonlitTide:
                double coast = Math.Sin(u * 2.2 - t * 2.0) * (level + .32);
                double surf = SoftSpot(v - coast, .45 + level * .62);
                double reflection = SoftSpot(u - .58 * Math.Sin(t * .72), 1.0) * Limit((v + .70) / 2.3);
                amount = level * (.77 * surf + .40 * reflection) + impulse * reflection * .65;
                return Mix(CreativeAccent ?? Color.DarkBlue, Color.LightCyan, surf + reflection);
            case GravityLens:
                double arc = SoftSpot(radius - (1.63 - .74 * level), .63);
                double drift = Math.Pow(Wave(angle * 2 + t * 3 + 1.8 / (.25 + radius)), 3);
                double collapse = SoftSpot(radius - Math.Max(.15, 2.9 - age * 6.8), .42);
                amount = level * arc * (.40 + .60 * drift) + impulse * collapse;
                return Mix(CreativeAccent ?? Color.MediumPurple, Color.LightGoldenrodYellow, drift * .53 + impulse);
            default:
                return Color.Black;
        }
    }

    private Color AiStatusLight(Key key, double x, int row, out double amount)
    {
        double t = aiClock.Elapsed.TotalSeconds;
        double u = (x - 8) / 3.6, v = (row - 2) / 1.23;
        double radius = Math.Sqrt(u * u + v * v);
        bool letter = key.Name.Length == 1 && key.Name[0] >= 'A' && key.Name[0] <= 'Z';
        bool digit = key.Name.Length == 1 && key.Name[0] >= '0' && key.Name[0] <= '9';
        bool punctuation = key.Name.Length == 1 && "[];'./".IndexOf(key.Name[0]) >= 0;
        Color identity = aiClient == "zcode" ? Color.DeepPink : aiClient == "gemini" ? Color.DeepSkyBlue : Color.MediumSlateBlue;
        bool badge = key.Name == "Esc" && aiClient == "codex" || key.Name == "PgUp" && aiClient == "zcode" ||
            key.Name == "PgDn" && aiClient == "gemini";
        if (badge && (aiPhase == AiPhase.Idle || aiPhase == AiPhase.Running || aiPhase == AiPhase.Waiting))
        {
            amount = .75;
            return identity;
        }
        switch (aiPhase)
        {
            case AiPhase.Thinking:
                double cursor = 1.5 + 9 * (1 - Math.Abs(2 * Cycle(t * .58) - 1));
                double scan = SoftSpot(x - cursor, 3.0);
                amount = digit ? .28 + .72 * scan : 0;
                return Mix(Color.MediumSlateBlue, Color.LightSkyBlue, scan);
            case AiPhase.Running:
                double belt = SoftSpot(v - .47 * Math.Sin(x * .50 - t * 5), .58);
                amount = belt * (.33 + .65 * Math.Pow(Wave(x * 1.42 - t * 9), 3)) +
                    .39 * SoftSpot(x - 16 * Cycle(t * .82), 1.76);
                return Mix(Color.Teal, Color.Aqua, belt);
            case AiPhase.Waiting:
                bool arrows = key.Name == "Enter" || key.Name == "↑" || key.Name == "↓" || key.Name == "←" || key.Name == "→";
                amount = arrows ? .47 + .53 * Wave(t * 4.4) : .34 * SoftSpot(radius - (1.1 + Cycle(t * .48) * 1.87), .50);
                return Mix(Color.DarkOrange, Color.Gold, amount);
            case AiPhase.Typing:
                double sweep = Math.Pow(Wave(x * .81 + row * .97 - t * 6.5), 2);
                amount = letter || punctuation ? .32 + .68 * sweep : 0;
                return Mix(Color.DeepPink, Color.LightPink, sweep);
            case AiPhase.Finished:
                amount = row == 2 && letter ? .78 + .22 * Limit(1 - t * 2) : 0;
                return Color.LimeGreen;
            default:
                amount = key.LightIndex == 98 ? .15 + .13 * Wave(t * 1.6) : 0;
                return Color.SlateBlue;
        }
    }
}
