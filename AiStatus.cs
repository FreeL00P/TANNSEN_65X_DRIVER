using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal enum AiPhase { Idle, Thinking, Running, Waiting, Typing, Finished }
internal enum AiAction { Think, StartTool, EndTool, Wait, Finish, Cancel, Close, WaitForChoice, ChoiceResolved }

internal sealed class AiSignal
{
    internal string Client, Session, Tool, ToolName;
    internal AiAction Action;

    internal static readonly string[] Clients = { "codex", "zcode", "gemini" };
    internal static string DisplayName(string client)
    {
        switch (client)
        {
            case "codex": return "Codex";
            case "zcode": return "ZCode";
            case "gemini": return "Gemini";
            default: return "";
        }
    }

    internal static string DisplayPhase(AiPhase phase)
    {
        switch (phase)
        {
            case AiPhase.Thinking: return "思考中";
            case AiPhase.Running: return "执行中";
            case AiPhase.Waiting: return "待用户选择";
            case AiPhase.Typing: return "用户输入中";
            case AiPhase.Finished: return "执行完毕";
            default: return "等待客户端事件";
        }
    }

    internal static AiSignal FromHook(string client, string name, Dictionary<string, object> input)
    {
        if (!Clients.Contains(client) || !AiHookConfig.EventNames(client).Contains(name) || input == null) return null;
        string tool = Read(input, "tool_name") ?? Read(input, "toolName") ?? "";
        switch (name)
        {
            case "Notification":
                if (Read(input, "notification_type") != "ToolPermission") return null;
                object raw;
                var detail = input.TryGetValue("details", out raw) ? raw as Dictionary<string, object> : null;
                if (detail != null) tool = Read(detail, "tool_name") ?? Read(detail, "toolName") ?? tool;
                break;
        }
        AiAction action;
        switch (name)
        {
            case "UserPromptSubmit": case "BeforeAgent": case "PreModelRequest": case "BeforeModel":
                action = AiAction.Think;
                break;
            case "PreToolUse": case "BeforeTool":
                bool asks = tool.IndexOf("request_user_input", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tool.Equals("AskUserQuestion", StringComparison.OrdinalIgnoreCase) ||
                    tool.Equals("ask_user", StringComparison.OrdinalIgnoreCase);
                action = asks ? AiAction.Wait : AiAction.StartTool;
                break;
            case "PostToolUseFailure":
                object interrupted;
                action = input.TryGetValue("is_interrupt", out interrupted) && Object.Equals(interrupted, true) ?
                    AiAction.Cancel : AiAction.EndTool;
                break;
            case "PostToolUse": case "AfterTool":
                action = AiAction.EndTool;
                break;
            case "PermissionRequest": case "Notification":
                action = AiAction.Wait;
                break;
            case "Stop": case "AfterAgent":
                action = AiAction.Finish;
                break;
            case "Interrupt":
                action = AiAction.Cancel;
                break;
            case "SessionEnd":
                action = AiAction.Close;
                break;
            default:
                return null;
        }
        string session = Read(input, "session_id") ?? Read(input, "sessionId");
        if (String.IsNullOrWhiteSpace(session)) return null;
        string toolId = Read(input, "tool_use_id") ?? Read(input, "toolUseId") ?? tool;
        return new AiSignal { Client = client, Session = Digest(session), Tool = Digest(toolId),
            ToolName = tool.Length == 0 ? "" : Digest(tool), Action = action };
    }

    private static string Read(Dictionary<string, object> input, string key)
    {
        object value;
        return input.TryGetValue(key, out value) ? value as string : null;
    }

    private static string Digest(string value)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value)), 0, 12).Replace("-", "");
    }

    internal static AiSignal FromLocalCodex(string session, AiAction action)
    {
        return new AiSignal { Client = "codex", Session = Digest(session), Tool = "", ToolName = "", Action = action };
    }

    internal byte[] Encode() { return Encoding.ASCII.GetBytes(Client + "|" + Session + "|" + Tool + "|" + ToolName + "|" + Action); }

    internal static AiSignal Decode(byte[] bytes, int length)
    {
        var parts = Encoding.ASCII.GetString(bytes, 0, length).Split('|');
        AiAction action;
        if (parts.Length != 5 || !Clients.Contains(parts[0]) || !IsDigest(parts[1]) || !IsDigest(parts[2]) ||
            parts[3].Length > 0 && !IsDigest(parts[3]) ||
            !Enum.TryParse(parts[4], out action) || !Enum.IsDefined(typeof(AiAction), action)) return null;
        return new AiSignal { Client = parts[0], Session = parts[1], Tool = parts[2], ToolName = parts[3], Action = action };
    }

    private static bool IsDigest(string value)
    {
        return value.Length == 24 && value.All(c => c >= '0' && c <= '9' || c >= 'A' && c <= 'F');
    }

    internal static void Relay(string client, string eventName)
    {
        try
        {
            using (var pipe = new NamedPipeClientStream(".", AiSignalPipe.PipeName, PipeDirection.Out))
            {
                var json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                var line = new StringBuilder();
                using (var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)))
                {
                    var page = new char[4096];
                    int size;
                    while ((size = input.Read(page, 0, page.Length)) > 0)
                    {
                        if (line.Length + size > json.MaxJsonLength) return;
                        line.Append(page, 0, size);
                    }
                }
                var signal = FromHook(client, eventName, json.Deserialize<Dictionary<string, object>>(line.ToString()));
                if (signal == null) return;
                // If the panel is closed or AI mode is off, the callback has nothing to do.
                try { pipe.Connect(180); }
                catch (TimeoutException) { return; }
                byte[] message = signal.Encode();
                pipe.WriteByte((byte)message.Length);
                pipe.Write(message, 0, message.Length);
                pipe.Flush();
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
    }
}

