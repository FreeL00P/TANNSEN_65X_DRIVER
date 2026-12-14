using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Drawing;
using System.Xml.Serialization;
using Microsoft.Win32;

public sealed class MusicSwitchSettings
{
    public bool Enabled;
    public string DefaultEffect = "board";
    public string MusicEffect = "effect:22";
    public List<MusicApp> Apps = new List<MusicApp>();

    internal static MusicSwitchSettings Load(string path)
    {
        if (!File.Exists(path)) return new MusicSwitchSettings();
        using (var input = File.OpenRead(path))
        {
            var settings = (MusicSwitchSettings)new XmlSerializer(typeof(MusicSwitchSettings)).Deserialize(input);
            settings.Apps = settings.Apps.Where(app => app != null && !String.IsNullOrWhiteSpace(app.Path)).ToList();
            return settings;
        }
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = File.Create(temp)) new XmlSerializer(typeof(MusicSwitchSettings)).Serialize(output, this);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

public sealed class MusicApp
{
    public string Name;
    public string Path;
    public bool Enabled = true;
    public override string ToString() { return Name + "  (" + System.IO.Path.GetFileName(Path) + ")"; }

    internal bool Matches(string executable)
    {
        return Enabled && String.Equals(System.IO.Path.IsPathRooted(Path) ? executable : System.IO.Path.GetFileName(executable),
            Path, StringComparison.OrdinalIgnoreCase);
    }
}

internal static class MusicAppDiscovery
{
    private static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "Spotify.exe", "Spotify" }, { "AppleMusic.exe", "Apple Music" },
        { "cloudmusic.exe", "网易云音乐" }, { "QQMusic.exe", "QQ 音乐" },
        { "KuGou.exe", "酷狗音乐" }, { "KwMusic.exe", "酷我音乐" },
        { "foobar2000.exe", "foobar2000" }, { "MusicBee.exe", "MusicBee" }, { "AIMP.exe", "AIMP" },
        { "iTunes.exe", "iTunes" }, { "TIDAL.exe", "TIDAL" }, { "Deezer.exe", "Deezer" },
        { "Amazon Music.exe", "Amazon Music" }, { "vlc.exe", "VLC" }, { "wmplayer.exe", "Windows Media Player" },
        { "Microsoft.Media.Player.exe", "Windows 媒体播放器" }, { "PotPlayerMini64.exe", "PotPlayer" },
        { "PotPlayerMini.exe", "PotPlayer" }, { "clementine.exe", "Clementine" }, { "strawberry.exe", "Strawberry" },
        { "winamp.exe", "Winamp" }, { "MediaMonkey.exe", "MediaMonkey" }, { "Dopamine.exe", "Dopamine" },
        { "YesPlayMusic.exe", "YesPlayMusic" }, { "lx-music-desktop.exe", "洛雪音乐助手" }
    };
    private static readonly Dictionary<string, string> StoreApps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "SpotifyAB.SpotifyMusic", "Spotify.exe" }, { "AppleInc.AppleMusicWin", "AppleMusic.exe" },
        { "Microsoft.ZuneMusic", "Microsoft.Media.Player.exe" }
    };

    internal static List<MusicApp> Scan()
    {
        var found = new Dictionary<string, MusicApp>(StringComparer.OrdinalIgnoreCase);
        Action<string, bool> add = (path, isStore) =>
        {
            if (String.IsNullOrWhiteSpace(path)) return;
            string name;
            if (!Known.TryGetValue(System.IO.Path.GetFileName(path), out name)) return;
            if (!isStore && !File.Exists(path)) return;
            if (isStore) path = System.IO.Path.GetFileName(path);
            found[path] = new MusicApp { Path = path, Name = name };
        };

        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (!Known.ContainsKey(process.ProcessName + ".exe")) continue;
                    string path = AppAudioMeter.GetExecutable((uint)process.Id);
                    add(path, path != null && path.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0);
                }
                catch (InvalidOperationException) { }
            }
        }

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        using (var root = RegistryKey.OpenBaseKey(hive, view))
        {
            using (var paths = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths"))
                if (paths != null)
                    foreach (string exe in Known.Keys)
                    using (var app = paths.OpenSubKey(exe))
                        if (app != null) add(CommandPath(app.GetValue("") as string), false);

            using (var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                if (uninstall != null)
                    foreach (string key in uninstall.GetSubKeyNames())
                    using (var app = uninstall.OpenSubKey(key))
                    {
                        if (app == null) continue;
                        var label = app.GetValue("DisplayName") as string ?? "";
                        var icon = CommandPath(app.GetValue("DisplayIcon") as string);
                        add(icon, false);
                        var folder = (app.GetValue("InstallLocation") as string ?? "").Trim().Trim('"');
                        if (!Directory.Exists(folder)) continue;
                        foreach (var entry in Known.Where(entry => label.IndexOf(entry.Value, StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            add(System.IO.Path.Combine(folder, entry.Key), false);
                            add(System.IO.Path.Combine(folder, "bin", entry.Key), false);
                            add(System.IO.Path.Combine(folder, "Application", entry.Key), false);
                        }
                    }

        }

        using (var apps = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
            if (apps != null)
                foreach (string package in apps.GetSubKeyNames())
                    foreach (var entry in StoreApps)
                        if (package.StartsWith(entry.Key + "_", StringComparison.OrdinalIgnoreCase)) add(entry.Value, true);

        foreach (var folder in new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spotify"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "TIDAL"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "YesPlayMusic"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "lx-music-desktop")
        })
            foreach (string exe in Known.Keys) add(Path.Combine(folder, exe), false);
        return found.Values.Where(app => !System.IO.Path.IsPathRooted(app.Path) ||
                !found.ContainsKey(System.IO.Path.GetFileName(app.Path)))
            .OrderBy(app => app.Name).ThenBy(app => app.Path).ToList();
    }

    private static string CommandPath(string value)
    {
        if (String.IsNullOrWhiteSpace(value)) return null;
        value = Environment.ExpandEnvironmentVariables(value.Trim());
        int end = value.StartsWith("\"") ? value.IndexOf('"', 1) : -1;
        if (end > 0) return value.Substring(1, end - 1);
        int extension = value.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return extension >= 0 ? value.Substring(0, extension + 4) : null;
    }
}

internal sealed class MusicSwitchDialog : Form
{
    private readonly CheckedListBox apps = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true };
    private readonly CheckBox enabled = new CheckBox { Text = "音乐软件播放时自动切换灯效", AutoSize = true };
    private readonly ComboBox fallback = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox music = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label notice = new Label { AutoSize = true, Dock = DockStyle.Fill };
    internal MusicSwitchSettings Settings { get; private set; }

    internal MusicSwitchDialog(MusicSwitchSettings settings, IEnumerable<KeyValuePair<string, string>> defaultEffects,
        IEnumerable<KeyValuePair<string, string>> musicEffects)
    {
        Text = "音乐自动切换";
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Microsoft YaHei UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(570, 440);
        MinimumSize = new Size(525, 405);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 2, RowCount = 8 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 103));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (int height in new[] { 32, 38, 38, 25 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (int height in new[] { 40, 42, 40 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        Controls.Add(layout);
        enabled.Checked = settings.Enabled;
        AddFull(layout, enabled, 0);
        layout.Controls.Add(new Label { Text = "默认灯效", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
        layout.Controls.Add(new Label { Text = "播放时灯效", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 2);
        FillChoices(fallback, defaultEffects, settings.DefaultEffect);
        FillChoices(music, musicEffects, settings.MusicEffect);
        layout.Controls.Add(fallback, 1, 1);
        layout.Controls.Add(music, 1, 2);
        AddFull(layout, new Label { Text = "勾选要监听的音乐软件", AutoSize = true }, 3);
        AddFull(layout, apps, 4);
        foreach (var app in settings.Apps) apps.Items.Add(app, app.Enabled);
        var tools = new FlowLayoutPanel { Dock = DockStyle.Fill };
        var scan = new Button { Text = "识别已安装软件", AutoSize = true };
        var add = new Button { Text = "添加程序…", AutoSize = true };
        var remove = new Button { Text = "移除选中软件", AutoSize = true };
        tools.Controls.AddRange(new Control[] { scan, add, remove });
        AddFull(layout, tools, 5);
        notice.Text = "勾选的软件有声音时才切换。暂停或静音约 3 秒后恢复默认灯效。";
        AddFull(layout, notice, 6);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var save = new Button { Text = "保存", AutoSize = true };
        var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
        actions.Controls.AddRange(new Control[] { save, cancel });
        AddFull(layout, actions, 7);
        AcceptButton = save;
        CancelButton = cancel;
        LightingTheme.StyleDialog(this, save);
        scan.Click += async delegate
        {
            scan.Enabled = false;
            try
            {
                var detected = await System.Threading.Tasks.Task.Run(() => MusicAppDiscovery.Scan());
                if (IsDisposed) return;
                int added = detected.Count(app => AddApp(app, true));
                notice.Text = "识别到 " + detected.Count + " 个播放器，新增 " + added + " 项。";
            }
            catch (Exception error) { if (!IsDisposed) notice.Text = "识别失败：" + error.Message; }
            finally { if (!IsDisposed) scan.Enabled = true; }
        };
        if (settings.Apps.Count == 0) Shown += delegate { scan.PerformClick(); };
        add.Click += delegate
        {
            using (var picker = new OpenFileDialog { Filter = "可执行程序 (*.exe)|*.exe", CheckFileExists = true })
            if (picker.ShowDialog(this) == DialogResult.OK)
            {
                string name = FileVersionInfo.GetVersionInfo(picker.FileName).FileDescription;
                AddApp(new MusicApp { Path = picker.FileName, Name = String.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(picker.FileName) : name }, true);
            }
        };
        remove.Click += delegate { if (apps.SelectedIndex >= 0) apps.Items.RemoveAt(apps.SelectedIndex); };
        save.Click += delegate
        {
            if (enabled.Checked && apps.CheckedItems.Count == 0) { notice.Text = "请先添加或勾选至少一个音乐软件。"; return; }
            Settings = new MusicSwitchSettings
            {
                Enabled = enabled.Checked,
                DefaultEffect = ((KeyValuePair<string, string>)fallback.SelectedItem).Key,
                MusicEffect = ((KeyValuePair<string, string>)music.SelectedItem).Key,
                Apps = apps.Items.Cast<MusicApp>().Select((app, index) =>
                    new MusicApp { Name = app.Name, Path = app.Path, Enabled = apps.GetItemChecked(index) }).ToList()
            };
            DialogResult = DialogResult.OK;
        };
    }

    private bool AddApp(MusicApp app, bool check)
    {
        if (apps.Items.Cast<MusicApp>().Any(item => String.Equals(item.Path, app.Path, StringComparison.OrdinalIgnoreCase))) return false;
        apps.Items.Add(app, check);
        return true;
    }

    private static void FillChoices(ComboBox box, IEnumerable<KeyValuePair<string, string>> items, string key)
    {
        box.DisplayMember = "Value";
        var choices = items.ToArray();
        box.Items.AddRange(choices.Cast<object>().ToArray());
        box.SelectedIndex = Math.Max(0, Array.FindIndex(choices, item => item.Key == key));
    }

    private static void AddFull(TableLayoutPanel layout, Control control, int row)
    {
        layout.Controls.Add(control, 0, row);
        layout.SetColumnSpan(control, 2);
    }
}

internal static class AppAudioMeter
{
    internal static float Sample(MusicApp[] apps)
    {
        float peak = 0;
        var endpoints = (IEndpoints)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        IEndpointCollection devices = null;
        try
        {
            Marshal.ThrowExceptionForHR(endpoints.EnumAudioEndpoints(0, 1, out devices));
            uint count;
            Marshal.ThrowExceptionForHR(devices.GetCount(out count));
            var paths = new Dictionary<uint, string>();
            for (uint index = 0; index < count; index++)
            {
                IEndpoint endpoint;
                if (devices.Item(index, out endpoint) < 0) continue;
                try { peak = Math.Max(peak, SampleEndpoint(endpoint, apps, paths)); }
                catch (COMException) { }
                catch (InvalidComObjectException) { }
                finally { Marshal.ReleaseComObject(endpoint); }
            }
            return peak;
        }
        finally
        {
            if (devices != null) Marshal.ReleaseComObject(devices);
            Marshal.ReleaseComObject(endpoints);
        }
    }

    private static float SampleEndpoint(IEndpoint endpoint, MusicApp[] apps, Dictionary<uint, string> paths)
    {
        var iid = typeof(ISessionManager).GUID;
        object instance;
        if (endpoint.Activate(ref iid, 23, IntPtr.Zero, out instance) < 0) return 0;
        ISessionList list = null;
        float peak = 0;
        try
        {
            if (((ISessionManager)instance).GetSessionEnumerator(out list) < 0) return 0;
            int count;
            if (list.GetCount(out count) < 0) return 0;
            for (int index = 0; index < count; index++)
            {
                ISession session;
                if (list.GetSession(index, out session) < 0) continue;
                try
                {
                    int state;
                    uint pid;
                    if (session.GetState(out state) < 0 || state != 1 || session.GetProcessId(out pid) < 0 || pid == 0) continue;
                    var meter = session as IMeter;
                    float level;
                    if (meter == null || meter.GetPeakValue(out level) < 0 || level <= 0) continue;
                    var volume = session as ISessionVolume;
                    bool muted;
                    float gain;
                    if (volume != null && ((volume.GetMute(out muted) >= 0 && muted) ||
                        (volume.GetMasterVolume(out gain) >= 0 && gain <= 0))) continue;
                    string executable;
                    if (!paths.TryGetValue(pid, out executable)) paths[pid] = executable = GetExecutable(pid);
                    if (executable != null && Array.Exists(apps, app => app.Matches(executable))) peak = Math.Max(peak, level);
                }
                finally { Marshal.ReleaseComObject(session); }
            }
            return peak;
        }
        finally
        {
            if (list != null) Marshal.ReleaseComObject(list);
            Marshal.ReleaseComObject(instance);
        }
    }

    internal static string GetExecutable(uint pid)
    {
        IntPtr process = OpenProcess(0x1000, false, pid);
        if (process == IntPtr.Zero) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            int size = buffer.Capacity;
            return QueryFullProcessImageName(process, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally { CloseHandle(process); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpoints
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IEndpointCollection endpoints);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpointCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IEndpoint endpoint);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpoint
    {
        [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionManager
    {
        [PreserveSig] int GetAudioSessionControl();
        [PreserveSig] int GetSimpleAudioVolume();
        [PreserveSig] int GetSessionEnumerator(out ISessionList sessions);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionList
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out ISession session);
    }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISession
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName();
        [PreserveSig] int SetDisplayName();
        [PreserveSig] int GetIconPath();
        [PreserveSig] int SetIconPath();
        [PreserveSig] int GetGroupingParam();
        [PreserveSig] int SetGroupingParam();
        [PreserveSig] int RegisterAudioSessionNotification();
        [PreserveSig] int UnregisterAudioSessionNotification();
        [PreserveSig] int GetSessionIdentifier();
        [PreserveSig] int GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint pid);
    }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMeter
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionVolume
    {
        [PreserveSig] int SetMasterVolume();
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute();
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
