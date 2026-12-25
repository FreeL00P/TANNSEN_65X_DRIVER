using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

internal enum KeyboardModel
{
    Tannsen65X,
    LeobogHi75C
}

internal sealed class KeyboardState
{
    internal int Mode;
    internal byte Brightness;
    internal byte Speed;
    internal Color Color;
    internal bool IsBoardStatic;
    internal bool UsesPaletteColor;
    internal byte[] RawState;
}

internal sealed class KeyboardProfile
{
    internal readonly KeyboardModel Model;
    internal readonly string Name;
    internal readonly string ShortName;
    internal readonly string Subtitle;
    internal readonly string[] Modes;
    internal readonly int BoardStaticModeId;
    internal readonly int StaticColorModeIndex;
    internal readonly int LedCount;
    internal readonly int FrameBytes;
    internal readonly int LiveFrameIntervalMs;
    internal readonly int LiveKeepAliveMs;
    internal readonly Func<int, bool> CanColorMode;
    internal readonly string LibraryFileName;

    internal KeyboardProfile(
        KeyboardModel model,
        string name,
        string shortName,
        string subtitle,
        string[] modes,
        int boardStaticModeId,
        int staticColorModeIndex,
        int ledCount,
        int liveFrameIntervalMs,
        int liveKeepAliveMs,
        Func<int, bool> canColorMode,
        string libraryFileName)
    {
        Model = model;
        Name = name;
        ShortName = shortName;
        Subtitle = subtitle;
        Modes = modes;
        BoardStaticModeId = boardStaticModeId;
        StaticColorModeIndex = staticColorModeIndex;
        LedCount = ledCount;
        FrameBytes = ledCount * 4;
        LiveFrameIntervalMs = liveFrameIntervalMs;
        LiveKeepAliveMs = liveKeepAliveMs;
        CanColorMode = canColorMode;
        LibraryFileName = libraryFileName;
    }

    internal static readonly KeyboardProfile Tannsen65X = new KeyboardProfile(
        KeyboardModel.Tannsen65X,
        "TANNSEN 65X",
        "65X",
        "TANNSEN 65X  ·  USB 有线",
        Keyboard65X.Modes,
        13,
        6,
        109,
        40,
        0,
        mode => mode >= 0 && mode < Keyboard65X.Modes.Length && mode != 2 && mode != 9 && mode != 12,
        "effects.xml");

    internal static readonly KeyboardProfile LeobogHi75C = new KeyboardProfile(
        KeyboardModel.LeobogHi75C,
        "LEOBOG Hi75C",
        "Hi75C",
        "LEOBOG Hi75C  ·  USB 有线",
        KeyboardHi75C.Modes,
        KeyboardHi75C.CustomStaticModeId,
        0,
        126,
        50,
        450,
        mode => mode >= 0 && mode < KeyboardHi75C.Modes.Length && KeyboardHi75C.ModeSupportsColor(mode),
        "effects.hi75c.xml");

    internal static KeyboardProfile For(KeyboardModel model)
    {
        return model == KeyboardModel.LeobogHi75C ? LeobogHi75C : Tannsen65X;
    }
}

internal interface IKeyboardDevice : IDisposable
{
    KeyboardProfile Profile { get; }
    Task<KeyboardState> ReadState();
    Task<KeyboardState> SetState(int? mode, byte brightness, byte? speed, Color? color);
    Task StartLive();
    Task WriteLiveFrame(byte[] colors);
    Task StopLive();
    Task<KeyboardState> ApplyStaticFrameState(byte[] rgba, byte brightness);
}

internal static class KeyboardFactory
{
    internal static IKeyboardDevice Open(KeyboardModel? preferred = null)
    {
        if (preferred == KeyboardModel.Tannsen65X)
        {
            var dev = Keyboard65X.TryOpen();
            if (dev != null) return dev;
        }
        else if (preferred == KeyboardModel.LeobogHi75C)
        {
            var dev = KeyboardHi75C.TryOpen();
            if (dev != null) return dev;
        }

        var k65 = Keyboard65X.TryOpen();
        if (k65 != null) return k65;

        var hi75 = KeyboardHi75C.TryOpen();
        if (hi75 != null) return hi75;

        throw new IOException("未找到受支持的键盘（TANNSEN 65X / LEOBOG Hi75C）。请用 USB 数据线连接并切到有线模式。");
    }