internal sealed class AiSignalPipe : IDisposable
{
    private readonly NamedPipeServerStream pipe;
    private readonly ConcurrentQueue<AiSignal> signals = new ConcurrentQueue<AiSignal>();
    internal static string PipeName
    {
        get
        {
            using (var identity = WindowsIdentity.GetCurrent())
                return "Tannsen65X.AI." + identity.User.Value + "." + Process.GetCurrentProcess().SessionId;
        }
    }

    internal AiSignalPipe()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        using (var identity = WindowsIdentity.GetCurrent())
            security.AddAccessRule(new PipeAccessRule(identity.User, PipeAccessRights.FullControl, AccessControlType.Allow));
        pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 256, 256, security);
        Task.Run((Action)Listen);
    }

    internal bool TryRead(out AiSignal signal) { return signals.TryDequeue(out signal); }

    private void Listen()
    {
        var message = new byte[128];
        while (true)
        {
            try
            {
                pipe.WaitForConnection();
                if (pipe.IsConnected)
                {
                    int length = pipe.ReadByte();
                    int size = 0;
                    while (length > 0 && length <= message.Length && size < length)
                    {
                        int read = pipe.Read(message, size, length - size);
                        if (read == 0) break;
                        size += read;
                    }
                    if (size > 0 && size == length)
                    {
                        var signal = AiSignal.Decode(message, size);
                        if (signal != null && signals.Count < 256) signals.Enqueue(signal);
                    }
                }
            }
            catch (ObjectDisposedException) { return; }
            catch (IOException) { }
            finally
            {
                try { if (pipe.IsConnected) pipe.Disconnect(); }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
                catch (IOException) { }
            }
        }
    }

    public void Dispose() { pipe.Dispose(); }
}

internal sealed class AiActivity
{
    private sealed class SessionState
    {
        internal readonly Dictionary<string, int> Tools = new Dictionary<string, int>(StringComparer.Ordinal);
        internal string Client;
        internal DateTime Updated;
        internal AiPhase Phase;
        internal string PendingTool;
        internal bool ChoicePending;
    }

