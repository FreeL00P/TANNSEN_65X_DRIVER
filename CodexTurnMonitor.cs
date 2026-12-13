using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class CodexTurnMonitor
{
    private const int TailLimit = 256 * 1024;
    private readonly string sessionRoot;
    private readonly DateTime started;
    private readonly Dictionary<string, long> offsets = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    private static readonly Regex EventHeader = new Regex(
        @"^\s*\{\s*""timestamp""\s*:\s*""(?<time>[^""]+)""\s*,\s*(?:""ordinal""\s*:\s*\d+\s*,\s*)?""type""\s*:\s*""event_msg""\s*,\s*""payload""\s*:\s*\{\s*""type""\s*:\s*""(?<event>task_started|task_complete|turn_started|turn_complete|turn_aborted)""",
        RegexOptions.CultureInvariant);

    internal CodexTurnMonitor(string path = null)
    {
        sessionRoot = path ?? Path.Combine(Path.GetDirectoryName(AiHookConfig.ConfigPath("codex")), "sessions");
        started = DateTime.UtcNow;
    }

    internal AiSignal[] Poll()
    {
        var events = new List<KeyValuePair<DateTime, AiSignal>>();
        var liveFiles = new List<FileInfo>();
        var today = DateTime.Now.Date;
        foreach (var day in new[] { today, today.AddDays(-1) })
        {
            string folder = Path.Combine(sessionRoot, day.ToString("yyyy", CultureInfo.InvariantCulture),
                day.ToString("MM", CultureInfo.InvariantCulture), day.ToString("dd", CultureInfo.InvariantCulture));
            try
            {
                if (Directory.Exists(folder))
                    liveFiles.AddRange(new DirectoryInfo(folder).EnumerateFiles("rollout-*.jsonl")
                        .Where(file => file.LastWriteTimeUtc >= started.AddMinutes(-1)));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        foreach (var entry in liveFiles.OrderByDescending(file => file.LastWriteTimeUtc).Take(24))
        {
            string name = Path.GetFileNameWithoutExtension(entry.Name);
            Guid session;
            if (name.Length < 36 || !Guid.TryParse(name.Substring(name.Length - 36), out session)) continue;
            try { Collect(entry.FullName, session.ToString(), events); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return events.OrderBy(item => item.Key).Select(item => item.Value).ToArray();
    }

    private void Collect(string path, string session, List<KeyValuePair<DateTime, AiSignal>> events)
    {
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            long known;
            bool tracked = offsets.TryGetValue(path, out known) && known <= stream.Length;
            long initial = Math.Max(tracked ? known : 0, stream.Length - TailLimit);
            if (tracked && initial == stream.Length) return;
            stream.Position = initial;
            int count = (int)Math.Min(TailLimit, stream.Length - initial);
            if (count <= 0) return;
            var bytes = new byte[count];
            int size = 0;
            while (size < bytes.Length)
            {
                int read = stream.Read(bytes, size, bytes.Length - size);
                if (read == 0) break;
                size += read;
            }

            bool completeStart = initial == 0 || tracked && initial == known;
            int begin = 0;
            for (int index = 0; index < size; index++)
            {
                if (bytes[index] != 10) continue;
                if (completeStart)
                    CollectHeader(Encoding.UTF8.GetString(bytes, begin, Math.Min(index - begin, 512)), session, events);
                completeStart = true;
                begin = index + 1;
            }
            if (begin > 0) offsets[path] = initial + begin;
        }
    }

    private void CollectHeader(string header, string session, List<KeyValuePair<DateTime, AiSignal>> events)
    {
        if (header.IndexOf("event_msg", StringComparison.Ordinal) < 0) return;
        var match = EventHeader.Match(header);
        if (!match.Success) return;
        DateTime time;
        if (!DateTime.TryParse(match.Groups["time"].Value, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out time) || time < started) return;
        string name = match.Groups["event"].Value;
        AiAction action = name == "task_started" || name == "turn_started" ? AiAction.Think :
            name == "turn_aborted" ? AiAction.Cancel : AiAction.Finish;
        events.Add(new KeyValuePair<DateTime, AiSignal>(time, AiSignal.FromLocalCodex(session, action)));
    }
}