    internal static List<IKeyboardDevice> OpenAll()
    {
        var list = new List<IKeyboardDevice>();
        try
        {
            var k65 = Keyboard65X.TryOpen();
            if (k65 != null) list.Add(k65);
        }
        catch { }
        try
        {
            var hi75 = KeyboardHi75C.TryOpen();
            if (hi75 != null) list.Add(hi75);
        }
        catch { }
        if (list.Count == 0)
            throw new IOException("未找到受支持的键盘（TANNSEN 65X / LEOBOG Hi75C）。请用 USB 数据线连接并切到有线模式。");
        return list;
    }

    internal static List<KeyboardModel> DetectConnected()
    {
        var found = new List<KeyboardModel>();
        try
        {
            using (var k65 = Keyboard65X.TryOpen())
                if (k65 != null) found.Add(KeyboardModel.Tannsen65X);
        }
        catch { }
        try
        {
            using (var hi75 = KeyboardHi75C.TryOpen())
                if (hi75 != null) found.Add(KeyboardModel.LeobogHi75C);
        }
        catch { }
        return found;
    }

    internal static bool MatchesRawInputDevice(KeyboardModel model, string path)
    {
        return model == KeyboardModel.LeobogHi75C
            ? KeyboardHi75C.MatchesRawInputDevice(path)
            : Keyboard65X.MatchesRawInputDevice(path);
    }