    private readonly Dictionary<string, SessionState> sessions = new Dictionary<string, SessionState>(StringComparer.Ordinal);

    internal void Apply(AiSignal signal, DateTime now)
    {
        string id = signal.Client + signal.Session;
        SessionState state;
        if (signal.Action == AiAction.Close)
        {
            if (sessions.TryGetValue(id, out state) && state.Phase != AiPhase.Finished) sessions.Remove(id);
            return;
        }
        if (signal.Action == AiAction.Cancel) { sessions.Remove(id); return; }
        if (!sessions.TryGetValue(id, out state))
            sessions[id] = state = new SessionState { Client = signal.Client };
        state.Updated = now;
        switch (signal.Action)
        {
            case AiAction.Think:
                state.PendingTool = null;
                state.Phase = state.Tools.Count == 0 ? AiPhase.Thinking : AiPhase.Running;
                break;
            case AiAction.StartTool:
                int count;
                state.Tools.TryGetValue(signal.Tool, out count);
                state.Tools[signal.Tool] = count + 1;
                if (PendingMatches(state, signal)) state.PendingTool = null;
                state.Phase = state.PendingTool == null ? AiPhase.Running : AiPhase.Waiting;
                break;
            case AiAction.EndTool:
                int matching;
                if (state.Tools.TryGetValue(signal.Tool, out matching) && matching > 1)
                    state.Tools[signal.Tool] = matching - 1;
                else state.Tools.Remove(signal.Tool);
                if (PendingMatches(state, signal) || state.Tools.Count == 0) state.PendingTool = null;
                state.Phase = state.PendingTool != null ? AiPhase.Waiting :
                    state.Tools.Count == 0 ? AiPhase.Thinking : AiPhase.Running;
                break;
            case AiAction.Wait:
                state.PendingTool = signal.ToolName.Length == 0 ? "" : signal.Tool;
                state.Phase = AiPhase.Waiting;
                break;
            case AiAction.WaitForChoice:
                state.ChoicePending = true;
                if (state.Phase == AiPhase.Idle || state.Phase == AiPhase.Finished) state.Phase = AiPhase.Thinking;
                break;
            case AiAction.ChoiceResolved:
                state.ChoicePending = false;
                state.PendingTool = null;
                state.Phase = state.Tools.Count == 0 ? AiPhase.Thinking : AiPhase.Running;
                break;
            case AiAction.Finish:
                state.ChoicePending = false;
                state.PendingTool = null;
                state.Tools.Clear();
                state.Phase = AiPhase.Finished;
                break;
        }
    }

    private static bool PendingMatches(SessionState state, AiSignal signal)
    {
        return state.PendingTool != null && (state.PendingTool.Length == 0 ||
            state.PendingTool == signal.Tool || state.PendingTool == signal.ToolName);
    }

    internal AiPhase Current(DateTime now, out string client)
    {
        var expired = sessions.Where(item => (now - item.Value.Updated).TotalSeconds >
            (item.Value.Phase == AiPhase.Finished ? 4.5 : 3600)).Select(item => item.Key).ToArray();
        foreach (var key in expired) sessions.Remove(key);
        var state = sessions.Values.OrderByDescending(item => Priority(DisplayPhase(item))).ThenByDescending(item => item.Updated).FirstOrDefault();
        client = state == null ? null : state.Client;
        return state == null ? AiPhase.Idle : DisplayPhase(state);
    }

    private static AiPhase DisplayPhase(SessionState state) { return state.ChoicePending ? AiPhase.Waiting : state.Phase; }

    private static int Priority(AiPhase phase)
    {
        switch (phase)
        {
            case AiPhase.Waiting: return 4;
            case AiPhase.Running: return 3;
            case AiPhase.Thinking: return 2;
            case AiPhase.Finished: return 1;
            default: return 0;
        }
    }
}
internal static class AiHookConfig
{
    internal static string BridgePath
    {
        get { return Path.Combine(Path.GetDirectoryName(EffectLibrary.DefaultPath), "ai-bridge-v1.exe"); }
    }

