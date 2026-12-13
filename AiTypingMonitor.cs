using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

internal sealed class AiTypingMonitor : IDisposable
{
    private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
    private readonly object gate = new object();
    private DateTime changed;
    private string currentClient;
    private uint focusedProcess;

    internal AiTypingMonitor()
    {
        var token = cancellation.Token;
        Task.Run(() => Listen(token)).ContinueWith(task => cancellation.Dispose(), TaskScheduler.Default);
    }

    internal string ActiveClient(DateTime now)
    {
        lock (gate)
            return (now - changed).TotalSeconds < 1.65 && focusedProcess != 0 && focusedProcess == ForegroundProcess()
                ? currentClient : null;
    }

    private void Listen(CancellationToken token)
    {
        AutomationElement focused = null;
        AutomationEventHandler handler = null;
        var textChanged = TextPattern.TextChangedEvent;
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    uint pid = ForegroundProcess();
                    string client = FromExecutable(AppAudioMeter.GetExecutable(pid));
                    AutomationElement next = null;
                    if (client != null)
                    {
                        var candidate = AutomationElement.FocusedElement;
                        if (candidate != null && IsEditable(candidate, pid)) next = candidate;
                    }
                    if (!Equals(focused, next))
                    {
                        RemoveHandler(focused, handler);
                        focused = null;
                        handler = null;
                        lock (gate)
                        {
                            changed = DateTime.MinValue;
                            focusedProcess = 0;
                            currentClient = null;
                        }
                        if (next != null)
                        {
                            var source = next;
                            var onChange = new AutomationEventHandler((sender, args) =>
                            {
                                if (token.IsCancellationRequested || ForegroundProcess() != pid) return;
                                lock (gate)
                                {
                                    if (focusedProcess != pid || currentClient != client || !ReferenceEquals(source, focused)) return;
                                    changed = DateTime.UtcNow;
                                }
                            });
                            Automation.AddAutomationEventHandler(textChanged, next, TreeScope.Element, onChange);
                            lock (gate)
                            {
                                focused = next;
                                handler = onChange;
                                focusedProcess = pid;
                                currentClient = client;
                            }
                        }
                    }
                }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
                catch (COMException) { }
                if (token.WaitHandle.WaitOne(330)) break;
            }
        }
        catch (OperationCanceledException) { }
        finally { RemoveHandler(focused, handler); }
    }

    private static bool IsEditable(AutomationElement element, uint process)
    {
        var info = element.Current;
        if (info.ProcessId != process || !info.HasKeyboardFocus || info.IsPassword) return false;
        object pattern;
        if (info.ControlType != ControlType.Edit && info.ControlType != ControlType.Document) return false;
        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out pattern)) return !((ValuePattern)pattern).Current.IsReadOnly;
        return info.ControlType == ControlType.Edit;
    }

    private static void RemoveHandler(AutomationElement element, AutomationEventHandler handler)
    {
        if (element == null || handler == null) return;
        try { Automation.RemoveAutomationEventHandler(TextPattern.TextChangedEvent, element, handler); }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
        catch (COMException) { }
    }

    private static string FromExecutable(string path)
    {
        switch ((Path.GetFileName(path) ?? "").ToLowerInvariant())
        {
            case "codex.exe": return "codex";
            case "chatgpt.exe":
                // Codex for Windows is distributed with a ChatGPT.exe frontend.
                return path.IndexOf("\\WindowsApps\\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) >= 0 ? "codex" : null;
            case "zcode.exe": case "zcode-desktop.exe": return "zcode";
            case "gemini.exe": case "gemini-desktop.exe": return "gemini";
            default: return null;
        }
    }

    private static uint ForegroundProcess()
    {
        uint pid;
        GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        return pid;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    public void Dispose()
    {
        try { cancellation.Cancel(); }
        catch (ObjectDisposedException) { }
    }
}