    internal static string[] EnumerateHidInterfaces()
    {
        var hid = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");
        for (int attempt = 0; attempt < 3; attempt++)
        {
            int size;
            int result = CM_Get_Device_Interface_List_SizeW(out size, ref hid, null, 0);
            if (result != 0) throw new IOException("无法枚举 HID 设备，错误 " + result);
            var buffer = new char[size];
            result = CM_Get_Device_Interface_ListW(ref hid, null, buffer, size, 0);
            if (result == 0x1A) continue;
            if (result != 0) throw new IOException("无法获取 HID 设备列表，错误 " + result);
            return new string(buffer).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }
        throw new IOException("设备列表正在变化，请重试。");
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int CM_Get_Device_Interface_List_SizeW(out int size, ref Guid type, string device, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int CM_Get_Device_Interface_ListW(ref Guid type, string device, [Out] char[] buffer, int size, int flags);
}

internal sealed class KeyboardHi75C : IKeyboardDevice
{
    // Onboard modes mapped to Hi75C firmware effect IDs 1..17 (index = modeId - 1).
    internal static readonly string[] Modes =
    {
        "常亮", "呼吸", "随波逐流", "如影随形", "一触即发", "光谱循环",
        "繁星点点", "踏雪无痕", "彩泉涌动", "激光射线", "峰回路转", "波光粼粼",
        "潮起潮落", "斜风细雨", "百花争艳", "旋转风车", "汇聚流光"
    };

    internal const int CustomStaticModeId = 0x15;
    internal const int LedCount = 126;
    private const int ReportSize = 520;
    private const byte ReportId = 0x06;
    private const int HidSuccess = 0x110000;

    // Modes 6 (idx 5), 9 (idx 8), 14 (idx 13) have empty 0x8A palettes (rainbow-only).
    internal static bool ModeSupportsColor(int modeIndex)
    {
        return modeIndex >= 0 && modeIndex < Modes.Length && modeIndex != 5 && modeIndex != 8 && modeIndex != 13;
    }

    private readonly SafeFileHandle handle;
    private readonly object ioLock = new object();
    private byte[] savedLiveConfig;

    public KeyboardProfile Profile { get { return KeyboardProfile.LeobogHi75C; } }

    private KeyboardHi75C(SafeFileHandle handle)
    {
        this.handle = handle;
    }

    internal static KeyboardHi75C TryOpen()
    {
        string[] interfaces = KeyboardFactory.EnumerateHidInterfaces();
        foreach (string path in interfaces)
        {
            if (!IsHi75CPath(path)) continue;
            using (var probe = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (probe.IsInvalid) continue;
                IntPtr data;
                if (!HidD_GetPreparsedData(probe, out data)) continue;
                bool ok = false;
                try
                {
                    HidCaps caps;
                    if (HidP_GetCaps(data, out caps) == HidSuccess &&
                        caps.UsagePage == 0xFF00 && caps.Usage == 1 && caps.FeatureSize == ReportSize)
                    {
                        var report = new byte[ReportSize];
                        if (HidP_InitializeReportForID(2, ReportId, data, report, report.Length) == HidSuccess)
                            ok = true;
                    }
                }
                finally { HidD_FreePreparsedData(data); }
                if (!ok) continue;
            }

            var device = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (device.IsInvalid) continue;
            var candidate = new KeyboardHi75C(device);
            try
            {
                var config = candidate.ReadConfigRaw();
                if (HasValidSignature(config, 134)) return candidate;
                candidate.Dispose();
            }
            catch
            {
                candidate.Dispose();
            }
        }
        return null;
    }

    internal static bool IsHi75CPath(string path)
    {
        return path.StartsWith(@"\\?\hid#vid_258a&pid_010c&", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool MatchesRawInputDevice(string path)
    {
        return IsHi75CPath(path);
    }

    private static bool HasValidSignature(byte[] buffer, int sigOffset)
    {
        return buffer != null && buffer.Length >= sigOffset + 2 &&
            buffer[sigOffset] == 0x5A && buffer[sigOffset + 1] == 0xA5;
    }

    private byte[] ReadBlock(byte command, ushort length, int delayMs = 45)
    {
        lock (ioLock)
        {
            var req = new byte[ReportSize];
            req[0] = ReportId;
            req[1] = command;
            req[4] = 0x01;
            req[6] = (byte)(length & 0xFF);
            req[7] = (byte)(length >> 8);
            if (!HidD_SetFeature(handle, req, req.Length))
                throw new IOException("无法向 Hi75C 发送读取指令，Windows 错误 " + Marshal.GetLastWin32Error());
            Thread.Sleep(delayMs);
            var resp = new byte[ReportSize];
            resp[0] = ReportId;
            if (!HidD_GetFeature(handle, resp, resp.Length))
                throw new IOException("无法从 Hi75C 读取数据，Windows 错误 " + Marshal.GetLastWin32Error());
            return resp;
        }
    }

    private byte[] ReadConfigRaw()
    {
        var config = ReadBlock(0x84, 0x0080, 45);
        if (!HasValidSignature(config, 134))
            throw new IOException("Hi75C 配置校验失败（未检测到 5A A5 标志）。");
        return config;
    }

    private void WriteConfigRaw(byte[] config)
    {
        if (!HasValidSignature(config, 134))
            throw new IOException("拒绝写入无有效 5A A5 校验标志的 Hi75C 配置。");
        lock (ioLock)
        {
            var pkt = (byte[])config.Clone();
            pkt[0] = ReportId;
            pkt[1] = 0x04;
            pkt[2] = 0x00;
            pkt[3] = 0x00;
            pkt[4] = 0x01;
            pkt[5] = 0x00;
            pkt[6] = 0x80;
            pkt[7] = 0x00;
            if (!HidD_SetFeature(handle, pkt, pkt.Length))
                throw new IOException("无法写入 Hi75C 灯光配置，Windows 错误 " + Marshal.GetLastWin32Error());
            Thread.Sleep(140);
        }
    }

    private byte[] ReadPaletteRaw()
    {
        var palette = ReadBlock(0x8A, 0x0200, 45);
        if (!HasValidSignature(palette, 514))
            throw new IOException("Hi75C 调色板校验失败（未检测到 5A A5 标志）。");
        return palette;
    }

    private void WritePaletteRaw(byte[] palette)
    {
        if (!HasValidSignature(palette, 514))
            throw new IOException("拒绝写入无有效 5A A5 校验标志的 Hi75C 调色板。");
        lock (ioLock)
        {
            var pkt = (byte[])palette.Clone();
            pkt[0] = ReportId;
            pkt[1] = 0x0A;
            pkt[2] = 0x00;
            pkt[3] = 0x00;
            pkt[4] = 0x01;
            pkt[5] = 0x00;
            pkt[6] = 0x00;
            pkt[7] = 0x02;
            if (!HidD_SetFeature(handle, pkt, pkt.Length))
                throw new IOException("无法写入 Hi75C 调色板，Windows 错误 " + Marshal.GetLastWin32Error());
            Thread.Sleep(60);
        }
    }

    private KeyboardState ParseState(byte[] config, byte[] palette)
    {
        bool isCustom = config[17] == 0x01 || config[18] == CustomStaticModeId;
        int fwMode = config[18];
        int entryIndex = fwMode >= 1 && fwMode <= 22 ? fwMode - 1 : 0;
        int entryOffset = 66 + entryIndex * 2;
        byte speedRaw = config[entryOffset];
        byte brightColor = config[entryOffset + 1];
        int hwBright = Math.Min(4, (brightColor >> 4) & 0x0F);
        int colorIdx = brightColor & 0x0F;

        Color rgb = Color.FromArgb(0, 145, 255);
        if (!isCustom && fwMode >= 1 && fwMode <= Modes.Length && colorIdx < 7 && palette != null)
        {
            int pOff = 8 + fwMode * 21 + colorIdx * 3;
            if (pOff + 2 < palette.Length)
                rgb = Color.FromArgb(palette[pOff], palette[pOff + 1], palette[pOff + 2]);
        }

        byte uiSpeed = (byte)Math.Max(1, Math.Min(5, (speedRaw <= 4 ? speedRaw : 2) + 1));
        byte uiBright = (byte)Math.Round(hwBright * 255.0 / 4.0);
        int uiMode = isCustom ? CustomStaticModeId : (fwMode >= 1 && fwMode <= Modes.Length ? fwMode - 1 : -1);

        return new KeyboardState
        {
            Mode = uiMode,
            Brightness = uiBright,
            Speed = uiSpeed,
            Color = rgb,
            IsBoardStatic = isCustom,
            UsesPaletteColor = colorIdx < 7,
            RawState = config
        };
    }

    public Task<KeyboardState> ReadState()
    {
        return Task.Run(() =>
        {
            var config = ReadConfigRaw();
            var palette = ReadPaletteRaw();
            return ParseState(config, palette);
        });
    }

    public Task<KeyboardState> SetState(int? mode, byte brightness, byte? speed, Color? color)
    {
        return Task.Run(() =>
        {
            var config = ReadConfigRaw();
            var palette = ReadPaletteRaw();

            bool targetStatic = mode.HasValue ? mode.Value == CustomStaticModeId : (config[17] == 0x01 || config[18] == CustomStaticModeId);
            int targetFwMode = targetStatic
                ? CustomStaticModeId
                : (mode.HasValue && mode.Value >= 0 && mode.Value < Modes.Length ? mode.Value + 1 : config[18]);
            if (targetFwMode < 1 || targetFwMode > 22) targetFwMode = 1;

            int hwBright = Math.Max(0, Math.Min(4, (int)Math.Round(brightness * 4.0 / 255.0)));
            int entryOffset = 66 + (targetFwMode - 1) * 2;
            byte existingSpeed = config[entryOffset];
            int existingColorIdx = config[entryOffset + 1] & 0x0F;

            if (targetStatic)
            {
                config[17] = 0x01;
                config[18] = CustomStaticModeId;
                // Keep mode 1 brightness/color nibble alive so board indicators stay active.
                config[67] = (byte)((Math.Max(1, hwBright) << 4) | 0x07);
                config[entryOffset + 1] = (byte)((hwBright << 4) | 0x07);
            }
            else
            {
                config[17] = 0x00;
                config[18] = (byte)targetFwMode;
                if (speed.HasValue)
                    config[entryOffset] = (byte)Math.Max(0, Math.Min(4, speed.Value - 1));
                else if (existingSpeed > 4)
                    config[entryOffset] = 2;

                int colorIdx = existingColorIdx;
                if (color.HasValue && targetFwMode >= 1 && targetFwMode <= Modes.Length && ModeSupportsColor(targetFwMode - 1))
                {
                    colorIdx = 0;
                    int pOff = 8 + targetFwMode * 21;
                    palette[pOff] = color.Value.R;
                    palette[pOff + 1] = color.Value.G;
                    palette[pOff + 2] = color.Value.B;
                    WritePaletteRaw(palette);
                    // Trigger 0x84 handshake before 0x04 commit as required by Sinowealth MCU.
                    ReadConfigRaw();
                }
                else if (!ModeSupportsColor(targetFwMode - 1))
                {
                    colorIdx = 7;
                }
                config[entryOffset + 1] = (byte)((hwBright << 4) | (colorIdx & 0x0F));
            }

            WriteConfigRaw(config);
            var actual = ReadConfigRaw();
            if (actual[17] != config[17] || actual[18] != config[18])
                throw new IOException("Hi75C 返回的灯光设置与写入值不同，请重新读取。");
            var actualPalette = ReadPaletteRaw();
            return ParseState(actual, actualPalette);
        });
    }

    public Task StartLive()
    {
        return Task.Run(() =>
        {
            var current = ReadConfigRaw();
            savedLiveConfig = (byte[])current.Clone();
            if (current[17] != 0x01 || current[18] != CustomStaticModeId)
            {
                var liveConfig = (byte[])current.Clone();
                liveConfig[17] = 0x01;
                liveConfig[18] = CustomStaticModeId;
                liveConfig[67] = 0x47;
                liveConfig[66 + (CustomStaticModeId - 1) * 2 + 1] = 0x47;
                WriteConfigRaw(liveConfig);
            }
        });
    }

    public Task WriteLiveFrame(byte[] colors)
    {
        if (colors == null || colors.Length < LedCount * 4)
            throw new ArgumentException("Hi75C 灯光帧长度错误。");
        return Task.Run(() =>
        {
            var pkt = new byte[ReportSize];
            pkt[0] = ReportId;
            pkt[1] = 0x08;
            pkt[2] = 0x00;
            pkt[3] = 0x00;
            pkt[4] = 0x01;
            pkt[5] = 0x00;
            pkt[6] = 0x7A;
            pkt[7] = 0x01;
            for (int i = 0; i < LedCount; i++)
            {
                pkt[8 + i * 3] = colors[i * 4];
                pkt[8 + i * 3 + 1] = colors[i * 4 + 1];
                pkt[8 + i * 3 + 2] = colors[i * 4 + 2];
            }
            lock (ioLock)
            {
                if (!HidD_SetFeature(handle, pkt, pkt.Length))
                    throw new IOException("无法发送 Hi75C 实时灯光帧，Windows 错误 " + Marshal.GetLastWin32Error());
            }
        });
    }

    public Task StopLive()
    {
        return Task.Run(() =>
        {
            var restore = savedLiveConfig;
            savedLiveConfig = null;
            if (restore != null)
            {
                try { WriteConfigRaw(restore); }
                catch { }
            }
        });
    }

    public Task<KeyboardState> ApplyStaticFrameState(byte[] rgba, byte brightness)
    {
        if (rgba == null || rgba.Length < LedCount * 4)
            throw new ArgumentException("Hi75C 灯光帧长度错误。");
        return Task.Run(() =>
        {
            var staticBuf = ReadBlock(0x86, 0x0180, 50);
            var pkt = new byte[ReportSize];
            pkt[0] = ReportId;
            pkt[1] = 0x06;
            pkt[2] = 0x00;
            pkt[3] = 0x00;
            pkt[4] = 0x01;
            pkt[5] = 0x00;
            pkt[6] = 0x80;
            pkt[7] = 0x01;
            // Preserve trailer bytes (e.g., byte 386 = 0xFF)
            Buffer.BlockCopy(staticBuf, 8 + LedCount * 3, pkt, 8 + LedCount * 3, 6);
            for (int i = 0; i < LedCount; i++)
            {
                pkt[8 + i] = rgba[i * 4];
                pkt[8 + LedCount + i] = rgba[i * 4 + 1];
                pkt[8 + LedCount * 2 + i] = rgba[i * 4 + 2];
            }
            lock (ioLock)
            {
                if (!HidD_SetFeature(handle, pkt, pkt.Length))
                    throw new IOException("无法写入 Hi75C 板载自定义静态画面，Windows 错误 " + Marshal.GetLastWin32Error());
                Thread.Sleep(120);
            }
            return SetState(CustomStaticModeId, brightness, null, null).GetAwaiter().GetResult();
        });
    }

    public void Dispose()
    {
        handle.Dispose();
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct HidCaps
    {
        [FieldOffset(0)] public ushort Usage;
        [FieldOffset(2)] public ushort UsagePage;
        [FieldOffset(4)] public ushort InputSize;
        [FieldOffset(6)] public ushort OutputSize;
        [FieldOffset(8)] public ushort FeatureSize;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);
    [DllImport("hid.dll")]
    private static extern void HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr data, out HidCaps caps);
    [DllImport("hid.dll")]
    private static extern int HidP_InitializeReportForID(int type, byte id, IntPtr data, [Out] byte[] report, int length);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetFeature(SafeFileHandle handle, byte[] buffer, int length);
    [DllImport("hid.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] buffer, int length);
}