    internal static IEnumerable<string> EventNames(string client)
    {
        switch (client)
        {
            case "codex": return new[] { "UserPromptSubmit", "PreModelRequest", "PreToolUse", "PostToolUse", "PermissionRequest", "Stop", "Interrupt", "SessionEnd" };
            case "zcode": return new[] { "UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure", "PermissionRequest", "Stop" };
            case "gemini": return new[] { "BeforeAgent", "BeforeModel", "BeforeTool", "AfterTool", "Notification", "AfterAgent", "SessionEnd" };
            default: throw new ArgumentException("Unsupported client", "client");
        }
    }

    internal static string ConfigPath(string client)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        switch (client)
        {
            case "codex":
                string codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
                return Path.Combine(String.IsNullOrWhiteSpace(codexHome) ? Path.Combine(home, ".codex") : codexHome, "hooks.json");
            case "zcode": return Path.Combine(home, ".zcode", "cli", "config.json");
            case "gemini":
                string geminiHome = Environment.GetEnvironmentVariable("GEMINI_CLI_HOME");
                return Path.Combine(String.IsNullOrWhiteSpace(geminiHome) ? home : geminiHome, ".gemini", "settings.json");
            default: throw new ArgumentException("Unsupported client", "client");
        }
    }

    internal static void Install(string client)
    {
        string bridge = BridgePath;
        Directory.CreateDirectory(Path.GetDirectoryName(bridge));
        string application = Application.ExecutablePath;
        if (!String.Equals(application, bridge, StringComparison.OrdinalIgnoreCase))
        {
            string temp = bridge + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(application, temp);
                if (File.Exists(bridge)) File.Replace(temp, bridge, null);
                else File.Move(temp, bridge);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        Update(client, ConfigPath(client), bridge, true);
    }

    internal static void Update(string client, string path, string bridge, bool install)
    {
        if (!install && !File.Exists(path)) return;
        var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        var existing = File.Exists(path) ? File.ReadAllText(path) : "{}";
        var config = serializer.Deserialize<Dictionary<string, object>>(existing);
        if (config == null) throw new InvalidDataException("客户端配置需要是 JSON 对象。");
        var hooks = Map(config, "hooks", install);
        if (hooks == null) return;
        var events = client == "zcode" ? Map(hooks, "events", install) : hooks;
        if (events == null) return;
        if (install && client == "zcode" && (!hooks.ContainsKey("enabled") || events.Count == 0))
            hooks["enabled"] = true;
        bool changed = install;
        foreach (string name in EventNames(client))
        {
            object value;
            var groups = events.TryGetValue(name, out value) ? value as System.Collections.IList : new object[0];
            if (groups == null) throw new InvalidDataException(name + " 的 Hook 配置需要是数组。");
            var keep = new List<object>();
            foreach (object group in groups)
            {
                var map = group as Dictionary<string, object>;
                object raw;
                if (map == null || !map.TryGetValue("hooks", out raw) || !(raw is System.Collections.IList))
                {
                    keep.Add(group);
                    continue;
                }
                var handlers = ((System.Collections.IList)raw).Cast<object>().Where(hook => !IsManaged(hook, client, bridge)).ToArray();
                if (handlers.Length != ((System.Collections.IList)raw).Count)
                {
                    changed = true;
                    if (handlers.Length == 0) continue;
                    map["hooks"] = handlers;
                }
                keep.Add(map);
            }
            if (install)
            {
                var handler = new Dictionary<string, object>();
                if (client == "zcode")
                {
                    handler["type"] = "process";
                    handler["command"] = bridge;
                    handler["args"] = new[] { "--ai-event", client, name };
                    handler["timeoutMs"] = 2500;
                }
                else
                {
                    handler["type"] = "command";
                    handler["command"] = ShellCommand(client, name, bridge);
                    handler["timeout"] = client == "gemini" ? 2500 : 3;
                    if (client == "gemini") handler["name"] = "tannsen-65x-ai";
                }
                keep.Add(new Dictionary<string, object> { { "hooks", new[] { handler } } });
            }
            if (keep.Count == 0) events.Remove(name);
            else events[name] = keep.ToArray();
        }
        if (!changed) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(staging, PrettyJson(serializer, config, 0) + Environment.NewLine, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                if (!String.Equals(File.ReadAllText(path), existing, StringComparison.Ordinal))
                    throw new IOException("客户端配置刚刚被修改，请重新连接。");
                string backup = path + ".65x-hooks.bak";
                File.Replace(staging, path, File.Exists(backup) ? null : backup);
            }
            else File.Move(staging, path);
        }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }

    internal static string ShellCommand(string client, string name, string bridge = null)
    {
        // A cmd built-in at the beginning makes this work for /C runners even when
        // the user's AppData path contains spaces. START /WAIT preserves the hook lifetime.
        string executable = bridge ?? @"%LOCALAPPDATA%\Tannsen65XLighting\ai-bridge-v1.exe";
        return "@for %I in (\"" + executable + "\") do @start \"\" /b /wait \"%~fI\" --ai-event " + client + " " + name;
    }

    private static bool IsManaged(object entry, string client, string bridge)
    {
        var hook = entry as Dictionary<string, object>;
        object command;
        if (hook == null || !hook.TryGetValue("command", out command)) return false;
        string text = command as string ?? "";
        if (client != "zcode") return EventNames(client).Any(name =>
            text == ShellCommand(client, name) || text == ShellCommand(client, name, bridge));
        object args;
        return String.Equals(text, bridge, StringComparison.OrdinalIgnoreCase) && hook.TryGetValue("args", out args) &&
            args is System.Collections.IList && ((System.Collections.IList)args).Cast<object>().Take(2)
                .SequenceEqual(new object[] { "--ai-event", client });
    }

    private static Dictionary<string, object> Map(Dictionary<string, object> parent, string key, bool create)
    {
        object value;
        if (!parent.TryGetValue(key, out value))
        {
            if (!create) return null;
            var result = new Dictionary<string, object>();
            parent[key] = result;
            return result;
        }
        var map = value as Dictionary<string, object>;
        if (map == null) throw new InvalidDataException(key + " 配置需要是 JSON 对象。");
        return map;
    }

    private static string PrettyJson(JavaScriptSerializer serializer, object value, int depth)
    {
        var map = value as Dictionary<string, object>;
        var list = value as System.Collections.IList;
        if (map == null && list == null) return serializer.Serialize(value);
        var items = map != null
            ? map.Select(pair => serializer.Serialize(pair.Key) + ": " + PrettyJson(serializer, pair.Value, depth + 1)).ToArray()
            : list.Cast<object>().Select(item => PrettyJson(serializer, item, depth + 1)).ToArray();
        string open = map == null ? "[" : "{";
        string close = map == null ? "]" : "}";
        if (items.Length == 0) return open + close;
        string indent = new string(' ', (depth + 1) * 2);
        return open + "\n" + indent + String.Join(",\n" + indent, items) + "\n" + new string(' ', depth * 2) + close;
    }
}

