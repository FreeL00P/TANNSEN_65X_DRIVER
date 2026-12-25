using System;
using System.Drawing;

internal sealed partial class KeyboardPreview
{
    internal const int OceanWave = 90,
        ColorBloom = 91,
        OpticalOrbit = 92,
        AuroraCurtain = 93,
        FourRibbons = 94,
        SunsetBelt = 95,
        Watercolor = 96,
        NeonGrid = 97,
        TiltedRay = 98,
        ReverseRainbow = 99,
        SineSweep = 100,
        PatrolLight = 101,
        CometPatrol = 102,
        ThunderCharge = 103,
        PixelRemix = 104,
        CodeDecode = 105,
        TimeTunnel = 106,
        LightOrbs = 107,
        GravityBall = 108,
        TwinHeart = 109,
        HeartEcg = 110,
        HeartTrace = 111,
        WovenHeart = 112,
        NeonHeart = 113,
        HeartRipple = 114,
        FireworkFinale = 115,
        HeavyRain = 116,
        RainCurtain = 117,
        SnowDrift = 118,
        EmberRise = 119,
        BlueFire = 120,
        FourSeasons = 121,
        MeteorDawn = 122,
        LofiDrift = 123,
        StarlightWater = 124,
        BeatFlash = 125,
        CenterPulse = 126,
        RadialMeter = 127,
        RhythmFlame = 128,
        BeatSpark = 129,
        AudioPlasma = 130,
        AudioSine = 131,
        EdgeMeter = 132,
        KeyRay = 133,
        KeySnow = 134,
        TwinRipple = 135,
        DiamondRipple = 136,
        TypedLove = 137,
        KeyOrbit = 138;

    private static string[] AdditionalNames()
    {
        return new[]
        {
            "碧海波浪", "全键色彩循环", "绕键光轨", "极光帘幕", "四重彩带", "晚霞光带", "水彩晕染", "合成波网格", "斜光掠过", "逆流彩虹", "正弦折返",
            "红蓝警示灯", "周回流星", "雷霆蓄能", "像素重组", "矩阵解码", "时光隧道", "流光圆球", "重力弹球",
            "并肩双心", "心电告白", "描绘爱心", "光织爱心", "霓虹之心", "心形回响", "烟花终章",
            "大颗雨滴", "倾斜雨幕", "落雪堆积", "余烬升腾", "幽蓝烈焰", "四季轮转", "流星破晓", "低保真漂流", "星河水面",
            "音乐拍点闪光", "音乐中心脉冲", "音乐放射等高线", "音乐节奏火焰", "音乐节拍火花", "音乐等离子弧", "音乐 S 形律动", "音乐底边电平",
            "指尖光线", "按键飞雪", "双层涟漪", "菱形冲击", "打字送爱心", "按键卫星",
        };
    }

    private static EffectCategory AdditionalCategory(int id)
    {
        if (id >= OceanWave && id <= SineSweep) return EffectCategory.Flow;
        if (id >= PatrolLight && id <= GravityBall) return EffectCategory.Chase;
        if (id >= TwinHeart && id <= FireworkFinale) return EffectCategory.Patterns;
        if (id >= HeavyRain && id <= StarlightWater) return EffectCategory.Nature;
        if (id >= BeatFlash && id <= EdgeMeter) return EffectCategory.Audio;
        if (id >= KeyRay && id <= KeyOrbit) return EffectCategory.Interaction;
        throw new ArgumentOutOfRangeException("id", "创意灯效缺少分类。");
    }

    private static double Cycle(double phase) { return phase - Math.Floor(phase); }
    private static double Wave(double phase) { return .5 + .5 * Math.Sin(phase); }
    private static double KeyNoise(int seed) { return Cycle(Math.Sin(seed * 12.9898 + .172) * 43758.5453); }

