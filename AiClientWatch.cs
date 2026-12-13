using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;

internal static class AiClientWatch
{
    private static readonly Regex CommandToken = new Regex(@"""(?<quoted>[^""]*)""|(?<bare>\S+)", RegexOptions.CultureInvariant);
    private static readonly Regex CodexBackground = new Regex(@"(?:^|\s)(?:app-server|mcp-server|sandbox|debug)(?=\s|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string[] Detect()
    {
        var clients = new HashSet<string>(StringComparer.Ordinal);
        int session;
        using (var process = Process.GetCurrentProcess()) session = process.SessionId;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    string name = process.ProcessName.ToLowerInvariant();
                    if (name != "chatgpt" && name != "codex" && name != "zcode" && name != "zcode-desktop" &&
                        name != "gemini" && name != "gemini-desktop" && name != "gemini-cli") continue;
                    if (process.SessionId != session || process.MainWindowHandle == IntPtr.Zero) continue;
                    string client = DesktopClient(name, AppAudioMeter.GetExecutable((uint)process.Id));
                    if (client != null) clients.Add(client);
                }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
        }

        try
        {
            const string names = "(Name = 'node.exe' OR Name = 'bun.exe' OR Name = 'codex.exe' OR Name = 'zcode.exe' OR Name = 'gemini.exe' OR Name = 'gemini-cli.exe')";
            string query = "SELECT Name,CommandLine FROM Win32_Process WHERE SessionId = " +
                session.ToString(CultureInfo.InvariantCulture) + " AND " + names;
            var options = new EnumerationOptions { ReturnImmediately = true, Rewindable = false, Timeout = TimeSpan.FromMilliseconds(900) };
            using (var search = new ManagementObjectSearcher(@"root\cimv2", query, options))
            using (var results = search.Get())
            foreach (ManagementBaseObject result in results)
            {
                using (result)
                {
                    string client = CommandClient(result["Name"] as string, result["CommandLine"] as string);
                    if (client != null) clients.Add(client);
                }
            }
        }
        catch (ManagementException) { }
        catch (UnauthorizedAccessException) { }
        catch (System.Runtime.InteropServices.COMException) { }

        return clients.OrderBy(client => client, StringComparer.Ordinal).ToArray();
    }

    internal static string DesktopClient(string processName, string path)
    {
        switch (processName)
        {
            case "chatgpt":
                return path != null && path.IndexOf(@"\WindowsApps\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) >= 0 ? "codex" : null;
            case "codex": return "codex";
            case "zcode": case "zcode-desktop": return "zcode";
            case "gemini": case "gemini-desktop": case "gemini-cli": return "gemini";
            default: return null;
        }
    }

    internal static string CommandClient(string name, string commandLine)
    {
        if (String.IsNullOrWhiteSpace(name) || String.IsNullOrWhiteSpace(commandLine)) return null;
        switch (name.ToLowerInvariant())
        {
            case "codex.exe":
                return CodexBackground.IsMatch(commandLine) ? null : "codex";
            case "zcode.exe":
                return CodexBackground.IsMatch(commandLine) ? null : "zcode";
            case "gemini.exe": case "gemini-cli.exe":
                return "gemini";
            case "node.exe": case "bun.exe":
                var tokens = CommandToken.Matches(commandLine).Cast<Match>().Skip(1)
                    .Select(match => (match.Groups["quoted"].Success ? match.Groups["quoted"].Value : match.Groups["bare"].Value));
                var script = tokens.FirstOrDefault(token => !token.StartsWith("-", StringComparison.Ordinal));
                if (script == null) return null;
                script = script.Replace('/', '\\').ToLowerInvariant();
                if (script.Contains(@"@google\gemini-cli\") || script.EndsWith(@"\gemini-cli.js", StringComparison.Ordinal) ||
                    script.EndsWith(@"\gemini-cli.mjs", StringComparison.Ordinal)) return "gemini";
                if (script.Contains(@"@openai\codex\") && !CodexBackground.IsMatch(commandLine)) return "codex";
                return null;
            default:
                return null;
        }
    }
}

internal sealed class AiClientPresence
{
    private DateTime lastSeen = DateTime.MinValue;
    internal bool Observe(string[] clients, DateTime now)
    {
        if (clients.Length != 0) lastSeen = now;
        return now - lastSeen < TimeSpan.FromSeconds(2.5);
    }
    internal void Reset() { lastSeen = DateTime.MinValue; }
}
