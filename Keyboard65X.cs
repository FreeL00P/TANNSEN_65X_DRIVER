using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

internal sealed class Keyboard65X : IKeyboardDevice
{
    internal static readonly string[] Modes = { "波浪", "波光", "光谱", "海浪", "单点", "呼吸", "静态", "扩散", "梅花", "百花", "一字放射", "蛇形跑马灯", "汇聚" };
    private const int ReportSize = 65;
    private const int HidSuccess = 0x110000;
    private readonly FileStream stream;
    private readonly SafeFileHandle handle;
    private readonly byte reportId;

    public KeyboardProfile Profile { get { return KeyboardProfile.Tannsen65X; } }

    private Keyboard65X(SafeFileHandle handle, byte reportId)
    {
        this.handle = handle;
        this.reportId = reportId;
        stream = new FileStream(handle, FileAccess.ReadWrite, 1, true);
    }

    internal static Keyboard65X Open()
    {
        var device = TryOpen();
        if (device == null) throw new IOException("未找到 TANNSEN 65X 的配置接口。请用 USB 数据线连接并切到有线模式。");
        return device;
    }

    internal static Keyboard65X TryOpen()
    {
        string[] interfaces = KeyboardFactory.EnumerateHidInterfaces();

        string selectedPath = null;
        byte selectedId = 0;
        foreach (string path in interfaces)
        {
            if (!Is65XId(path)) continue;
            using (var candidate = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (!MatchesProduct(candidate)) continue;

                IntPtr data;
                if (!HidD_GetPreparsedData(candidate, out data)) continue;
                try
                {
                    HidCaps caps;
                    if (HidP_GetCaps(data, out caps) != HidSuccess || caps.UsagePage != 0xFF00 ||
                        caps.Usage != 1 || caps.InputSize != ReportSize || caps.OutputSize != ReportSize)
                        continue;
                    var report = new byte[ReportSize];
                    for (int id = 0; id <= byte.MaxValue; id++)
                    {
                        if (HidP_InitializeReportForID(0, (byte)id, data, report, report.Length) != HidSuccess ||
                            HidP_InitializeReportForID(1, (byte)id, data, report, report.Length) != HidSuccess)
                            continue;
                        if (selectedPath != null) throw new IOException("检测到多个匹配接口，请只连接一把 65X 键盘。");
                        selectedPath = path;
                        selectedId = (byte)id;
                    }
                }
                finally { HidD_FreePreparsedData(data); }
            }
        }
        if (selectedPath == null) return null;
        var device = CreateFileW(selectedPath, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (device.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            device.Dispose();
            throw new IOException("无法连接键盘。请关闭其他键盘配置软件后重试。Windows 错误 " + error);
        }
        try { return new Keyboard65X(device, selectedId); }
        catch { device.Dispose(); throw; }
    }

    private static bool Is65XId(string path)
    {
        return path.StartsWith(@"\\?\hid#vid_5566&pid_000a&", StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesProduct(SafeFileHandle handle)
    {
        if (handle.IsInvalid) return false;
        var product = new StringBuilder(128);
        return HidD_GetProductString(handle, product, product.Capacity * 2) &&
            MatchesProductName(product.ToString());
    }

    private static bool MatchesProductName(string name)
    {
        return Regex.IsMatch(name, @"(^|[^A-Z0-9])65X([^A-Z0-9]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    internal static bool MatchesRawInputDevice(string path)
    {
        if (!Is65XId(path)) return false;
        using (var handle = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            if (MatchesProduct(handle)) return true;

        // The system can hold keyboard collections exclusively. Read the USB parent's product property instead.
        int first = path.IndexOf('#'), second = path.IndexOf('#', first + 1);
        if (second < 0) return false;
        int third = path.IndexOf('#', second + 1);
        if (third < 0) return false;
        string instance = path.Substring(4, third - 4).Replace('#', '\\');
        uint devnode;
        if (CM_Locate_DevNodeW(out devnode, instance, 0) != 0) return false;
        for (int depth = 0; depth < 3; depth++)
        {
            var id = new StringBuilder(256);
            if (CM_Get_Device_IDW(devnode, id, id.Capacity, 0) == 0 &&
                id.ToString().StartsWith(@"USB\VID_5566&PID_000A\", StringComparison.OrdinalIgnoreCase))
            {
                var key = new DevicePropertyKey { Format = new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), Id = 4 };
                var buffer = new byte[512];
                uint size = (uint)buffer.Length, type;
                return CM_Get_DevNode_PropertyW(devnode, ref key, out type, buffer, ref size, 0) == 0 &&
                    type == 0x12 && size <= buffer.Length && MatchesProductName(Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0'));
            }
            uint parent;
            if (CM_Get_Parent(out parent, devnode, 0) != 0) return false;
            devnode = parent;
        }
        return false;
    }

    private async Task CompleteIo(Task io, int timeout)
    {
        using (var timer = new CancellationTokenSource())
        {
            if (await Task.WhenAny(io, Task.Delay(timeout, timer.Token)).ConfigureAwait(false) != io)
            {
                CancelIoEx(handle, IntPtr.Zero);
                try { await io.ConfigureAwait(false); }
                catch (IOException) { }
                catch (OperationCanceledException) { }
                throw new TimeoutException("键盘响应超时。请重新插拔数据线后重试。");
            }
            timer.Cancel();
            await io.ConfigureAwait(false);
        }
    }

    private async Task<byte[]> Exchange(byte command, byte[] report = null)
    {
        if (report == null) report = new byte[ReportSize];
        report[0] = reportId;
        report[1] = 0x55;
        report[2] = command;
        if (command == 5 || command == 6) report[5] = 32;
        await CompleteIo(stream.WriteAsync(report, 0, report.Length), 1500).ConfigureAwait(false);
        var response = new byte[ReportSize];
        var deadline = Stopwatch.StartNew();
        while (deadline.ElapsedMilliseconds < 1500)
        {
            var read = stream.ReadAsync(response, 0, response.Length);
            await CompleteIo(read, Math.Max(1, 1500 - (int)deadline.ElapsedMilliseconds)).ConfigureAwait(false);
            if (read.Result == response.Length && response[0] == reportId && response[1] == 0xAA && response[2] == command)
                return response;
        }
        throw new IOException("键盘未确认灯光指令。");
    }

    private async Task<byte[]> Configure(Action<byte[]> edit)
    {
        await Exchange(1).ConfigureAwait(false);
        byte[] current = null;
        ExceptionDispatchInfo failure = null;
        try
        {
            current = await Exchange(5).ConfigureAwait(false);
            if (current[5] != 32) throw new IOException("键盘灯光配置的长度异常。");
            if (edit != null)
            {
                edit(current);
                await Exchange(6, current).ConfigureAwait(false);
            }
        }
        catch (Exception error)
        {
            failure = ExceptionDispatchInfo.Capture(error);
        }
        if (failure != null)
        {
            try { await Exchange(2).ConfigureAwait(false); } catch { }
            failure.Throw();
        }
        await Exchange(2).ConfigureAwait(false);
        return current;
    }

    internal Task<byte[]> Read() { return Configure(null); }

    public Task StartLive() { return SetLive(true); }
    public Task StopLive() { return SetLive(false); }

    private async Task SetLive(bool enabled)
    {
        var packet = new byte[ReportSize];
        packet[3] = enabled ? (byte)1 : (byte)0;
        await Exchange(0xDC, packet).ConfigureAwait(false);
    }

    public async Task WriteLiveFrame(byte[] colors)
    {
        if (colors.Length != 436) throw new ArgumentException("65X 灯光帧长度错误。");
        await WriteColorTable(0xDD, colors, 6).ConfigureAwait(false);
    }

    internal async Task<byte[]> ApplyStaticFrame(byte[] rgba, byte brightness)
    {
        if (rgba.Length != 436) throw new ArgumentException("65X 灯光帧长度错误。");
        var rgb = new byte[384];
        for (int index = 0; index < 109; index++)
            Buffer.BlockCopy(rgba, index * 4, rgb, index * 3, 3);
        await WriteColorTable(0x0B, rgb, 10).ConfigureAwait(false);
        return await Set(13, brightness, null, null).ConfigureAwait(false);
    }

    private static KeyboardState ToState(byte[] raw)
    {
        return new KeyboardState
        {
            Mode = raw[11],
            Brightness = raw[12],
            Speed = (byte)Math.Min(5, Math.Max(1, 6 - raw[13])),
            Color = Color.FromArgb(raw[17], raw[18], raw[19]),
            IsBoardStatic = raw[11] == 13,
            UsesPaletteColor = true,
            RawState = raw
        };
    }

    public async Task<KeyboardState> ReadState() { return ToState(await Read().ConfigureAwait(false)); }

    public async Task<KeyboardState> SetState(int? mode, byte brightness, byte? speed, Color? color)
    {
        byte? byteMode = mode.HasValue ? (byte?)mode.Value : null;
        return ToState(await Set(byteMode, brightness, speed, color).ConfigureAwait(false));
    }

    public async Task<KeyboardState> ApplyStaticFrameState(byte[] rgba, byte brightness)
    {
        return ToState(await ApplyStaticFrame(rgba, brightness).ConfigureAwait(false));
    }

    private async Task WriteColorTable(byte command, byte[] colors, int delay)
    {
        await Exchange(1).ConfigureAwait(false);
        try
        {
            for (int offset = 0; offset < colors.Length; offset += 56)
            {
                var packet = new byte[ReportSize];
                int length = Math.Min(56, colors.Length - offset);
                packet[3] = 2;
                packet[5] = (byte)length;
                packet[6] = (byte)(offset & 255);
                packet[7] = (byte)(offset >> 8);
                Buffer.BlockCopy(colors, offset, packet, 9, length);
                await Exchange(command, packet).ConfigureAwait(false);
                await Task.Delay(delay).ConfigureAwait(false);
            }
        }
        finally { Exchange(2).GetAwaiter().GetResult(); }
    }

#if DIAGNOSTICS
    internal void VerifyLive()
    {
        var saved = Read().GetAwaiter().GetResult();
        var colors = new byte[436];
        for (int i = 0; i < 109; i++)
        {
            colors[4 * i] = 28;
            colors[4 * i + 1] = 28;
            colors[4 * i + 2] = 28;
            colors[4 * i + 3] = 255;
        }
        var watch = Stopwatch.StartNew();
        try
        {
            StartLive().GetAwaiter().GetResult();
            WriteLiveFrame(colors).GetAwaiter().GetResult();
            Console.WriteLine("RAM frame acknowledged after {0}ms", watch.ElapsedMilliseconds);
        }
        finally { StopLive().GetAwaiter().GetResult(); }
        var restored = Read().GetAwaiter().GetResult();
        if (!saved.Skip(9).Take(32).SequenceEqual(restored.Skip(9).Take(32)))
        {
            for (int i = 9; i < 41; i++)
                if (saved[i] != restored[i]) Console.WriteLine("After live [{0}] {1:X2} -> {2:X2}", i, saved[i], restored[i]);
            Configure(data => Buffer.BlockCopy(saved, 9, data, 9, 32)).GetAwaiter().GetResult();
            restored = Read().GetAwaiter().GetResult();
            if (!saved.Skip(9).Take(32).SequenceEqual(restored.Skip(9).Take(32)))
                throw new IOException("Restoring the saved configuration failed.");
        }
        Console.WriteLine("Saved configuration unchanged after leaving live mode.");
    }

    internal async Task VerifyLighting()
    {
        var before = await Read().ConfigureAwait(false);
        byte testLevel = (byte)(before[12] == 255 ? 240 : 255);
        try
        {
            var changed = await Set(2, testLevel, null, Color.FromArgb(25, 121, 190)).ConfigureAwait(false);
            Console.WriteLine("Verified mode {0}, brightness {1}, RGB {2:X2}{3:X2}{4:X2}", changed[11], changed[12], changed[17], changed[18], changed[19]);
            changed = await Set(4, testLevel, 4, null).ConfigureAwait(false);
            Console.WriteLine("Verified mode {0} and speed {1}", changed[11], 6 - changed[13]);
            changed = await Set(13, testLevel, null, null).ConfigureAwait(false);
            Console.WriteLine("Verified onboard custom static mode {0}. Existing color table left untouched.", changed[11]);
        }
        finally
        {
            Configure(data => Buffer.BlockCopy(before, 9, data, 9, 32)).GetAwaiter().GetResult();
            var restored = Read().GetAwaiter().GetResult();
            if (!before.Skip(9).Take(32).SequenceEqual(restored.Skip(9).Take(32)))
                throw new IOException("Restoring original configuration failed");
            Console.WriteLine("Original configuration restored and verified");
        }
    }
#endif

    internal async Task<byte[]> Set(byte? mode, byte brightness, byte? speed, Color? color)
    {
        if (mode.HasValue && mode.Value > Modes.Length || speed.HasValue && (speed.Value < 1 || speed.Value > 5))
            throw new ArgumentOutOfRangeException("灯光参数");
        byte[] expected = await Configure(data =>
        {
            data[9] = 1;
            data[10] = 0;
            if (mode.HasValue) data[11] = mode.Value;
            data[12] = brightness;
            if (speed.HasValue) data[13] = (byte)(6 - speed.Value);
            if (color.HasValue)
            {
                data[15] = 0;
                data[17] = color.Value.R;
                data[18] = color.Value.G;
                data[19] = color.Value.B;
            }
        }).ConfigureAwait(false);

        var actual = await Read().ConfigureAwait(false);
        var fields = new[] { 11, 12, 13, 17, 18, 19 };
        if (fields.Any(index => actual[index] != expected[index]))
            throw new IOException("键盘返回的灯光设置与写入值不同。请重新读取当前设置。");
        return actual;
    }

    public void Dispose() { stream.Dispose(); }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    private struct HidCaps
    {
        [FieldOffset(0)] public ushort Usage;
        [FieldOffset(2)] public ushort UsagePage;
        [FieldOffset(4)] public ushort InputSize;
        [FieldOffset(6)] public ushort OutputSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevicePropertyKey { public Guid Format; public uint Id; }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint devnode, string instance, uint flags);
    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(out uint parent, uint devnode, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_IDW(uint devnode, StringBuilder id, int length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_PropertyW(uint devnode, ref DevicePropertyKey key, out uint type,
        [Out] byte[] buffer, ref uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int CM_Get_Device_Interface_List_SizeW(out int size, ref Guid type, string device, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int CM_Get_Device_Interface_ListW(ref Guid type, string device, [Out] char[] buffer, int size, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll")]
    private static extern bool CancelIoEx(SafeFileHandle handle, IntPtr overlapped);
    [DllImport("hid.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetProductString(SafeFileHandle handle, StringBuilder value, int length);
    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);
    [DllImport("hid.dll")]
    private static extern void HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr data, out HidCaps caps);
    [DllImport("hid.dll")]
    private static extern int HidP_InitializeReportForID(int type, byte id, IntPtr data, [Out] byte[] report, int length);
}

internal sealed class LightingWindow : Form
{
    private sealed class EffectOption
    {
        internal readonly int Id;
        private readonly string name;
        internal EffectOption(int id, string name) { Id = id; this.name = name; }
        public override string ToString() { return name; }
    }

    private readonly ComboBox categories = new ComboBox();
    private readonly ComboBox modes = new ComboBox();
    private readonly TrackBar brightness = new TrackBar();
    private readonly TrackBar speed = new TrackBar();
    private readonly TrackBar trailLength = new TrackBar();
    private readonly Label trailValue = new Label();
    private readonly Control trailRow;
    private readonly RowStyle trailRowStyle;
    private readonly KeyboardInput keyInput = new KeyboardInput();
    private readonly TrackBar audioSensitivity = new TrackBar();
    private readonly Label audioSensitivityValue = new Label();
    private readonly Control speedRow;
    private readonly Control sensitivityRow;
    private readonly Label brightnessValue = new Label();
    private readonly Label status = new Label();
    private readonly Label colorInfo = new Label();
    private readonly Label deviceSubtitle = new Label();
    private readonly ComboBox deviceSelector = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 196, AccessibleName = "当前设备" };
    private readonly Button dualLayoutButton = new Button { Text = "摆放与互动", AutoSize = true, Anchor = AnchorStyles.Right };
    private readonly FlowLayoutPanel palette = new FlowLayoutPanel();
    private KeyboardProfile activeProfile = KeyboardProfile.Tannsen65X;
    private bool dualMode, switchingDevice, editingDualLayout;
    private readonly string dualLayoutPath;
    private DualLayoutSettings dualLayout;
    private List<KeyboardModel> connectedModels = new List<KeyboardModel>();
    private readonly KeyboardPreview preview = new KeyboardPreview { Brightness = 0 };
    private readonly LivePreviewOutput output;
    private readonly Button apply = new Button();
    private readonly Button read = new Button();
    private readonly Button off = new Button();
    private readonly Button editor = new Button();
    private readonly Button musicSettingsButton = new Button { Text = "音乐自动切换", AutoSize = true, Anchor = AnchorStyles.Right };
    private readonly Button aiSettingsButton = new Button { Text = "AI 状态灯", AutoSize = true, Anchor = AnchorStyles.Right };
    private readonly System.Windows.Forms.Timer audioPoll = new System.Windows.Forms.Timer { Interval = 25 };
    private readonly System.Windows.Forms.Timer appAudioPoll = new System.Windows.Forms.Timer { Interval = 100 };
    private readonly System.Windows.Forms.Timer aiPoll = new System.Windows.Forms.Timer { Interval = 125 };
    private AiActivity aiActivity;
    private AiSignalPipe aiPipe;
    private AiTypingMonitor aiTyping;
    private readonly System.Windows.Forms.Timer aiClientPoll = new System.Windows.Forms.Timer { Interval = 1250 };
    private readonly AiClientPresence aiClientPresence = new AiClientPresence();
    private bool aiClientsPresent, checkingAiClients, manualAi, editingAiSettings, switchingAi;
    private CodexTurnMonitor codexTurns;
    private bool detectCodexTurns = true, pollingCodexTurns;
    private DateTime nextCodexPoll;
    private bool aiMode, detectAiTyping, resumeAiDraft, restoreAfterAi;
    private AiPhase aiPhase;
    private string aiClient;
    private readonly string aiProfilePath;
    private AiLightProfile aiProfile;
    private AiStateStyle aiEditorStyle;
    private AiPhase aiEditorPhase;
    private bool ShowingAiLighting { get { return aiEditorStyle != null || aiMode && !autoMusicActive; } }
    private DateTime aiRetryAfter;
    private string aiOutputError;
    private readonly Stopwatch musicSilence = new Stopwatch();
    private readonly string musicSettingsPath;
    private MusicSwitchSettings musicSettings;
    private bool autoMusicActive, autoMusicPending, editingMusicSettings, autoMusicPaused, autoMusicMuted;
    private Color? autoMusicAccent;
    private MusicPreviewDraft musicReturnDraft;
    private sealed class MusicPreviewDraft
    {
        internal int Effect, Brightness, Speed, Trail;
        internal EffectCategory Category;
        internal Color Color;
        internal Color? Accent;
        internal bool ColorChanged, SpeedChanged, WasPlaying;
    }
    private float lastAudioPeak, previousAudioLevel;
    private SystemAudioLevel audio;
    private Color? creativeAccent;
    private Color color;
    private bool ready, busy, colorChanged, speedChanged, closingPreview;
    private bool loadingChoices;
    private int currentMode;
    private static readonly int BoardStaticIndex = KeyboardPreview.Heart + KeyboardPreview.CreativeNames.Length;
    private int SelectedEffect { get { var choice = modes.SelectedItem as EffectOption; return choice == null ? -1 : choice.Id; } }
    private int MusicEffectId
    {
        get
        {
            int id = FindEffect(musicSettings.MusicEffect);
            return KeyboardPreview.UsesAudio(id) ? id : KeyboardPreview.MusicWings;
        }
    }
    private bool CreativeSelected { get { return KeyboardPreview.IsCreative(SelectedEffect); } }
    private bool SoftwareSelected { get { return CreativeSelected || SelectedCustom != null; } }
    private CustomEffect SelectedCustom { get { return SelectedEffect > BoardStaticIndex && SelectedEffect < KeyboardPreview.BoardModeBase ? library.Effects[SelectedEffect - BoardStaticIndex - 1] : null; } }
    private readonly string customStoragePath;
    private string libraryPath;
    private EffectLibrary library;
    private string libraryError;
    private static readonly string[] ColorNames = { "红", "橙", "黄", "绿", "青", "蓝", "紫", "白" };
    private static readonly Color[] Colors =
    {
        Color.FromArgb(255, 42, 73), Color.FromArgb(255, 118, 38), Color.FromArgb(255, 213, 63),
        Color.FromArgb(74, 235, 105), Color.FromArgb(46, 235, 221), Color.FromArgb(0, 145, 255),
        Color.FromArgb(162, 102, 255), Color.White
    };

    internal LightingWindow(string storagePath = null)
    {
        customStoragePath = storagePath;
        libraryPath = storagePath ?? EffectLibrary.DefaultPath;
        string sharedBase = storagePath ?? EffectLibrary.DefaultPath;
        aiProfilePath = Path.ChangeExtension(sharedBase, ".ai.xml");
        string aiProfileError = null;
        try { aiProfile = AiLightProfile.Load(aiProfilePath); }
        catch (Exception error) { aiProfile = AiLightProfile.Defaults.Copy(); aiProfileError = error.Message; }
        detectAiTyping = aiProfile.DetectTyping;
        detectCodexTurns = aiProfile.DetectCodexTurns;
        try { library = EffectLibrary.Load(libraryPath); }
        catch (Exception error) { library = new EffectLibrary(); libraryError = error.Message; }
        musicSettingsPath = Path.ChangeExtension(sharedBase, ".music.xml");
        string musicSettingsError = null;
        try { musicSettings = MusicSwitchSettings.Load(musicSettingsPath); }
        catch (Exception error) { musicSettings = new MusicSwitchSettings(); musicSettingsError = error.Message; }
        dualLayoutPath = Path.ChangeExtension(sharedBase, ".dual.xml");
        try { dualLayout = DualLayoutSettings.Load(dualLayoutPath); }
        catch { dualLayout = new DualLayoutSettings(); }
        preview.SetDualLayout(dualLayout);
        Text = "键盘灯光";
        output = new LivePreviewOutput(preview);
        output.Failed += error =>
        {
            if (ShowingAiLighting)
            {
                aiOutputError = error.Message;
                aiRetryAfter = DateTime.UtcNow.AddSeconds(2);
                status.Text = AiStatusText();
            }
            else status.Text = "无法更新实体键盘灯光：" + error.Message;
        };
        audioPoll.Tick += delegate { SampleAudio(false); };
        appAudioPoll.Tick += async delegate { await PollMusicApps(); };
        aiPoll.Tick += async delegate { RefreshAiStatus(); await PollCodexTurns(); };
        aiClientPoll.Tick += async delegate { await PollAiClients(); };
        aiSettingsButton.Click += async delegate { await ConfigureAi(); };
        musicSettingsButton.Click += async delegate { await ConfigureMusicSwitch(); };
        dualLayoutButton.Click += delegate { ConfigureDualLayout(); };
        deviceSelector.SelectedIndexChanged += async delegate { await DeviceSelectionChanged(); };
        Font = new Font("Microsoft YaHei UI", 10);
        LightingTheme.Window(this);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(865, 668);
        MinimumSize = new Size(760, 695);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 18, 24, 16), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 198));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 61));
        Controls.Add(layout);
        var heading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Margin = new Padding(0) };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var deviceTitle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
        deviceTitle.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        deviceTitle.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        deviceTitle.Controls.Add(new Label { Text = "键盘灯光", Font = new Font(Font.FontFamily, 23, FontStyle.Bold), AutoSize = true, Margin = new Padding(0) }, 0, 0);
        var deviceLine = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
        deviceSubtitle.Text = "正在检测 USB 键盘…";
        deviceSubtitle.AutoSize = true;
        deviceSubtitle.ForeColor = LightingTheme.Muted;
        deviceSubtitle.Margin = new Padding(1, 5, 10, 0);
        deviceSelector.Margin = new Padding(0, 1, 0, 0);
        deviceSelector.Visible = false;
        deviceLine.Controls.Add(deviceSubtitle);
        deviceLine.Controls.Add(deviceSelector);
        deviceTitle.Controls.Add(deviceLine, 0, 1);
        heading.Controls.Add(deviceTitle, 0, 0);
        foreach (var shortcut in new[] { dualLayoutButton, musicSettingsButton, aiSettingsButton })
        {
            LightingTheme.Button(shortcut);
            shortcut.Padding = new Padding(10, 3, 10, 3);
            shortcut.MinimumSize = new Size(106, 34);
        }
        heading.Controls.Add(dualLayoutButton, 1, 0);
        heading.Controls.Add(musicSettingsButton, 2, 0);
        heading.Controls.Add(aiSettingsButton, 3, 0);
        layout.Controls.Add(heading, 0, 0);
        preview.Dock = DockStyle.Fill;
        preview.Margin = new Padding(0, 0, 0, 14);
        preview.BoardKeyClicked += TriggerLightingKey;
        layout.Controls.Add(preview, 0, 1);
        var controls = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
        controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        var settingsCard = new LightingCard { Margin = new Padding(0, 0, 7, 0) };
        var colorCard = new LightingCard { Margin = new Padding(7, 0, 0, 0) };
        controls.Controls.Add(settingsCard, 0, 0);
        controls.Controls.Add(colorCard, 1, 0);
        layout.Controls.Add(controls, 0, 2);
        var parameterGrid = new TableLayoutPanel { BackColor = Color.White, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
        foreach (int height in new[] { 31, 44, 43, 43 }) parameterGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        trailRowStyle = new RowStyle(SizeType.Absolute, 0);
        parameterGrid.RowStyles.Add(trailRowStyle);
        parameterGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        parameterGrid.Controls.Add(new Label { Text = "灯效参数", AutoSize = true, Font = new Font(Font.FontFamily, 12, FontStyle.Bold) }, 0, 0);
        settingsCard.Controls.Add(parameterGrid);
        var colorGrid = new TableLayoutPanel { BackColor = Color.White, Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        colorGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
        colorGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 120));
        colorGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        colorGrid.Controls.Add(new Label { Text = "灯光颜色", AutoSize = true, Font = new Font(Font.FontFamily, 12, FontStyle.Bold) }, 0, 0);
        colorCard.Controls.Add(colorGrid);
        modes.DropDownStyle = ComboBoxStyle.DropDownList;
        modes.MaxDropDownItems = 20;
        modes.AccessibleName = "灯效";
        categories.DropDownStyle = ComboBoxStyle.DropDownList;
        categories.AccessibleName = "灯效分类";
        categories.Items.AddRange(new object[] { "全部灯效", "板载灯效", "波纹光带", "追逐扫描",
            "图案节日", "自然星空", "布局专属", "音乐律动", "按键互动", "我的灯效" });
        var effectControls = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 5) };
        effectControls.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        effectControls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        effectControls.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
        effectControls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        categories.Anchor = modes.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        effectControls.Controls.Add(new Label { Text = "灯效", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        effectControls.Controls.Add(categories, 1, 0);
        effectControls.Controls.Add(modes, 2, 0);
        parameterGrid.Controls.Add(effectControls, 0, 1);
        brightness.Maximum = 255;
        brightness.AccessibleName = "亮度";
        brightness.TickStyle = TickStyle.None;
        brightness.ValueChanged += delegate { brightnessValue.Text = Math.Round(brightness.Value * 100.0 / 255) + "%"; PreviewDraft(); };
        parameterGrid.Controls.Add(Row("亮度", brightness, brightnessValue), 0, 2);
        speed.Minimum = 1;
        speed.Maximum = 5;
        speed.AccessibleName = "速度";
        speed.TickStyle = TickStyle.None;
        var speedValue = new Label { Text = speed.Value + " / 5" };
        speed.ValueChanged += delegate { speedValue.Text = speed.Value + " / 5"; if (!busy) speedChanged = true; PreviewDraft(); };
        audioSensitivity.Maximum = 100;
        audioSensitivity.Value = 50;
        audioSensitivity.TickStyle = TickStyle.None;
        audioSensitivity.AccessibleName = "音乐灵敏度";
        audioSensitivityValue.Text = "50%";
        audioSensitivity.ValueChanged += delegate
        {
            audioSensitivityValue.Text = audioSensitivity.Value + "%";
            if (autoMusicActive) SetAudioLevel(lastAudioPeak, true);
            else SampleAudio(true);
        };
        var adjustments = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        speedRow = Row("速度", speed, speedValue);
        sensitivityRow = Row("灵敏度", audioSensitivity, audioSensitivityValue);
        adjustments.Controls.Add(speedRow);
        adjustments.Controls.Add(sensitivityRow);
        parameterGrid.Controls.Add(adjustments, 0, 3);
        trailLength.Minimum = 100;
        trailLength.Maximum = 1800;
        trailLength.SmallChange = 50;
        trailLength.LargeChange = 200;
        trailLength.Value = 700;
        trailLength.TickStyle = TickStyle.None;
        trailLength.AccessibleName = "拖尾时长";
        trailValue.Text = FormatTrail(trailLength.Value);
        trailLength.ValueChanged += delegate
        {
            trailValue.Text = FormatTrail(trailLength.Value);
            PreviewDraft();
        };
        trailRow = Row("拖尾", trailLength, trailValue);
        parameterGrid.Controls.Add(trailRow, 0, 4);
        palette.Dock = DockStyle.Fill;
        palette.WrapContents = true;
        palette.Margin = new Padding(0);
        for (int i = 0; i < Colors.Length; i++)
        {
            Color swatch = Colors[i];
            var button = new Button
            {
                Text = ColorNames[i], BackColor = swatch, ForeColor = i == 5 || i == 6 ? Color.White : Color.FromArgb(20, 29, 30),
                FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Size = new Size(48, 32), AccessibleName = ColorNames[i] + "色"
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(42, 52, 84);
            button.Click += delegate { PickColor(swatch); };
            palette.Controls.Add(button);
            if (i == 3 || i == 7) palette.SetFlowBreak(button, true);
        }
        var customColor = new Button { Text = "更多颜色", Width = 108, Height = 33 };
        LightingTheme.Button(customColor);
        customColor.Click += delegate
        {
            Color initialColor = CreativeSelected ? (autoMusicActive ? autoMusicAccent : creativeAccent) ?? Color.White : color;
            using (var picker = new ColorDialog { Color = initialColor, FullOpen = true })
                if (picker.ShowDialog(this) == DialogResult.OK) PickColor(picker.Color);
        };
        palette.Controls.Add(customColor);
        colorGrid.Controls.Add(palette, 0, 1);
        colorInfo.Dock = DockStyle.Fill;
        colorInfo.ForeColor = LightingTheme.Muted;
        colorInfo.AutoEllipsis = true;
        colorGrid.Controls.Add(colorInfo, 0, 2);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 11, 0, 0) };
        read.Click += async delegate
        {
            if (autoMusicActive)
            {
                autoMusicPaused = true;
                await ResumeAfterAutoMusic();
            }
            else
            {
                bool reconnecting = !ready;
                await Run(false);
                if (reconnecting && ready && aiMode) PreviewDraft();
                else if (reconnecting && ready && musicSettings.Enabled) await RestoreMusicDefault(false);
            }
        };
        off.Text = "暂时关灯";
        off.Click += delegate
        {
            if (!autoMusicActive) { brightness.Value = 0; return; }
            autoMusicMuted = !autoMusicMuted;
            UpdateControls();
            PreviewDraft();
        };
        apply.Text = "应用到键盘";
        editor.Click += async delegate { await OpenEditor(); };
        foreach (Button button in new[] { apply, read, off, editor })
        {
            LightingTheme.Button(button, button == apply);
            button.Size = new Size(122, 36);
            actions.Controls.Add(button);
        }
        apply.Click += async delegate { await Run(true); };
        layout.Controls.Add(actions, 0, 3);
        var feedback = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = LightingTheme.Tint, RowCount = 2, Padding = new Padding(12, 5, 12, 5), Margin = new Padding(0) };
        feedback.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        feedback.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        status.Dock = DockStyle.Fill;
        status.Text = "正在查找键盘…";
        status.ForeColor = LightingTheme.Accent;
        feedback.Controls.Add(status, 0, 0);
        feedback.Controls.Add(new Label { Text = "保存当前画面会把这一刻的配色写入键盘。动画需要软件播放。", AutoSize = true, ForeColor = LightingTheme.Muted }, 0, 1);
        layout.Controls.Add(feedback, 0, 4);
        PopulateModes(EffectCategory.All, -1, false);
        categories.SelectedIndexChanged += async delegate
        {
            if (loadingChoices) return;
            PopulateModes((EffectCategory)categories.SelectedIndex, SelectedEffect, true);
            if (SelectedEffect < 0 && ready && !busy)
            {
                busy = true;
                UpdateControls();
                try { await output.Stop(); }
                finally { busy = false; UpdateControls(); }
                status.Text = "还没有自定义灯效。";
            }
        };
        modes.SelectedIndexChanged += delegate { if (!loadingChoices) EffectSelectionChanged(); };
        UpdateControls();
        Shown += async delegate
        {
            await Run(false);
            if (ready && musicSettings.Enabled) await RestoreMusicDefault(false);
            UpdateMusicMonitor();
            if (libraryError != null) status.Text = "灯效库读取失败：" + libraryError;
            else if (aiProfileError != null) status.Text = "AI 灯效读取失败：" + aiProfileError;
            else if (musicSettingsError != null) status.Text = "音乐自动切换设置读取失败：" + musicSettingsError;
            UpdateAiClientMonitor();
            await PollAiClients();
        };
    }

    private int BoardModeId(int modeIndex)
    {
        return activeProfile.Model == KeyboardModel.LeobogHi75C ? KeyboardPreview.BoardModeBase + modeIndex : modeIndex;
    }

    private bool TryBoardModeIndex(int id, out int modeIndex)
    {
        if (activeProfile.Model == KeyboardModel.LeobogHi75C)
        {
            modeIndex = id - KeyboardPreview.BoardModeBase;
            return modeIndex >= 0 && modeIndex < activeProfile.Modes.Length;
        }
        modeIndex = id;
        return modeIndex >= 0 && modeIndex < activeProfile.Modes.Length;
    }

    private sealed class DeviceChoice
    {
        internal readonly bool IsDual;
        internal readonly KeyboardModel Model;
        private readonly string label;
        internal DeviceChoice(bool isDual, KeyboardModel model, string label) { IsDual = isDual; Model = model; this.label = label; }
        public override string ToString() { return label; }
    }

    private void PopulateDeviceSelector(List<KeyboardModel> found, bool selectDual, KeyboardModel selectedModel)
    {
        connectedModels = found;
        switchingDevice = true;
        try
        {
            deviceSelector.Items.Clear();
            if (found.Count >= 2)
                deviceSelector.Items.Add(new DeviceChoice(true, KeyboardModel.Tannsen65X, "双键盘联动（65X + Hi75C）"));
            foreach (var m in found)
                deviceSelector.Items.Add(new DeviceChoice(false, m, KeyboardProfile.For(m).Name));
            deviceSelector.Visible = found.Count >= 2;
            int idx = -1;
            for (int i = 0; i < deviceSelector.Items.Count; i++)
            {
                var item = (DeviceChoice)deviceSelector.Items[i];
                if (selectDual && item.IsDual || !selectDual && !item.IsDual && item.Model == selectedModel)
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0 && deviceSelector.Items.Count > 0) idx = 0;
            deviceSelector.SelectedIndex = idx;
        }
        finally { switchingDevice = false; }
    }

    private async Task DeviceSelectionChanged()
    {
        if (switchingDevice || busy) return;
        var choice = deviceSelector.SelectedItem as DeviceChoice;
        if (choice == null) return;
        if (choice.IsDual)
        {
            await EnterDualMode();
        }
        else
        {
            dualMode = false;
            SwitchKeyboardProfile(KeyboardProfile.For(choice.Model));
            await Run(false);
        }
    }

    private async Task EnterDualMode()
    {
        if (busy) return;
        busy = true;
        UpdateControls();
        status.Text = "正在进入双键盘联动模式…";
        try
        {
            StopAudio();
            StopKeyInput();
            await output.Stop();
            dualMode = true;
            Text = "双键盘联动灯光（65X + Hi75C）";
            deviceSubtitle.Text = "双键盘联动 · USB 有线";
            preview.SetDualMode(true, dualLayout);
            keyInput.SetModel(KeyboardModel.Tannsen65X, true);
            int targetEffect = KeyboardPreview.IsCreative(SelectedEffect) ? SelectedEffect : KeyboardPreview.Aurora;
            if (brightness.Value == 0) brightness.Value = 220;
            PopulateModes(EffectCategory.All, targetEffect, true);
            if (!KeyboardPreview.IsCreative(SelectedEffect)) SelectEffect(KeyboardPreview.Aurora);
            ready = true;
            colorChanged = speedChanged = false;
        }
        catch (Exception error)
        {
            ready = false;
            status.Text = error.Message;
        }
        finally { busy = false; UpdateControls(); }
        if (ready)
        {
            PreviewDraft();
            UpdateAudio();
            UpdateKeyInput();
        }
    }

    private void ConfigureDualLayout()
    {
        if (busy) return;
        editingDualLayout = true;
        var before = dualLayout.Copy();
        try
        {
            using (var dialog = new DualLayoutDialog(dualLayout))
            {
                dialog.PreviewChanged += updated =>
                {
                    preview.SetDualLayout(updated);
                    output.Wake();
                };
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    dualLayout = dialog.Settings.Copy();
                    try { dualLayout.Save(dualLayoutPath); }
                    catch (Exception error) { MessageBox.Show(this, error.Message, "摆放设置保存失败"); }
                    preview.SetDualLayout(dualLayout);
                    output.Wake();
                    if (dualMode) status.Text = "已更新双键盘摆放与互动设置。";
                }
                else
                {
                    dualLayout = before;
                    preview.SetDualLayout(dualLayout);
                    output.Wake();
                }
            }
        }
        finally { editingDualLayout = false; }
    }

    private void SwitchKeyboardProfile(KeyboardProfile profile)
    {
        if (!dualMode && activeProfile.Model == profile.Model && Text == profile.ShortName + " 键盘灯光") return;
        dualMode = false;
        activeProfile = profile;
        Text = profile.ShortName + " 键盘灯光";
        deviceSubtitle.Text = profile.Subtitle;
        preview.SetModel(profile.Model);
        keyInput.SetModel(profile.Model, false);
        string nextPath = EffectLibrary.PathFor(profile.Model, customStoragePath);
        if (!String.Equals(libraryPath, nextPath, StringComparison.OrdinalIgnoreCase))
        {
            libraryPath = nextPath;
            libraryError = null;
            try { library = EffectLibrary.Load(libraryPath); }
            catch (Exception error) { library = new EffectLibrary(); libraryError = error.Message; }
        }
    }

    private EffectCategory CategoryOf(int id)
    {
        int boardIdx;
        if (TryBoardModeIndex(id, out boardIdx) || id == BoardStaticIndex) return EffectCategory.Board;
        if (id > BoardStaticIndex && id < KeyboardPreview.BoardModeBase) return EffectCategory.Custom;
        return KeyboardPreview.Category(id);
    }

    private IEnumerable<EffectOption> AllEffects()
    {
        if (!dualMode)
        {
            for (int index = 0; index < activeProfile.Modes.Length; index++)
                yield return new EffectOption(BoardModeId(index), activeProfile.Modes[index]);
            yield return new EffectOption(BoardStaticIndex, "板载 · 自定义静态");
        }
        for (int index = 0; index < KeyboardPreview.CreativeNames.Length; index++)
            yield return new EffectOption(KeyboardPreview.Heart + index, KeyboardPreview.CreativeNames[index]);
        if (!dualMode)
        {
            for (int index = 0; index < library.Effects.Count; index++)
                yield return new EffectOption(BoardStaticIndex + 1 + index, "我的 · " + library.Effects[index].Name);
        }
    }

    private void PopulateModes(EffectCategory category, int preferred, bool selectFirst)
    {
        int previous = SelectedEffect;
        var choices = AllEffects().Where(option => (category == EffectCategory.All || CategoryOf(option.Id) == category) &&
            (!autoMusicActive || option.Id != BoardStaticIndex || library.BoardFrame != null)).ToArray();
        int index = Array.FindIndex(choices, option => option.Id == preferred);
        if (index < 0 && choices.Length > 0 && selectFirst) index = 0;
        loadingChoices = true;
        modes.BeginUpdate();
        try
        {
            categories.SelectedIndex = (int)category;
            modes.Items.Clear();
            modes.Items.AddRange(choices);
            modes.SelectedIndex = index;
        }
        finally { modes.EndUpdate(); loadingChoices = false; }
        if (previous != SelectedEffect) EffectSelectionChanged();
    }

    private void SelectEffect(int id)
    {
        var category = (EffectCategory)categories.SelectedIndex;
        if (category != EffectCategory.All && id >= 0 && CategoryOf(id) != category) category = CategoryOf(id);
        PopulateModes(category, id, false);
    }

    private void EffectSelectionChanged()
    {
        if (!autoMusicActive) creativeAccent = null;
        UpdateControls();
        PreviewDraft();
        UpdateAudio();
        UpdateKeyInput();
    }

    private string EffectKey(int id)
    {
        if (id > BoardStaticIndex && id < KeyboardPreview.BoardModeBase) return "custom:" + library.Effects[id - BoardStaticIndex - 1].Id;
        return id == BoardStaticIndex ? "board-static" : "effect:" + id;
    }

    private int FindEffect(string key)
    {
        if (key == "board-static") return BoardStaticIndex;
        int id;
        int boardIdx;
        if (key != null && key.StartsWith("effect:", StringComparison.Ordinal) &&
            Int32.TryParse(key.Substring(7), out id) &&
            (KeyboardPreview.IsCreative(id) || TryBoardModeIndex(id, out boardIdx))) return id;
        if (key == null || !key.StartsWith("custom:", StringComparison.Ordinal)) return -1;
        int index = library.Effects.FindIndex(effect => "custom:" + effect.Id == key);
        return index < 0 ? -1 : BoardStaticIndex + 1 + index;
    }

    private async Task ConfigureMusicSwitch()
    {
        editingMusicSettings = true;
        try
        {
            var effects = AllEffects().Where(effect => effect.Id != BoardStaticIndex || library.BoardFrame != null).ToArray();
            var defaults = new[] { new KeyValuePair<string, string>("board", "当前板载灯效") }.Concat(effects
                .Where(effect => !KeyboardPreview.UsesAudio(effect.Id))
                .Select(effect => new KeyValuePair<string, string>(EffectKey(effect.Id), effect.ToString())));
            var music = effects.Where(effect => KeyboardPreview.UsesAudio(effect.Id))
                .Select(effect => new KeyValuePair<string, string>(EffectKey(effect.Id), effect.ToString()));
            using (var dialog = new MusicSwitchDialog(musicSettings, defaults, music))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                dialog.Settings.Save(musicSettingsPath);
                bool wasActive = autoMusicActive;
                autoMusicPaused = false;
                musicSilence.Reset();
                if (wasActive) await ResumeAfterAutoMusic();
                musicSettings = dialog.Settings;
                if (ready && !aiMode && musicSettings.Enabled) await RestoreMusicDefault();
                UpdateMusicMonitor();
            }
        }
        catch (Exception error) { MessageBox.Show(this, error.Message, "音乐自动切换设置保存失败"); }
        finally { editingMusicSettings = false; }
    }

    private void UpdateMusicMonitor()
    {
        appAudioPoll.Enabled = musicSettings.Enabled && musicSettings.Apps.Any(app => app.Enabled);
    }

    private async Task ConfigureAi()
    {
        if (switchingAi) return;
        bool hadOutput = output.IsActive;
        editingAiSettings = true;
        try
        {
            using (var dialog = new AiStatusDialog(manualAi, detectAiTyping, detectCodexTurns, aiProfile,
                aiPhase == AiPhase.Idle ? AiPhase.Thinking : aiPhase, activeProfile.Model))
            {
                dialog.HardwarePreview += async (phase, style) => await ShowAiEditorPreview(phase, style, hadOutput);
                var result = dialog.ShowDialog(this);
                await ShowAiEditorPreview(AiPhase.Idle, null, hadOutput);
                if (result != DialogResult.OK) return;
                try
                {
                    dialog.Draft.AutoFollowClients = dialog.AutoFollowClients;
                    dialog.Draft.DetectTyping = dialog.DetectTyping;
                    dialog.Draft.DetectCodexTurns = dialog.DetectCodexTurns;
                    dialog.Draft.Save(aiProfilePath);
                    aiProfile = dialog.Draft;
                    detectAiTyping = dialog.DetectTyping;
                    detectCodexTurns = dialog.DetectCodexTurns;
                    manualAi = dialog.EnabledMode;
                    UpdateAiClientMonitor();
                    await ApplyAiPreference();
                }
                catch (Exception error) { MessageBox.Show(this, error.Message, "AI 状态灯"); }
            }
        }
        finally { editingAiSettings = false; }
        await PollAiClients();
    }

    private void UpdateAiClientMonitor()
    {
        aiClientPoll.Enabled = aiProfile.AutoFollowClients;
        if (aiClientPoll.Enabled) return;
        aiClientPresence.Reset();
        aiClientsPresent = false;
    }

    private async Task PollAiClients()
    {
        if (!aiClientPoll.Enabled || IsDisposed || busy || closingPreview || editingAiSettings || editingMusicSettings || checkingAiClients || switchingAi) return;
        checkingAiClients = true;
        try
        {
            var clients = await Task.Run(() => AiClientWatch.Detect());
            if (IsDisposed || !aiClientPoll.Enabled || busy || closingPreview || editingAiSettings || editingMusicSettings || switchingAi) return;
            aiClientsPresent = aiClientPresence.Observe(clients, DateTime.UtcNow);
            if (aiMode != (manualAi || aiClientsPresent)) await ApplyAiPreference();
        }
        catch (Exception error) { if (!IsDisposed) status.Text = "AI 自动切换失败：" + error.Message; }
        finally { checkingAiClients = false; }
    }

    private async Task ApplyAiPreference()
    {
        switchingAi = true;
        try { await SwitchAiMode(manualAi || aiProfile.AutoFollowClients && aiClientsPresent); }
        finally { switchingAi = false; }
    }

    private async Task ShowAiEditorPreview(AiPhase phase, AiStateStyle style, bool hadOutput)
    {
        bool wasPreviewing = aiEditorStyle != null;
        aiEditorStyle = style;
        aiEditorPhase = phase;
        if (style == null && !wasPreviewing) return;
        if (style == null && !aiMode && !hadOutput) await output.Stop();
        if (!IsDisposed) PreviewDraft(aiEditorStyle != null || aiMode || hadOutput);
    }

    private async Task SwitchAiMode(bool enabled)
    {
        if (enabled && !aiMode)
        {
            aiPipe = new AiSignalPipe();
            aiActivity = new AiActivity();
            resumeAiDraft = output.IsActive && !autoMusicActive;
            restoreAfterAi = autoMusicActive;
            if (!autoMusicActive) StopAudio();
            StopKeyInput();
            aiMode = true;
            aiPhase = AiPhase.Idle;
            aiClient = null;
            aiOutputError = null;
            aiRetryAfter = DateTime.MinValue;
            aiPoll.Start();
        }
        else if (!enabled && aiMode)
        {
            aiMode = false;
            StopAiMonitor();
            if (!autoMusicActive)
            {
                if (ready && restoreAfterAi) await RestoreMusicDefault();
                else if (!resumeAiDraft) await Run(false);
            }
        }
        else if (!enabled) return;

        if (aiMode && detectAiTyping && aiTyping == null) aiTyping = new AiTypingMonitor();
        else if (!detectAiTyping) StopAiTyping();
        if (aiMode && detectCodexTurns && codexTurns == null) codexTurns = new CodexTurnMonitor();
        else if (!detectCodexTurns) codexTurns = null;
        UpdateMusicMonitor();
        UpdateControls();
        if (aiMode || resumeAiDraft || autoMusicActive) PreviewDraft();
        if (!autoMusicActive) UpdateAudio();
        UpdateKeyInput();
    }

    private void RefreshAiStatus()
    {
        if (aiPipe == null) return;
        var now = DateTime.UtcNow;
        AiSignal signal;
        while (aiPipe.TryRead(out signal)) aiActivity.Apply(signal, now);
        string client;
        AiPhase phase = aiActivity.Current(now, out client);
        string typingClient = aiTyping == null ? null : aiTyping.ActiveClient(now);
        if (typingClient != null && (phase == AiPhase.Idle || phase == AiPhase.Waiting && typingClient == client))
        {
            phase = AiPhase.Typing;
            client = typingClient;
        }
        if (phase != aiPhase || client != aiClient)
        {
            aiPhase = phase;
            aiClient = client;
            if (aiEditorStyle == null && !autoMusicActive)
            {
                preview.SetAiStatus(phase, client, aiProfile.For(phase));
                preview.Invalidate();
                output.Wake();
            }
        }
        if (busy || closingPreview || !ShowingAiLighting) return;
        EnsureAiOutput(now);
        status.Text = AiStatusText();
    }

    private async Task PollCodexTurns()
    {
        var monitor = codexTurns;
        var now = DateTime.UtcNow;
        if (monitor == null || pollingCodexTurns || now < nextCodexPoll) return;
        nextCodexPoll = now.AddMilliseconds(450);
        pollingCodexTurns = true;
        try
        {
            var signals = await Task.Run(() => monitor.Poll());
            if (IsDisposed || !ReferenceEquals(monitor, codexTurns) || signals.Length == 0) return;
            foreach (var signal in signals) aiActivity.Apply(signal, DateTime.UtcNow);
            RefreshAiStatus();
        }
        finally { pollingCodexTurns = false; }
    }

    private void EnsureAiOutput(DateTime now)
    {
        if (busy || closingPreview || output.IsActive || now < aiRetryAfter) return;
        aiOutputError = null;
        output.Start();
    }

    private string AiStatusText()
    {
        string name = AiSignal.DisplayName(aiClient);
        string state = aiEditorStyle == null
            ? "AI 状态灯 · " + (name.Length == 0 ? "" : name + " · ") + AiSignal.DisplayPhase(aiPhase)
            : "AI 灯效预览 · " + (aiEditorPhase == AiPhase.Idle ? "空闲" : AiSignal.DisplayPhase(aiEditorPhase));
        if (aiOutputError != null) return state + " · 键盘发送失败，正在重试";
        return state + (output.IsActive && output.AcknowledgedAiVersion == preview.AiStateVersion
            ? " · 键盘已确认" : " · 等待键盘确认");
    }

    private void StopAiTyping()
    {
        if (aiTyping == null) return;
        aiTyping.Dispose();
        aiTyping = null;
    }

    private void StopAiMonitor()
    {
        aiPoll.Stop();
        codexTurns = null;
        StopAiTyping();
        if (aiPipe == null) return;
        aiPipe.Dispose();
        aiPipe = null;
    }

    private async Task RestoreMusicDefault(bool readBoard = true)
    {
        int selection = FindEffect(musicSettings.DefaultEffect);
        if (selection < 0 || selection == BoardStaticIndex && library.BoardFrame == null)
        {
            if (readBoard) await Run(false);
            return;
        }
        SelectEffect(selection);
        UpdateControls();
        PreviewDraft();
        UpdateAudio();
        UpdateKeyInput();
    }

    private async Task PollMusicApps()
    {
        if (aiEditorStyle != null || autoMusicPending || busy || !ready || closingPreview || editingMusicSettings || switchingAi) return;
        var settings = musicSettings;
        autoMusicPending = true;
        try
        {
            var apps = settings.Apps.Where(app => app.Enabled).ToArray();
            float peak;
            try { peak = await Task.Run(() => AppAudioMeter.Sample(apps)); }
            catch (COMException) { peak = 0; }
            catch (InvalidComObjectException) { peak = 0; }
            if (IsDisposed || aiEditorStyle != null || busy || closingPreview || editingMusicSettings || switchingAi || !ReferenceEquals(settings, musicSettings)) return;
            await UpdateMusicPlayback(peak);
        }
        finally { autoMusicPending = false; }
    }

    private async Task UpdateMusicPlayback(float peak)
    {
        if (peak >= .004f)
        {
            musicSilence.Restart();
            if (autoMusicPaused) return;
            if (!autoMusicActive)
            {
                musicReturnDraft = new MusicPreviewDraft
                {
                    Category = (EffectCategory)categories.SelectedIndex, Effect = SelectedEffect,
                    Brightness = brightness.Value, Speed = speed.Value, Trail = trailLength.Value,
                    Color = color, Accent = creativeAccent, ColorChanged = colorChanged, SpeedChanged = speedChanged,
                    WasPlaying = aiMode ? resumeAiDraft : output.IsActive
                };
                autoMusicActive = true;
                autoMusicMuted = false;
                autoMusicAccent = null;
                PopulateModes(EffectCategory.Audio, MusicEffectId, true);
                if (brightness.Value == 0) brightness.Value = 255;
                UpdateControls();
                PreviewDraft();
                UpdateAudio();
                UpdateKeyInput();
            }
        }
        else if (musicSilence.ElapsedMilliseconds >= 3000)
        {
            autoMusicPaused = false;
            if (autoMusicActive)
            {
                await ResumeAfterAutoMusic();
            }
        }
        if (autoMusicActive) SetAudioLevel(peak, false);
    }

    private async Task ResumeAfterAutoMusic()
    {
        var draft = musicReturnDraft;
        autoMusicActive = false;
        musicReturnDraft = null;
        if (draft == null) return;
        busy = true;
        try
        {
            PopulateModes(draft.Category, draft.Effect, false);
            brightness.Value = draft.Brightness;
            speed.Value = draft.Speed;
            trailLength.Value = draft.Trail;
            color = draft.Color;
            creativeAccent = draft.Accent;
            colorChanged = draft.ColorChanged;
            speedChanged = draft.SpeedChanged;
            if (!aiMode && !draft.WasPlaying) await output.Stop();
        }
        finally { busy = false; UpdateControls(); }
        PreviewDraft(aiMode || draft.WasPlaying);
        if (!aiMode && !draft.WasPlaying) status.Text = "音乐律动已结束，已恢复板载灯效。";
        UpdateAudio();
        UpdateKeyInput();
    }

    private async Task OpenEditor()
    {
        if (busy) return;
        if (libraryError != null) { MessageBox.Show(this, libraryError, "灯效库读取失败"); return; }
        bool wasPlaying = output.IsActive;
        var selected = SelectedCustom;
        int selectedIndex = SelectedEffect;
        CustomEffect saved = null;
        busy = true;
        UpdateControls();
        try
        {
            StopAudio();
            StopKeyInput();
            await output.Stop();
            using (var window = new CustomEffectEditor(selected, SaveCustom, activeProfile.Model))
            {
                window.ShowDialog(this);
                saved = window.Saved;
            }
            if (saved != null)
            {
                selectedIndex = library.Effects.FindIndex(effect => effect.Id == saved.Id) + BoardStaticIndex + 1;
                PopulateModes(EffectCategory.Custom, selectedIndex, false);
            }
            else SelectEffect(selectedIndex);
        }
        finally
        {
            busy = false;
            UpdateControls();
            if (saved != null || wasPlaying) { PreviewDraft(); UpdateAudio(); UpdateKeyInput(); }
        }
    }

    private bool SaveCustom(CustomEffect effect)
    {
        if (library.Effects.Any(other => other.Id != effect.Id && String.Equals(other.Name, effect.Name, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "这个名称已存在，请换一个名称。", "保存灯效");
            return false;
        }
        int existing = library.Effects.FindIndex(candidate => candidate.Id == effect.Id);
        if (existing < 0 && library.Effects.Count >= 128) { MessageBox.Show(this, "灯效库已满。", "保存灯效"); return false; }
        CustomEffect original = existing < 0 ? null : library.Effects[existing];
        if (existing < 0) library.Effects.Add(effect);
        else library.Effects[existing] = effect;
        try { library.Save(libraryPath); return true; }
        catch (Exception error)
        {
            if (existing < 0) library.Effects.RemoveAt(library.Effects.Count - 1);
            else library.Effects[existing] = original;
            MessageBox.Show(this, error.Message, "灯效保存失败");
            return false;
        }
    }

    private static Control Row(string caption, Control input, Label detail)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Margin = new Padding(0, 0, 0, 8) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
        row.Controls.Add(new Label { Text = caption, Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        row.Controls.Add(input, 1, 0);
        if (detail != null) { detail.Anchor = AnchorStyles.Right; detail.AutoSize = true; detail.ForeColor = LightingTheme.Accent; row.Controls.Add(detail, 2, 0); }
        return row;
    }

    private bool CanColor(int mode)
    {
        int boardIdx;
        return TryBoardModeIndex(mode, out boardIdx) && activeProfile.CanColorMode(boardIdx);
    }

    private void PickColor(Color picked)
    {
        if (autoMusicActive && CreativeSelected)
        {
            autoMusicAccent = picked;
            PreviewDraft();
            return;
        }
        if (CreativeSelected)
        {
            creativeAccent = picked;
            PreviewDraft();
            return;
        }
        color = picked;
        colorChanged = true;
        if (!CanColor(SelectedEffect)) SelectEffect(BoardModeId(activeProfile.StaticColorModeIndex));
        PreviewDraft();
    }

    private void PreviewDraft(bool allowOutput = true)
    {
        if (ShowingAiLighting)
        {
            preview.Effect = KeyboardPreview.AiStatusEffect;
            preview.SetCustom(null, null);
            preview.SetAiStatus(aiEditorStyle != null ? aiEditorPhase : aiPhase,
                aiEditorStyle == null ? aiClient : null, aiEditorStyle ?? aiProfile.For(aiPhase));
            preview.Brightness = brightness.Value == 0 ? 180 : brightness.Value;
            colorInfo.Text = AiStatusDialog.LightLegend;
            status.Text = AiStatusText();
            preview.Invalidate();
            if (allowOutput) { EnsureAiOutput(DateTime.UtcNow); output.Wake(); }
            return;
        }
        int selection = SelectedEffect;
        bool creative = KeyboardPreview.IsCreative(selection);
        preview.Effect = selection;
        int draftBrightness = selection < 0 ? 0 : brightness.Value;
        preview.Brightness = autoMusicActive && autoMusicMuted ? 0 : draftBrightness;
        preview.Speed = speed.Value;
        preview.TrailMilliseconds = trailLength.Value;
        preview.Tint = color;
        preview.CreativeAccent = autoMusicActive ? autoMusicAccent : creativeAccent;
        preview.SetCustom(SelectedCustom, selection == BoardStaticIndex ? library.BoardFrame ?? EffectFrame.ForModel(activeProfile.Model) : null);
        preview.Invalidate();
        Color? activeColor = creative ? preview.CreativeAccent : CanColor(selection) ? (Color?)color : null;
        int colorIndex = activeColor.HasValue ? Array.FindIndex(Colors, swatch => swatch.ToArgb() == activeColor.Value.ToArgb()) : -1;
        string staticModeName = activeProfile.Modes[activeProfile.StaticColorModeIndex];
        colorInfo.Text = creative
            ? (activeColor.HasValue ? "强调色：" + (colorIndex < 0 ? "自定义" : ColorNames[colorIndex] + "色") : "默认配色 · 可选择强调色")
            : selection < 0 ? ""
            : SelectedCustom != null || selection == BoardStaticIndex ? "逐键配色，请在编辑器里修改。"
            : activeColor.HasValue ? "当前配色：" + (colorIndex < 0 ? "自定义" : ColorNames[colorIndex] + "色")
            : "当前灯效使用内置配色。选色会将草稿切换到「" + staticModeName + "」。";
        for (int index = 0; index < Colors.Length && index < palette.Controls.Count; index++)
        {
            var swatch = (Button)palette.Controls[index];
            swatch.FlatAppearance.BorderSize = index == colorIndex ? 3 : 1;
        }
        if (allowOutput && ready && !busy && selection >= 0 && (selection != BoardStaticIndex || library.BoardFrame != null))
        {
            string targetLabel = dualMode ? "双键盘" : activeProfile.ShortName;
            string dualTag = dualMode ? "双键盘联动 · " : "";
            status.Text = autoMusicActive ? "音乐自动切换 · " + modes.SelectedItem :
                CreativeSelected
                ? dualTag + "正在播放 " + KeyboardPreview.CreativeNames[selection - KeyboardPreview.Heart]
                    + (KeyboardPreview.UsesAudio(selection) ? " · 随系统音量变化"
                        : KeyboardPreview.IsInteractive(selection) ? " · 按 " + targetLabel + " 上的键触发" : "")
                : SelectedCustom != null ? "正在播放 " + SelectedCustom.Name : "正在实体键盘实时预览。点击「应用到键盘」才会保存。";
            output.Start();
            output.Wake();
        }
    }

    private static string FormatTrail(int milliseconds)
    {
        return (milliseconds / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "s";
    }

    private void UpdateControls()
    {
        bool editable = ready && !busy && !ShowingAiLighting;
        int mode = SelectedEffect;
        bool music = !ShowingAiLighting && KeyboardPreview.UsesAudio(mode);
        bool interactive = !ShowingAiLighting && KeyboardPreview.IsInteractive(mode);
        categories.Enabled = editable;
        modes.Enabled = editable && modes.Items.Count > 0;
        brightness.Enabled = editable && mode >= 0;
        off.Enabled = editable && (autoMusicActive || mode >= 0);
        off.Text = autoMusicActive && autoMusicMuted ? "恢复律动亮度" : "暂时关灯";
        apply.Text = autoMusicActive ? "实时预览中" : SoftwareSelected ? "保存当前画面" : "应用到键盘";
        apply.Enabled = editable && mode >= 0 && !autoMusicActive;
        speedRow.Visible = !music;
        sensitivityRow.Visible = music;
        int boardIdx;
        bool boardStaticSpeed = TryBoardModeIndex(mode, out boardIdx) && (activeProfile.Model == KeyboardModel.LeobogHi75C
            ? boardIdx == 0
            : (boardIdx == 4 || boardIdx == 6 || boardIdx == 8));
        speed.Enabled = editable && mode >= 0 && !boardStaticSpeed && mode != BoardStaticIndex &&
            SelectedCustom == null && !music;
        audioSensitivity.Enabled = editable && music;
        trailRowStyle.Height = interactive ? 45 : 0;
        trailRow.Visible = interactive;
        trailLength.Enabled = editable && interactive;
        palette.Enabled = editable && mode >= 0 && SelectedCustom == null && mode != BoardStaticIndex;
        read.Text = autoMusicActive ? "本次停止律动" : ready ? (SoftwareSelected ? "停止播放" : "撤销未应用") : "重新读取";
        read.Enabled = !busy && (!aiMode || !ready || autoMusicActive);
        editor.Enabled = !busy && !aiMode && !autoMusicActive && !dualMode;
        deviceSelector.Enabled = !busy && !editingAiSettings && !editingMusicSettings && !editingDualLayout;
        dualLayoutButton.Enabled = !busy;
        musicSettingsButton.Enabled = !busy;
        aiSettingsButton.Text = aiMode ? "AI 状态灯开启" : "AI 状态灯";
        aiSettingsButton.Enabled = !busy;
        editor.Text = SelectedCustom != null ? "编辑自定义" : "自定义编辑器";
    }

    private void UpdateKeyInput()
    {
        if (ShowingAiLighting || !ready || busy || !KeyboardPreview.IsInteractive(SelectedEffect) || !IsHandleCreated)
        {
            StopKeyInput();
            return;
        }
        try { keyInput.Start(Handle); }
        catch (Win32Exception error) { status.Text = "无法接收 " + activeProfile.ShortName + " 按键：" + error.Message; }
    }

    private void StopKeyInput()
    {
        keyInput.Stop();
        preview.ClearKeyEffects();
    }

    private void TriggerLightingKey(int led)
    {
        TriggerLightingKey(activeProfile.Model, led);
    }

    private void TriggerLightingKey(KeyboardModel sourceModel, int led)
    {
        if (busy || !KeyboardPreview.IsInteractive(SelectedEffect)) return;
        preview.PressKey(sourceModel, led);
        output.Wake();
    }

    protected override void WndProc(ref Message message)
    {
        if (keyInput != null && keyInput.Active)
        {
            if (message.Msg == KeyboardInput.InputMessage)
            {
                KeyboardModel sourceModel;
                int led;
                if (keyInput.TryGetPressedKey(message.LParam, out sourceModel, out led))
                    TriggerLightingKey(sourceModel, led);
            }
            else if (message.Msg == KeyboardInput.DeviceChangeMessage)
                keyInput.DeviceChanged(message.LParam);
        }
        base.WndProc(ref message);
    }

    private void UpdateAudio()
    {
        if (aiMode || autoMusicActive) { StopAudio(); return; }
        if (!ready || busy || !KeyboardPreview.UsesAudio(SelectedEffect)) { StopAudio(); return; }
        if (audio != null) return;
        try
        {
            audio = new SystemAudioLevel();
            audioPoll.Start();
            SampleAudio(true);
        }
        catch (COMException) { status.Text = "Windows 当前没有可读取的音频输出。"; }
    }

    private static float AdjustAudioPeak(float peak, int sensitivity)
    {
        double gain = .5 * Math.Pow(16, sensitivity / 100.0);
        return (float)Math.Max(0, Math.Min(1, peak * gain));
    }

    private void SampleAudio(bool immediate)
    {
        if (audio == null) return;
        try
        {
            SetAudioLevel(audio.Peak(), immediate);
        }
        catch (COMException) { StopAudio(); status.Text = "音频输出已断开，请重新选择音乐灯效。"; }
    }

    private void SetAudioLevel(float peak, bool immediate)
    {
        lastAudioPeak = peak;
        float level = AdjustAudioPeak(peak, audioSensitivity.Value);
        if (!immediate)
        {
            float rising = Math.Max(0, level - previousAudioLevel - .025f);
            if (rising >= .055f || level > .07f && previousAudioLevel < .035f) preview.MarkBeat();
            preview.AudioBeat = Math.Max(preview.AudioBeat * (autoMusicActive ? .48f : .83f), Math.Min(1, rising * 3));
        }
        previousAudioLevel = level;
        preview.AudioLevel = immediate ? level : Math.Max(preview.AudioLevel * .86f, level);
        if (preview.AudioLevel < .003f) preview.AudioLevel = 0;
    }

    private void StopAudio()
    {
        audioPoll.Stop();
        if (audio != null) { audio.Dispose(); audio = null; }
        lastAudioPeak = previousAudioLevel = preview.AudioBeat = 0;
        preview.ClearBeat();
        preview.AudioLevel = 0;
    }

    private async Task Run(bool write)
    {
        if (busy) return;
        if (dualMode)
        {
            if (write)
            {
                byte[] frame65 = preview.MakeFrameFor(KeyboardModel.Tannsen65X, true);
                byte[] frame75 = preview.MakeFrameFor(KeyboardModel.LeobogHi75C, true);
                byte level = (byte)brightness.Value;
                busy = true;
                UpdateControls();
                status.Text = "正在将当前画面写入两把键盘…";
                try
                {
                    StopAudio();
                    StopKeyInput();
                    await output.Stop();
                    int savedCount = await Task.Run(async () =>
                    {
                        var devices = KeyboardFactory.OpenAll();
                        try
                        {
                            foreach (var dev in devices)
                            {
                                byte[] frame = dev.Profile.Model == KeyboardModel.LeobogHi75C ? frame75 : frame65;
                                await dev.ApplyStaticFrameState(frame, level);
                            }
                            return devices.Count;
                        }
                        finally { foreach (var dev in devices) dev.Dispose(); }
                    });
                    status.Text = String.Format("当前画面已写入 {0} 把键盘的板载自定义模式。", savedCount);
                }
                catch (Exception ex) { status.Text = ex.Message; }
                finally { busy = false; UpdateControls(); }
                return;
            }
            // Stopping dual playback restores both boards to their saved onboard lighting.
            busy = true;
            UpdateControls();
            try
            {
                StopAudio();
                StopKeyInput();
                await output.Stop();
                status.Text = "已停止双键盘联动，两把键盘已恢复各自板载灯光。";
            }
            finally { busy = false; UpdateControls(); }
            return;
        }
        int selection = SelectedEffect;
        bool hasFrame = write && (SoftwareSelected || selection == BoardStaticIndex && library.BoardFrame != null);
        byte[] still = hasFrame ? preview.MakeFrame(true) : null;
        int boardIdx;
        int? mode = selection == BoardStaticIndex
            ? (int?)activeProfile.BoardStaticModeId
            : (TryBoardModeIndex(selection, out boardIdx) && boardIdx != currentMode ? (int?)boardIdx : null);
        byte levelVal = (byte)brightness.Value;
        byte? rate = speedChanged && speed.Enabled ? (byte?)speed.Value : null;
        Color? rgb = colorChanged && CanColor(selection) ? (Color?)color : null;
        busy = true;
        UpdateControls();
        status.Text = write ? "正在写入并读回验证…" : "正在读取键盘设置…";
        try
        {
            StopAudio();
            StopKeyInput();
            await output.Stop();
            List<KeyboardModel> detectedList = connectedModels;
            if (!write) detectedList = await Task.Run(() => KeyboardFactory.DetectConnected());
            bool autoDual = !write && !ready && detectedList.Count >= 2;
            KeyboardProfile detectedProfile = null;
            KeyboardState state = await Task.Run(async () =>
            {
                KeyboardModel? preferred = ready || deviceSelector.Visible ? (KeyboardModel?)activeProfile.Model : null;
                using (var device = KeyboardFactory.Open(preferred))
                {
                    detectedProfile = device.Profile;
                    return hasFrame
                        ? await device.ApplyStaticFrameState(still, levelVal)
                        : write
                            ? await device.SetState(mode, levelVal, rate, rgb)
                            : await device.ReadState();
                }
            });
            SwitchKeyboardProfile(detectedProfile);
            if (detectedList.Count == 0) detectedList = new List<KeyboardModel> { detectedProfile.Model };
            PopulateDeviceSelector(detectedList, autoDual, detectedProfile.Model);
            string cacheError = null;
            if (hasFrame)
            {
                library.BoardFrame = new EffectFrame { Colors = still };
                if (libraryError == null)
                {
                    try { library.Save(libraryPath); }
                    catch (Exception error) { cacheError = error.Message; }
                }
            }
            currentMode = state.IsBoardStatic ? activeProfile.BoardStaticModeId : state.Mode;
            int uiSelection = state.IsBoardStatic
                ? BoardStaticIndex
                : (state.Mode >= 0 && state.Mode < activeProfile.Modes.Length ? BoardModeId(state.Mode) : -1);
            PopulateModes((EffectCategory)categories.SelectedIndex, uiSelection, false);
            if (SelectedEffect != uiSelection && uiSelection >= 0) SelectEffect(uiSelection);
            brightness.Value = state.Brightness;
            brightnessValue.Text = Math.Round(brightness.Value * 100.0 / 255) + "%";
            speed.Value = Math.Min(5, Math.Max(1, (int)state.Speed));
            color = state.Color;
            PreviewDraft();
            colorChanged = speedChanged = false;
            ready = true;
            if (autoDual)
            {
                busy = false;
                await EnterDualMode();
                status.Text = "已同时识别 TANNSEN 65X 与 LEOBOG Hi75C，已开启双键盘联动（可点右上角调整摆放）。";
                return;
            }
            status.Text = cacheError != null ? "已应用到键盘，电脑上的配色副本保存失败。"
                : hasFrame ? "当前画面已写入键盘，退出软件后将继续显示这一张配色。"
                : write ? activeProfile.ShortName + " 已确认灯光设置。"
                : state.IsBoardStatic && library.BoardFrame == null ? "已连接 " + activeProfile.Name + "（板载自定义模式）。"
                : SelectedEffect < 0 ? "已连接 " + activeProfile.Name + "。当前灯效未收录，可保留或选择新灯效。"
                : "已连接 " + activeProfile.Name + " 并读取当前灯光设置。";
        }
        catch (Exception ex)
        {
            ready = false;
            status.Text = ex.Message;
        }
        finally { busy = false; UpdateControls(); }
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.CloseReason != CloseReason.UserClosing) return;
        if (busy) { e.Cancel = true; return; }
        if (!output.IsActive) return;
        e.Cancel = true;
        if (closingPreview) return;
        closingPreview = true;
        busy = true;
        UpdateControls();
        status.Text = "正在恢复板载灯光…";
        StopAudio();
        StopKeyInput();
        await output.Stop();
        busy = false;
        Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopAiMonitor();
            aiClientPoll.Dispose();
            StopAudio();
            StopKeyInput();
            aiPoll.Dispose();
            audioPoll.Dispose();
            appAudioPoll.Dispose();
        }
        base.Dispose(disposing);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--ai-event")
        {
            AiSignal.Relay(args[1], args[2]);
            return 0;
        }
#if DIAGNOSTICS
        if (args.Length == 1 && args[0] == "--editor-test")
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string path = Path.GetFullPath(Path.Combine("work", "editor-test-" + Guid.NewGuid().ToString("N") + ".xml"));
            var library = new EffectLibrary();
            byte[] before;
            using (var device = Keyboard65X.Open()) before = device.Read().GetAwaiter().GetResult();
            try
            {
                Exception failure = null;
                using (var window = new CustomEffectEditor(null, effect =>
                {
                    library.Effects.Add(effect);
                    library.Save(path);
                    return true;
                }) { ShowInTaskbar = false, Opacity = 0 })
                {
                    window.Shown += async delegate
                    {
                        try { await window.Exercise(); }
                        catch (Exception error) { failure = error; window.Close(); }
                    };
                    Application.Run(window);
                }
                if (failure != null) throw failure;
                var reopened = EffectLibrary.Load(path).Effects.Single();
                if (reopened.Name != "Editor test" || reopened.Frames.Count != 2 ||
                    reopened.At(0).Colors[98 * 4] != 255 || reopened.At(550).Colors[98 * 4 + 2] != 255 ||
                    reopened.At(550).DurationMs != 750 || reopened.At(1260) != reopened.Frames[0])
                    throw new InvalidOperationException("The saved animation could not be reopened with its timing and colors.");
                using (var home = new LightingWindow(path))
                {
                    home.categories.SelectedIndex = (int)EffectCategory.Custom;
                    if (home.SelectedCustom.Id != reopened.Id || home.modes.Text != "我的 · Editor test")
                        throw new InvalidOperationException("Saved animation missing from the home selector.");
                }
                using (var device = Keyboard65X.Open())
                {
                    var after = device.Read().GetAwaiter().GetResult();
                    if (!before.Skip(9).Take(32).SequenceEqual(after.Skip(9).Take(32)))
                        throw new InvalidOperationException("Editing without applying changed the board settings.");
                }
                Console.WriteLine("Hardware editor, frame playback, disk round trip and home dropdown verified.");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error.GetType().Name + ": " + error.Message); return 1; }
            finally { if (File.Exists(path)) File.Delete(path); }
        }
        if (args.Length == 1 && args[0] == "--draft-test")
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            byte[] before;
            using (var device = Keyboard65X.Open()) before = device.Read().GetAwaiter().GetResult();
            using (var audio = new SystemAudioLevel()) Console.WriteLine("Audio peak meter opened, level {0}", audio.Peak());
            Exception failure = null;
            using (var window = new LightingWindow { ShowInTaskbar = false, Opacity = 0 })
            {
                window.Shown += async delegate
                {
                    try
                    {
                        for (int retry = 0; !window.ready && retry < 80; retry++) await Task.Delay(50);
                        if (!window.ready) throw new InvalidOperationException(window.status.Text);
                        var scanInput = new KeyboardInput();
                        int matched = scanInput.Count65XSources();
                        Console.WriteLine("Recognized {0} Raw Input keyboard collection(s) for the 65X.", matched);
                        if (matched < 1 || scanInput.ApplyScan(0x11, 0) != 39 || scanInput.ApplyScan(0x11, 0) != -1 ||
                            scanInput.ApplyScan(0x11, 1) != -1 || scanInput.ApplyScan(0x11, 0) != 39 ||
                            scanInput.ApplyScan(0x48, 2) != 90 || scanInput.ApplyScan(0x48, 0) != -1)
                            throw new InvalidOperationException("65X Raw Input source selection or LED scancode mapping failed.");
                        var listed = new HashSet<int>();
                        foreach (EffectCategory category in Enum.GetValues(typeof(EffectCategory)))
                        {
                            if (category == EffectCategory.All) continue;
                            window.PopulateModes(category, -1, false);
                            foreach (EffectOption choice in window.modes.Items)
                            {
                                if (window.CategoryOf(choice.Id) != category || !listed.Add(choice.Id))
                                    throw new InvalidOperationException("An effect appears in the wrong category or more than once.");
                            }
                        }
                        if (!listed.SetEquals(window.AllEffects().Select(choice => choice.Id)))
                            throw new InvalidOperationException("One or more effects are absent from the categories.");
                        using (var pattern = new KeyboardPreview())
                        {
                            pattern.VerifyNewAnimations();
                            foreach (int music in Enumerable.Range(KeyboardPreview.Heart, KeyboardPreview.CreativeNames.Length)
                                .Where(KeyboardPreview.UsesAudio))
                            {
                                pattern.Effect = music;
                                var silent = pattern.MakeFrame();
                                if (silent.Where((value, index) => index % 4 != 3).Any(value => value != 0))
                                    throw new InvalidOperationException("Music effect sends background light when silent.");
                            }
                        }
                        window.categories.SelectedIndex = (int)EffectCategory.Audio;
                        int musicCount = Enumerable.Range(KeyboardPreview.Heart, KeyboardPreview.CreativeNames.Length).Count(KeyboardPreview.UsesAudio);
                        if (window.modes.Items.Count != musicCount || window.modes.Items.Cast<EffectOption>().Any(choice => !KeyboardPreview.UsesAudio(choice.Id)) ||
                            !window.audioSensitivity.Enabled || window.speed.Enabled)
                            throw new InvalidOperationException("Music filtering and the sensitivity slider did not activate.");
                        window.audioSensitivity.Value = 80;
                        if (window.audioSensitivityValue.Text != "80%" ||
                            AdjustAudioPeak(.1f, 0) >= AdjustAudioPeak(.1f, 50) ||
                            AdjustAudioPeak(.1f, 50) >= AdjustAudioPeak(.1f, 100) ||
                            AdjustAudioPeak(0, 100) != 0 || AdjustAudioPeak(1, 100) != 1)
                            throw new InvalidOperationException("The sensitivity control did not adjust and bound the audio gain.");
                        Console.WriteLine("Every effect is categorized once. Music filtering and sensitivity verified.");
                        using (var bitmap = new Bitmap(window.Width, window.Height))
                        {
                            window.DrawToBitmap(bitmap, new Rectangle(0, 0, window.Width, window.Height));
                            bitmap.Save("work/music-filter-test.png");
                        }
                        window.categories.SelectedIndex = (int)EffectCategory.All;
                        window.SelectEffect(2);
                        ((Button)window.palette.Controls[0]).PerformClick();
                        window.brightness.Value = 77;
                        if (window.preview.Effect != 6 || window.preview.Brightness != 77 ||
                            window.preview.Tint.ToArgb() != Colors[0].ToArgb())
                            throw new InvalidOperationException("The preview did not reflect the color and brightness controls.");
                        window.off.PerformClick();
                        if (window.preview.Brightness != 0) throw new InvalidOperationException("Off preview failed.");
                        await Task.Delay(400);
                        if (!window.output.IsActive) throw new InvalidOperationException(window.status.Text);
                        window.read.PerformClick();
                        for (int retry = 0; window.busy && retry < 80; retry++) await Task.Delay(50);
                        if (!window.ready || window.preview.Brightness != before[12]) throw new InvalidOperationException("Undo failed.");
                        window.categories.SelectedIndex = (int)EffectCategory.Interaction;
                        int reactiveCount = Enumerable.Range(KeyboardPreview.Heart, KeyboardPreview.CreativeNames.Length).Count(KeyboardPreview.IsInteractive);
                        if (window.modes.Items.Count != reactiveCount || !window.keyInput.Active || !window.trailLength.Enabled ||
                            !window.speed.Enabled || window.audioSensitivity.Enabled)
                            throw new InvalidOperationException("Interactive category did not enable speed, trail and Raw Input.");
                        window.trailLength.Value = 1300;
                        window.speed.Value = 4;
                        window.brightness.Value = 255;
                        window.PickColor(Color.Lime);
                        window.TriggerLightingKey(39);
                        window.TriggerLightingKey(60);
                        for (int retry = 0; retry < 45; retry++)
                        {
                            var sent = window.output.LastSentFrame;
                            if (window.output.LastSentEffect == KeyboardPreview.KeyRipple && sent != null && sent[39 * 4 + 1] > 0 && sent[60 * 4 + 1] > 0)
                                break;
                            await Task.Delay(25);
                        }
                        var reactive = window.output.LastSentFrame;
                        if (window.preview.TrailMilliseconds != 1300 || window.preview.Speed != 4 || window.trailValue.Text != "1.30s" ||
                            window.output.LastSentEffect != KeyboardPreview.KeyRipple || reactive == null ||
                            reactive[39 * 4 + 1] == 0 || reactive[60 * 4 + 1] == 0 || reactive[39 * 4] != 0)
                            throw new InvalidOperationException("Interactive LED frames were not acknowledged with the requested color.");
                        using (var bitmap = new Bitmap(window.Width, window.Height))
                        {
                            window.DrawToBitmap(bitmap, new Rectangle(0, 0, window.Width, window.Height));
                            bitmap.Save("work/key-interaction-test.png");
                        }
                        window.categories.SelectedIndex = (int)EffectCategory.All;
                        window.SelectEffect(KeyboardPreview.Aurora);
                        if (window.keyInput.Active) throw new InvalidOperationException("Raw Input remained active after leaving the interactive mode.");
                        window.PickColor(Colors[6]);
                        await Task.Delay(300);
                        window.brightness.Value = 96;
                        for (int index = 0; index < KeyboardPreview.CreativeNames.Length; index++)
                        {
                            int effect = KeyboardPreview.Heart + index;
                            window.SelectEffect(effect);
                            if (KeyboardPreview.IsInteractive(effect))
                            {
                                window.TriggerLightingKey(64);
                                var pressed = window.preview.MakeFrame();
                                if (pressed[64 * 4] == 0 && pressed[64 * 4 + 1] == 0 && pressed[64 * 4 + 2] == 0)
                                    throw new InvalidOperationException("Interactive effect did not light its trigger key.");
                            }
                            if (!window.apply.Enabled || window.apply.Text != "保存当前画面" ||
                                window.read.Text != "停止播放" || window.preview.Effect != effect)
                                throw new InvalidOperationException("Creative effect was not selected from the main window.");
                            for (int retry = 0; window.output.LastSentEffect != effect && retry < 60; retry++) await Task.Delay(30);
                            if (window.output.LastSentEffect != effect) throw new InvalidOperationException(window.status.Text);
                            Console.WriteLine("Creative effect {0} acknowledged by keyboard.", index + 1);
                        }
                        window.SelectEffect(KeyboardPreview.Heart);
                        using (var bitmap = new Bitmap(window.Width, window.Height))
                        {
                            window.DrawToBitmap(bitmap, new Rectangle(0, 0, window.Width, window.Height));
                            bitmap.Save("work/preview-test.png");
                        }
                    }
                    catch (Exception error) { failure = error; }
                    finally { window.Close(); }
                };
                Application.Run(window);
            }
            if (failure != null) { Console.Error.WriteLine(failure.GetType().Name + ": " + failure.Message); return 1; }
            using (var device = Keyboard65X.Open())
            {
                var after = device.Read().GetAwaiter().GetResult();
                if (!before.Skip(9).Take(32).SequenceEqual(after.Skip(9).Take(32)))
                    throw new InvalidOperationException("Closing after preview changed keyboard settings.");
            }
            Console.WriteLine("Draft preview, undo and closing without apply verified.");
            return 0;
        }
        if (args.Length == 1 && args[0] == "--dual-test")
        {
            try
            {
                var found = KeyboardFactory.DetectConnected();
                Console.WriteLine("Detected {0} keyboard(s): {1}", found.Count, String.Join(", ", found.Select(m => KeyboardProfile.For(m).Name)));
                if (found.Count < 2) throw new InvalidOperationException("Expected both 65X and Hi75C connected for dual-test.");

                // Test cross-keyboard canvas flow + interactive ripple across custom placements
                var preview = new KeyboardPreview();
                var layout = new DualLayoutSettings();
                layout.ApplyPreset("65-left");
                preview.SetDualMode(true, layout);
                preview.Effect = KeyboardPreview.KeyRipple;
                preview.Speed = 5;
                preview.Brightness = 255;
                preview.PressKey(KeyboardModel.Tannsen65X, 71); // Enter on right edge of 65X
                System.Threading.Thread.Sleep(250);
                var f65 = preview.MakeFrameFor(KeyboardModel.Tannsen65X);
                var f75 = preview.MakeFrameFor(KeyboardModel.LeobogHi75C);
                bool lit65 = f65.Where((v, i) => i % 4 != 3).Any(v => v > 0);
                bool lit75 = f75.Where((v, i) => i % 4 != 3).Any(v => v > 0);
                if (!lit65 || !lit75) throw new InvalidOperationException(String.Format("Cross-keyboard ripple did not reach both boards (65X={0}, Hi75C={1})", lit65, lit75));
                Console.WriteLine("Cross-keyboard ripple verified: pressing Enter on 65X propagated onto Hi75C.");

                // Verify simultaneous live streaming on BOTH real hardware keyboards and clean restore!
                preview.Effect = KeyboardPreview.Aurora;
                var devices = KeyboardFactory.OpenAll();
                var beforeStates = new Dictionary<KeyboardModel, byte[]>();
                try
                {
                    foreach (var d in devices)
                    {
                        var st = d.ReadState().GetAwaiter().GetResult();
                        beforeStates[d.Profile.Model] = (byte[])st.RawState.Clone();
                        Console.WriteLine("Opened {0}: Mode={1} Brightness={2}", d.Profile.Name, st.Mode, st.Brightness);
                    }
                    Task.WhenAll(devices.Select(async d =>
                    {
                        Console.WriteLine("[{0}] StartLive...", d.Profile.ShortName);
                        await d.StartLive().ConfigureAwait(false);
                        Console.WriteLine("[{0}] StartLive OK", d.Profile.ShortName);
                        try
                        {
                            for (int frameIdx = 0; frameIdx < 5; frameIdx++)
                            {
                                var fr = preview.MakeFrameFor(d.Profile.Model);
                                await d.WriteLiveFrame(fr).ConfigureAwait(false);
                                Console.WriteLine("[{0}] Frame {1} OK", d.Profile.ShortName, frameIdx);
                                await Task.Delay(50).ConfigureAwait(false);
                            }
                        }
                        finally
                        {
                            Console.WriteLine("[{0}] StopLive...", d.Profile.ShortName);
                            d.StopLive().GetAwaiter().GetResult();
                            Console.WriteLine("[{0}] StopLive OK", d.Profile.ShortName);
                        }
                    })).GetAwaiter().GetResult();
                    Console.WriteLine("Simultaneous 5-frame dual live stream acknowledged on both keyboards.");
                    foreach (var d in devices)
                    {
                        var after = d.ReadState().GetAwaiter().GetResult();
                        bool same = d.Profile.Model == KeyboardModel.LeobogHi75C
                            ? beforeStates[d.Profile.Model].Skip(8).Take(128).SequenceEqual(after.RawState.Skip(8).Take(128))
                            : beforeStates[d.Profile.Model].Skip(9).Take(32).SequenceEqual(after.RawState.Skip(9).Take(32));
                        if (!same) throw new InvalidOperationException("Restoring config failed for " + d.Profile.Name);
                        Console.WriteLine("Verified {0} onboard configuration restored identically.", d.Profile.Name);
                    }
                }
                finally { foreach (var d in devices) d.Dispose(); }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
        if (args.Length == 1 && args[0] == "--hi75-unit-test")
        {
            try
            {
            var preview = new KeyboardPreview(KeyboardModel.LeobogHi75C);
            preview.VerifyNewAnimations();
            foreach (int id in Enumerable.Range(KeyboardPreview.Heart, KeyboardPreview.CreativeNames.Length))
            {
                preview.Effect = id;
                preview.AudioLevel = KeyboardPreview.UsesAudio(id) ? 0.7f : 0f;
                preview.AudioBeat = KeyboardPreview.UsesAudio(id) ? 0.5f : 0f;
                if (KeyboardPreview.IsInteractive(id)) preview.PressKey(14);
                var f = preview.MakeFrame(true);
                if (f.Length != 504) throw new InvalidOperationException("Hi75C frame size mismatch: " + f.Length);
            }
            foreach (int boardMode in Enumerable.Range(0, KeyboardHi75C.Modes.Length))
            {
                preview.Effect = KeyboardPreview.BoardModeBase + boardMode;
                preview.Tint = Color.DeepSkyBlue;
                var f = preview.MakeFrame(true);
                if (f.Length != 504) throw new InvalidOperationException("Hi75C board mode frame size mismatch");
            }
            var homeKeys = preview.AiZoneLedIndices(new AiStateStyle { Zone = (int)AiLightZone.HomeRow });
            var spaceKeys = preview.AiZoneLedIndices(new AiStateStyle { Zone = (int)AiLightZone.Space });
            var arrowKeys = preview.AiZoneLedIndices(new AiStateStyle { Zone = (int)AiLightZone.EnterAndArrows });
            if (homeKeys.Length != 14 || !homeKeys.Contains(9) || !homeKeys.Contains(81) || !spaceKeys.SequenceEqual(new[] { 35 }) || arrowKeys.Length != 5)
                throw new InvalidOperationException(String.Format("Hi75C AI zones wrong: home={0} space={1} arrows={2}", homeKeys.Length, spaceKeys.Length, arrowKeys.Length));
            var input = new KeyboardInput();
            input.SetModel(KeyboardModel.LeobogHi75C);
            if (input.ApplyScan(0x11, 0) != 14 || input.ApplyScan(0x1E, 0) != 9 || input.ApplyScan(0x39, 0) != 35 ||
                input.ApplyScan(0x48, 2) != 82 || input.ApplyScan(0x53, 2) != 85 || input.ApplyScan(0x4F, 2) != 86 ||
                input.ApplyScan(0x49, 2) != 87 || input.ApplyScan(0x51, 2) != 88)
                throw new InvalidOperationException("Hi75C scancode mapping failed.");
            var p65 = new KeyboardPreview(KeyboardModel.Tannsen65X);
            p65.VerifyNewAnimations();
            if (p65.MakeFrame(true).Length != 436) throw new InvalidOperationException("65X frame size regression");
            Console.WriteLine("All 140 creative effects, 17 Hi75C onboard previews, AI zones, scancodes, and 65X parity passed!");
            return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace); return 1; }
        }
        if (args.Length == 1 && (args[0] == "--read" || args[0] == "--verify" || args[0] == "--live-test"))
        {
            try
            {
                using (var device = KeyboardFactory.Open())
                {
                    var state = device.ReadState().GetAwaiter().GetResult();
                    Console.WriteLine("Device={0} Mode={1} IsBoardStatic={2} Brightness={3} Speed={4} RGB={5:X2}{6:X2}{7:X2}",
                        device.Profile.Name, state.Mode, state.IsBoardStatic, state.Brightness, state.Speed,
                        state.Color.R, state.Color.G, state.Color.B);
                    if (args[0] == "--verify")
                    {
                        var k65 = device as Keyboard65X;
                        if (k65 != null) k65.VerifyLighting().GetAwaiter().GetResult();
                        else
                        {
                            var savedMode = state.IsBoardStatic ? device.Profile.BoardStaticModeId : state.Mode;
                            try
                            {
                                var changed = device.SetState(0, 255, null, Color.FromArgb(25, 121, 190)).GetAwaiter().GetResult();
                                Console.WriteLine("Verified static mode {0}, brightness {1}, RGB {2:X2}{3:X2}{4:X2}",
                                    changed.Mode, changed.Brightness, changed.Color.R, changed.Color.G, changed.Color.B);
                            }
                            finally
                            {
                                device.SetState(savedMode, state.Brightness, state.Speed, state.UsesPaletteColor ? (Color?)state.Color : null).GetAwaiter().GetResult();
                            }
                            var restored = device.ReadState().GetAwaiter().GetResult();
                            Console.WriteLine("Restored Mode={0} Brightness={1} Speed={2}", restored.Mode, restored.Brightness, restored.Speed);
                        }
                    }
                    if (args[0] == "--live-test")
                    {
                        var k65 = device as Keyboard65X;
                        if (k65 != null) k65.VerifyLive();
                        else
                        {
                            var beforeRaw = (byte[])state.RawState.Clone();
                            var preview = new KeyboardPreview(device.Profile.Model) { Effect = KeyboardPreview.Aurora, Brightness = 180 };
                            var frame = preview.MakeFrame();
                            var watch = Stopwatch.StartNew();
                            try
                            {
                                device.StartLive().GetAwaiter().GetResult();
                                device.WriteLiveFrame(frame).GetAwaiter().GetResult();
                                Console.WriteLine("{0} RAM frame ({1} bytes) acknowledged after {2}ms",
                                    device.Profile.ShortName, frame.Length, watch.ElapsedMilliseconds);
                            }
                            finally { device.StopLive().GetAwaiter().GetResult(); }
                            var after = device.ReadState().GetAwaiter().GetResult();
                            if (!beforeRaw.Skip(8).Take(128).SequenceEqual(after.RawState.Skip(8).Take(128)))
                                throw new IOException("Restoring the saved Hi75C configuration after live mode failed.");
                            Console.WriteLine("Saved Hi75C configuration unchanged after leaving live mode.");
                        }
                    }
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
#endif
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using (var singleton = new Mutex(true, @"Local\Tannsen65XLightingPanel", out first))
        {
            if (first) Application.Run(new LightingWindow());
            else MessageBox.Show("键盘灯光面板已经打开。", "键盘灯光");
        }
        return 0;
    }
}