    private Color AdditionalLight(Key key, double x, double row, int artRow, double t, out double amount)
    {
        double u = (x - 8) / 4, v = (row - 2) / 1.25, d = Math.Sqrt(u * u + v * v);
        double theta = Math.Atan2(v, u);
        double noise = KeyNoise(key.LightIndex);
        double a = AudioLevel;
        switch (Effect)
        {
            case OceanWave:
                double crest = Wave(x * .71 - t * 2.8 + Math.Cos(row * .86 + t * .9));
                double foam = Math.Pow(crest, 9) * Wave(x * 1.1 + row * 2 + t);
                amount = .30 + .65 * crest;
                return Mix(CreativeAccent ?? Color.MidnightBlue, Mix(Color.Turquoise, Color.White, foam), crest);
            case ColorBloom:
                amount = .7 + .3 * Wave(t * 1.9);
                return CreativeAccent.HasValue ? Mix(CreativeAccent.Value, Spectrum(t * .96), .38) : Spectrum(t * .96);
            case OpticalOrbit:
                int border = Array.IndexOf(perimeter, key.LightIndex);
                amount = Tail(t * 10 % perimeter.Length, border, perimeter.Length, 9);
                double counter = Tail((t * 10 + 15) % perimeter.Length, border, perimeter.Length, 5);
                amount = Math.Max(amount, counter * .7);
                return Mix(CreativeAccent ?? Color.Aqua, Color.DeepPink, counter);
            case AuroraCurtain:
                double ribbonHeight = 2 + 1.5 * Math.Sin(x * .59 - t * 1.65);
                double curtain = SoftSpot(row - ribbonHeight, 1.3);
                amount = curtain + .27 * Limit((ribbonHeight - row) / 3) * Wave(t + x);
                return Mix(CreativeAccent ?? Color.MediumSpringGreen, Color.MediumPurple, Wave(x * .41 + t * .63));
            case FourRibbons:
                double ribbons = x * .20 - row * .31 - t * .71;
                int band = (int)(Cycle(ribbons / 4) * 4);
                amount = .24 + .76 * Math.Pow(Math.Sin(Math.PI * Cycle(ribbons)), .6);
                return CreativeAccent ?? RibbonColors[band];
            case SunsetBelt:
                double horizon = 2.7 - .26 * Math.Sin(x * .52 + t);
                double heat = SoftSpot(row - horizon, 2.9);
                double sun = SoftSpot(x - (8 + 6 * Math.Sin(t * .64)), 4.7) * SoftSpot(row - 2, 2.4);
                amount = .15 + .57 * heat + .28 * sun;
                return Mix(CreativeAccent ?? Color.DarkMagenta, Mix(Color.Tomato, Color.Gold, sun), heat);
            case Watercolor:
                double first = SoftSpot(u - 1.6 * Math.Sin(t * .8), 2.2) * SoftSpot(v - Math.Sin(u + t), 1.9);
                double second = SoftSpot(u + 1.6 * Math.Sin(t * .8), 2.4) * SoftSpot(v + Math.Cos(u - t), 1.9);
                amount = Math.Max(first, second) * .9;
                return Mix(CreativeAccent ?? Color.Orchid, Color.PaleTurquoise, second / (.01 + first + second));
            case NeonGrid:
                double lane = SoftSpot(Math.Sin((x - 8) * (.65 - .062 * row)), .50);
                double movingLine = SoftSpot(Math.Sin((Math.Sqrt(row + 1) * 3.7 + t * 2.8)), .59);
                amount = Math.Max(lane * (.24 + .14 * row), movingLine * (.30 + .12 * row));
                return Mix(CreativeAccent ?? Color.HotPink, Color.DeepSkyBlue, row / 4.0);
            case TiltedRay:
                double tilt = Cycle((x - row * 1.6) / 16.0 - t * .37);
                amount = Math.Pow(1 - tilt, 5) + .31 * SoftSpot(tilt - .47, .15);
                return Mix(CreativeAccent ?? Color.SandyBrown, Color.White, amount * .65);
            case ReverseRainbow:
                amount = .52 + .48 * Wave(x * .63 + t * 2.3 - row * .44);
                return Mix(Spectrum(x * .55 + row * .48 + t * 2.8), CreativeAccent ?? Spectrum(x * .55 + t * 2.8), .38);
            case SineSweep:
                double sine = 2 + 1.9 * Math.Sin(x * .52 - t * 2.6);
                amount = SoftSpot(row - sine, 1.32);
                return Mix(CreativeAccent ?? Color.SpringGreen, Color.AliceBlue, amount * .70);
            case PatrolLight:
                double cycle = Cycle(t / 2.4);
                double flash = Math.Pow(Wave(t * 31), 3);
                amount = (cycle < .5 ? Limit((9 - x) / 2) : Limit((x - 7) / 2)) * flash;
                return CreativeAccent ?? (cycle < .5 ? Color.Red : Color.DodgerBlue);
            case CometPatrol:
                double comet = Tail(t * 17 % perimeter.Length, Array.IndexOf(perimeter, key.LightIndex), perimeter.Length, 13);
                amount = comet * comet;
                return Mix(CreativeAccent ?? Color.Crimson, Color.LemonChiffon, amount);
            case ThunderCharge:
                double charge = Cycle(t / 3.3);
                double bolt = SoftSpot(row - 2 - Math.Sin(x * .76) - Math.Cos(x * 1.56) * .54, 1.12);
                amount = charge < .75 ? bolt * Math.Pow(charge / .75, 2) * .52 :
                    bolt * Math.Pow(Wave(t * 53), 3) + SoftSpot(d, 3.4) * SoftSpot(charge - .82, .10) * .56;
                return Mix(CreativeAccent ?? Color.MediumSlateBlue, Color.White, Math.Pow(amount, 2));
            case PixelRemix:
                double slot = t * 2.05;
                int cluster = (int)(x / 2.4) + 9 * ((int)row / 2);
                double pixel = KeyNoise(cluster + (int)slot * 131);
                amount = Limit((pixel - .35) * 1.5) * (.26 + .74 * Math.Sin(Math.PI * Cycle(slot)));
                return CreativeAccent ?? Spectrum(pixel * 6.28 + Math.Floor(slot) * .38);
            case CodeDecode:
                double decode = Cycle((x + row * .9) / 18 - t * .37);
                amount = decode < .25 ? SoftSpot(decode, .25) : .3 * Limit((KeyNoise(key.LightIndex + (int)(t * 8) * 41) - .72) * 4);
                return Mix(CreativeAccent ?? Color.LawnGreen, Color.Honeydew, amount);
            case TimeTunnel:
                double tunnel = Wave(d * 5.8 + t * 6.2 + Math.Sin(theta * 3) * .45);
                amount = Math.Pow(tunnel, 4) * (.36 + .64 * Wave(theta * 4 - t * 2));
                return Mix(CreativeAccent ?? Color.DarkViolet, Color.Cyan, tunnel * .75);
            case LightOrbs:
                double orb1 = SoftSpot(u - 1.65 * Math.Sin(t * 1.44), 1.0) * SoftSpot(v - 1.12 * Math.Cos(t * 1.44), 1.2);
                double orb2 = SoftSpot(u + 1.58 * Math.Cos(t * 1.25), 1.1) * SoftSpot(v - Math.Sin(t * 1.25), 1.1);
                amount = Math.Max(orb1, orb2);
                return Mix(CreativeAccent ?? Color.DeepSkyBlue, Color.Gold, orb2 / (.01 + orb1 + orb2));
            case GravityBall:
                double flight = Cycle(t / 1.1);
                double ballY = 4.15 - 3.7 * (4 * flight * (1 - flight));
                double ballX = 8 + 7.0 * Math.Sin(t * .80);
                double ball = SoftSpot(x - ballX, 1.8) * SoftSpot(row - ballY, 1.4);
                double bounce = SoftSpot(row - 4, 1.1) * SoftSpot(x - ballX, 3.4) * SoftSpot(ballY - 4, .8);
                amount = Math.Max(ball, .58 * bounce);
                return Mix(CreativeAccent ?? Color.Coral, Color.White, ball * .8);
            case TwinHeart:
                bool left = Pixel(SmallHeart, x - 1.4, artRow - 1);
                bool right = Pixel(SmallHeart, x - 9.4, artRow - 1);
                amount = left ? .25 + .75 * Wave(t * 4) : right ? .25 + .75 * Wave(t * 4 + 1.9) : 0;
                return CreativeAccent ?? (left ? Color.DeepPink : Color.MediumOrchid);
            case HeartEcg:
                double ecg = Math.Abs(x - 8.3);
                double line = 2 - 1.7 * SoftSpot(x - 7.6, 1.55) + 1.36 * SoftSpot(x - 9.0, 1.05);
                double trace = SoftSpot(row - line, .9) * (1 - Cycle((t * 8 + 16 - x) / 16));
                amount = Math.Max(trace, IsHeartKey(x, artRow) ? .40 * SoftSpot(ecg - t * 2 % 5, 1.8) : 0);
                return Mix(CreativeAccent ?? Color.Red, Color.PaleGreen, trace);
            case HeartTrace:
                double draw = Cycle((theta + Math.PI / 2) / (2 * Math.PI) - t * .32);
                amount = IsHeartKey(x, artRow) ? .12 + .88 * SoftSpot(draw - .2, .23) : 0;
                return Mix(CreativeAccent ?? Color.HotPink, Color.LightPink, amount);
            case WovenHeart:
                double warp = Wave(x * 2 - row * 2.3 - t * 4);
                double weft = Wave(x * 2 + row * 1.4 + t * 3);
                amount = IsHeartKey(x, artRow) ? .2 + .8 * Math.Max(warp, weft) : 0;
                return Mix(CreativeAccent ?? Color.Purple, Color.HotPink, warp / (.01 + warp + weft));
            case NeonHeart:
                bool outline = IsHeartKey(x, artRow) && (!IsHeartKey(x + 1, artRow) || !IsHeartKey(x - 1, artRow) ||
                    !IsHeartKey(x, artRow + 1) || !IsHeartKey(x, artRow - 1));
                amount = outline ? .55 + .45 * Wave(theta * 3 - t * 2.8) : IsHeartKey(x, artRow) ? .10 : 0;
                return Mix(CreativeAccent ?? Color.Magenta, Color.Aqua, Wave(theta - t));
            case HeartRipple:
                double resonance = t * 1.85 % 4.2;
                amount = IsHeartKey(x, artRow) ? .44 + .35 * Wave(t * 3.6) : .69 * SoftSpot(d - resonance, .46);
                return Mix(CreativeAccent ?? Color.DeepPink, Color.LightSalmon, d / 3);
            case FireworkFinale:
                double burst = Cycle(t / 2.15);
                double r1 = Math.Sqrt((u + 1.1) * (u + 1.1) + v * v);
                double r2 = Math.Sqrt((u - 1.1) * (u - 1.1) + (v + .36) * (v + .36));
                double blue = SoftSpot(r1 - burst * 3.7, .63) * (1 - burst);
                double gold = SoftSpot(r2 - Cycle(burst + .32) * 3.4, .61) * (1 - Cycle(burst + .32));
                amount = Math.Max(blue, gold) * (.48 + .52 * noise);
                return Mix(CreativeAccent ?? Color.MediumSlateBlue, Color.Gold, gold / (.01 + blue + gold));
            case HeavyRain:
                double falling = Cycle(x * .154 + .19 * Math.Sin(x * 5) + t * .94 - row * .167);
                amount = falling < .24 ? 1 - falling / .24 : row >= 3.8 ? .19 * SoftSpot(falling - .86, .14) : 0;
                return Mix(CreativeAccent ?? Color.RoyalBlue, Color.LightCyan, amount);
            case RainCurtain:
                double sheets = Wave(x * .91 - row * .65 - t * 2.8);
                amount = Math.Pow(sheets, 3) * (.34 + .66 * Wave(row * 2.8 - t * 6 + noise * 5));
                return Mix(CreativeAccent ?? Color.SteelBlue, Color.LightSteelBlue, sheets);
            case SnowDrift:
                double snowfall = SoftSpot(Cycle(t * .29 + noise - row * .17) - .15, .14);
                double snowbed = Limit((row + .11 - (4.1 - Cycle(t / 8) * 2.25 + .25 * Math.Sin(x))) * 1.65);
                amount = Math.Max(snowfall * .7, snowbed * .6);
                return Mix(CreativeAccent ?? Color.LightSteelBlue, Color.White, snowfall);
            case EmberRise:
                double rising = Cycle(t * (.4 + noise * .2) + noise + row * .22);
                amount = SoftSpot(rising - .2, .20) * (.25 + .16 * row) * (.45 + .55 * Wave(t * 10 + noise * 40));
                return Mix(CreativeAccent ?? Color.Firebrick, Color.Orange, amount);
            case BlueFire:
                double plume = Wave(t * 5.4 + x * 1.06 + Math.Cos(t * 3.0 - x * .61));
                double flame = Limit((row - 2.6 + plume * 2.6) * .64);
                amount = flame * (.55 + .45 * plume);
                return Mix(CreativeAccent ?? Color.MediumBlue, Color.Aquamarine, Math.Pow(amount, 2));
            case FourSeasons:
                double season = t / 3.15;
                int current = (int)(season % 4);
                double breeze = .5 + .36 * Wave(t * 1.3 - x * .7 + row);
                amount = breeze + .12 * Math.Pow(Wave(t * 3 + noise * 31), 6);
                Color seasonTint = Mix(SeasonColors[current], SeasonColors[(current + 1) % 4], Limit((Cycle(season) - .68) / .32));
                return Mix(CreativeAccent ?? seasonTint, seasonTint, .55);
            case MeteorDawn:
                double dawn = Wave(t * 1.06 - row * .44);
                double meteor = SoftSpot(Cycle((t * 7 - x + row * 2.25) / 17) - .15, .13) * SoftSpot(row - (4.1 - (t * 1.7 % 5)), 1.6);
                amount = .24 * dawn + .75 * meteor;
                return Mix(CreativeAccent ?? Color.Indigo, Mix(Color.OrangeRed, Color.White, meteor), Limit(dawn + meteor));
            case LofiDrift:
                double tape = Wave(x * .47 - row * .43 - t * .83);
                double flick = .94 + .06 * Wave(t * 14 + row * .81);
                amount = (.24 + .56 * tape) * flick;
                return Mix(CreativeAccent ?? Color.SlateBlue, Color.LightSalmon, tape);
            case StarlightWater:
                double reflect = Wave(x * .86 + Math.Sin(row - t) - t * 1.7);
                double star = Math.Pow(Wave(t * (1.7 + noise) + noise * 71), 12);
                amount = row <= 1 ? star * .86 : reflect * (.16 + star * .54);
                return Mix(CreativeAccent ?? Color.RoyalBlue, Color.LightCyan, star);
            case BeatFlash:
                amount = Math.Max(a * a * (.85 + .15 * Wave(x * .6 + t)), AudioBeat);
                return Mix(CreativeAccent ?? Color.HotPink, Color.White, Math.Max(a, AudioBeat));
            case CenterPulse:
                amount = a * SoftSpot(Math.Abs(u), .22 + a * 2.6) * (.43 + .57 * SoftSpot(v, 2.6));
                return Mix(CreativeAccent ?? Color.Cyan, Color.MediumPurple, Math.Abs(u) / 2.6);
            case RadialMeter:
                double radial = SoftSpot(d - a * 2.95, .56);
                amount = a * (.72 * radial + .28 * Limit(1 - d / (.01 + a * 2.95)));
                return CreativeAccent ?? Spectrum(theta + d * 1.2);
            case RhythmFlame:
                double heatline = 4.5 - a * (3.3 + 2.2 * Wave(x * .76 + t * 4));
                amount = a * Limit((row - heatline) * 1.45);
                return Mix(CreativeAccent ?? Color.OrangeRed, Color.Gold, Limit((row - heatline) / 3));
            case BeatSpark:
                double flicker = KeyNoise(key.LightIndex + (int)(t * 10) * 107);
                amount = Math.Max(a, AudioBeat) * Limit((flicker - 1 + (a + AudioBeat * .40) * .85) * 3.7);
                return Mix(CreativeAccent ?? Color.Aqua, Color.Gold, flicker);
            case AudioPlasma:
                double plasma = Math.Sin(x * .76 + t * 2.64) * (a * 2.3) + .39 * Math.Sin(x * 2.8);
                amount = a * SoftSpot((row - 2) - plasma, 1.1);
                return Mix(CreativeAccent ?? Color.MediumPurple, Color.LightCyan, amount);
            case AudioSine:
                double soundwave = 2 + Math.Sin(x * .50 - t * 2.3) * 2.2 * a;
                amount = a * SoftSpot(row - soundwave, .98 + a * .33);
                return Mix(CreativeAccent ?? Color.DeepPink, Color.Turquoise, x / 16);
            case EdgeMeter:
                int step = Array.IndexOf(perimeter, key.LightIndex);
                double edge = Math.Abs(step - perimeter.Length * .72);
                edge = Math.Min(edge, perimeter.Length - edge);
                amount = step >= 0 ? a * Limit(a * perimeter.Length * .52 - edge + .4) : 0;
                return Mix(CreativeAccent ?? Color.LimeGreen, Color.OrangeRed, edge / 14);
            default:
                throw new ArgumentOutOfRangeException("Effect");
        }
    }