internal sealed partial class AiStatusDialog : Form
{
    internal const string LightLegend = "在「AI 状态灯」中编辑各状态的动画、颜色和亮区。";
    private readonly Label note = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly CheckBox enabled, typing, codexTurns, autoFollow;
    internal bool EnabledMode { get { return enabled.Checked; } }
    internal bool AutoFollowClients { get { return autoFollow.Checked; } }
    internal bool DetectTyping { get { return typing.Checked; } }
    internal bool DetectCodexTurns { get { return codexTurns.Checked; } }

    internal AiStatusDialog(bool active, bool detectTyping, bool detectCodexTurns, AiLightProfile profile, AiPhase currentPhase, KeyboardModel model = KeyboardModel.Tannsen65X)
    {
        effectPreview.SetModel(model);
        Text = "AI 状态灯";
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Microsoft YaHei UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(670, 585);
        MinimumSize = new Size(650, 590);
        Draft = profile.Copy();
        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 2 };
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        Controls.Add(shell);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var effects = new TabPage("灯效编辑");
        var connections = new TabPage("客户端连接");
        tabs.TabPages.AddRange(new[] { effects, connections });
        shell.Controls.Add(tabs, 0, 0);
        effects.Controls.Add(BuildEffectsPage(currentPhase));
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 10 };
        foreach (int h in new[] { 32, 34, 34, 34, 44, 44, 44, 39, 48 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        connections.Controls.Add(layout);
        enabled = new CheckBox { Text = "手动保持 AI 状态灯开启", Checked = active, AutoSize = true };
        autoFollow = new CheckBox { Text = "跟随 AI 客户端启动和退出", Checked = profile.AutoFollowClients, AutoSize = true };
        typing = new CheckBox { Text = "检测支持的桌面输入框（只接收变化事件）", Checked = detectTyping, AutoSize = true };
        codexTurns = new CheckBox { Text = "从本地 Codex 会话识别思考与完成", Checked = detectCodexTurns, AutoSize = true };
        layout.Controls.Add(enabled, 0, 0);
        layout.Controls.Add(autoFollow, 0, 1);
        layout.Controls.Add(typing, 0, 2);
        layout.Controls.Add(codexTurns, 0, 3);
        AddClient(layout, "codex", "Codex 桌面版 / CLI", 4);
        AddClient(layout, "zcode", "ZCode 客户端", 5);
        AddClient(layout, "gemini", "Gemini CLI", 6);
        layout.Controls.Add(new Label { Dock = DockStyle.Fill, Text = LightLegend }, 0, 7);
        note.Text = "连接后重启客户端。Codex 需在设置 → Hooks 或 /hooks 中信任灯光桥接。";
        layout.Controls.Add(note, 0, 8);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var save = new Button { Text = "应用", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel };
        actions.Controls.AddRange(new Control[] { save, cancel });
        shell.Controls.Add(actions, 0, 1);
        tabs.SelectedIndexChanged += delegate
        {
            editingEffects = tabs.SelectedTab == effects;
            UpdateEffectPreview();
        };
        AcceptButton = save;
        CancelButton = cancel;
        LightingTheme.StyleDialog(this, save);
    }

    private void AddClient(TableLayoutPanel layout, string client, string title, int row)
    {
        var line = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var connect = new Button { Text = "连接", AutoSize = true, AccessibleName = "连接 " + title };
        var disconnect = new Button { Text = "移除连接", AutoSize = true, AccessibleName = "移除 " + title + " 连接" };
        line.Controls.Add(new Label { Text = title, Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        line.Controls.Add(connect, 1, 0);
        line.Controls.Add(disconnect, 2, 0);
        connect.Click += delegate { ConfigureClient(client, true); };
        disconnect.Click += delegate { ConfigureClient(client, false); };
        layout.Controls.Add(line, 0, row);
    }

    private void ConfigureClient(string client, bool install)
    {
        try
        {
            if (install)
            {
                AiHookConfig.Install(client);
                if (!autoFollow.Checked) enabled.Checked = true;
            }
            else AiHookConfig.Update(client, AiHookConfig.ConfigPath(client), AiHookConfig.BridgePath, false);
            note.Text = AiSignal.DisplayName(client) + (install ? " 已配置，请重启客户端。" : " 的灯光连接已移除，请重启客户端。") +
                (install && client == "codex" ? " 然后信任新增的 Hooks。" :
                    install && client == "zcode" ? " 若原先关闭了 Hooks，请在 ZCode 设置中启用。" : "");
        }
        catch (Exception error) { MessageBox.Show(this, error.Message, "AI 客户端连接设置"); }
    }
}