    private double AdditionalKeyGlow(double dx, double dy, double distance, double age, double trail, out Color color)
    {
        double speed = 4.5 + 2.3 * Speed;
        double spread = age * speed;
        double fade = Limit(1 - age / (trail + .48));
        double core = SoftSpot(distance, 1.1) * Limit(1 - age / trail);
        double light;
        switch (Effect)
        {
            case KeyRay:
                double beam = Math.Min(Math.Abs(dx), Math.Abs(dy));
                light = SoftSpot(beam, .9) * Limit(1 - (spread - distance) / (trail * speed + .01)) *
                    Limit((spread + .75 - distance) * 2);
                color = Mix(Color.DeepSkyBlue, Color.White, core);
                break;
            case KeySnow:
                double snow = SoftSpot(Math.Abs(dy) - spread * .64, 1.45);
                light = snow * SoftSpot(dx - Math.Sin(age * 5 + dy) * 1.26, 3.3) * fade;
                color = Mix(Color.LightSkyBlue, Color.White, snow);
                break;
            case TwinRipple:
                light = Math.Max(SoftSpot(distance - spread, 1.33), .55 * SoftSpot(distance - spread + 2.75, 1.24)) * fade;
                color = Mix(Color.MediumPurple, Color.Turquoise, distance / 8);
                break;
            case DiamondRipple:
                light = SoftSpot(Math.Abs(dx) + Math.Abs(dy) - spread, 1.85) * fade;
                color = Mix(Color.DeepPink, Color.Gold, distance / 12);
                break;
            case TypedLove:
                bool inHeart = Pixel(SmallHeart, dx + 2.5, (int)Math.Round(dy / 2.1) + 2);
                light = inHeart ? fade * Limit((spread + .8 - distance) * .7) : 0;
                color = Mix(Color.DeepPink, Color.LightPink, fade);
                break;
            case KeyOrbit:
                double angle = age * (3 + Speed);
                double orbit = Math.Min(3.2, spread * .7);
                double satellite = SoftSpot(dx - Math.Cos(angle) * orbit, 1.5) * SoftSpot(dy - Math.Sin(angle) * orbit, 1.8);
                double opposite = SoftSpot(dx + Math.Cos(angle) * orbit, 1.3) * SoftSpot(dy + Math.Sin(angle) * orbit, 1.7);
                light = Math.Max(satellite, opposite * .56) * fade;
                color = Mix(Color.MediumSlateBlue, Color.Gold, satellite);
                break;
            default:
                throw new ArgumentOutOfRangeException("Effect");
        }
        return Math.Max(core, light);
    }

    private static readonly Color[] RibbonColors = { Color.Violet, Color.Cyan, Color.SpringGreen, Color.Orange };
    private static readonly Color[] SeasonColors = { Color.Pink, Color.MediumSeaGreen, Color.DarkOrange, Color.LightSkyBlue };
    private static readonly string[] SmallHeart = { "11011", "11111", "01110", "00100" };
}
