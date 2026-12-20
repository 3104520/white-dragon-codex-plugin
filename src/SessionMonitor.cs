using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace DragonQuota
{
    internal sealed class TurnSummary
    {
        public DateTimeOffset At;
        public bool Completed;
        public long? Tokens;
        public long? Output;
        public double? Seconds;
        public int Tools;
        public double? OutputRate { get { return Seconds > 0 ? Output / Seconds : null; } }
    }

    internal sealed class LocalUsage
    {
        public string Id;
        public string Model;
        public string RequestedModel, ReportedModel, RedirectModel, Effort;
        public DateTimeOffset? TurnStarted, ReportedAt;
        public DateTimeOffset? SpeedAt;
        public double? RecentSpeed;
        public long? CarryTokens;
        public double? PointsPerToken;
        public DateTimeOffset EstimateAt, EstimateReset;
        public string EstimateModel;
        public int EstimateSamples;
        public string CarryCost(DateTimeOffset now)
        {
            if (!PointsPerToken.HasValue || !(CarryTokens > 0) || EstimateModel != Model ||
                now >= EstimateReset || now < EstimateAt || now - EstimateAt > TimeSpan.FromMinutes(30)) return null;
            double points = PointsPerToken.Value * CarryTokens.Value;
            return points < .01 ? "<0.01%" : "≈" + points.ToString("0.00", CultureInfo.InvariantCulture) + "%";
        }
        public double? Speed(DateTimeOffset now)
        {
            if (!TurnOpen) return RecentTurns.Length == 0 ? null : RecentTurns[0].OutputRate;
            return SpeedAt.HasValue && (now - SpeedAt.Value).TotalSeconds <= 30 ? RecentSpeed : null;
        }
        public long? TurnTokens, TurnOutput, LastTokens, LastInput, LastCached, LastOutput, LastReasoning;
        public DateTime UsageDay;
        public long DayTokens;
        public int DayResponses;
        public string[] ModelHistory = new string[0];
        public DateTimeOffset At;
        public long? ContextUsed;
        public long? ContextLimit;
        public long? TotalTokens;
        public long? InputTokens;
        public long? CacheRead;
        public long? Output;
        public long? Reasoning;
        public long? CacheWrite;
        public int Turns;
        public int Tools;
        public int Compactions;
        public bool TurnOpen;
        public TurnSummary LatestCompletion;
        public TurnSummary[] RecentTurns = new TurnSummary[0];
        public KeyValuePair<string, int>[] TopTools = new KeyValuePair<string, int>[0];
        public KeyValuePair<string, int>[] NamedTools = new KeyValuePair<string, int>[0];
        public QuotaSample Quota;

        public double? ContextPercent { get { return ContextUsed.HasValue && ContextLimit > 0 ? 100.0 * ContextUsed / ContextLimit : null; } }
        public double? CachePercent { get { return CacheRead.HasValue && InputTokens > 0 ? 100.0 * CacheRead / InputTokens : null; } }
        public long? NewInput { get { return CacheRead.HasValue && InputTokens.HasValue ? Math.Max(0, InputTokens.Value - CacheRead.Value) : (long?)null; } }
        public bool IsWorking(DateTimeOffset now) { return TurnOpen && now - At < TimeSpan.FromMinutes(20); }

        public LocalUsage Snapshot() { return (LocalUsage)MemberwiseClone(); }
    }

    internal sealed class SessionSnapshot
    {
        public LocalUsage[] Recent = new LocalUsage[0];
        public QuotaSample Quota;
        public DateTime UsageDay;
        public int DaySessions, DayResponses;
        public long DayTokens;
        public KeyValuePair<string, long>[] DayModels = new KeyValuePair<string, long>[0];

        public LocalUsage Select(string id)
        {
            if (String.IsNullOrEmpty(id)) return Recent.FirstOrDefault();
            return Recent.FirstOrDefault(item => item.Id == id);
        }
    }

    internal sealed class SessionMonitor : IDisposable
    {
        private sealed class DailyResponse
        {
            public string Id, Model;
            public long Tokens;
        }
        private FileSystemWatcher _watcher;
        private int _dirty;
        private DateTime _nextWatch;
        private readonly string _root;
        private readonly Dictionary<string, SessionFile> _readers = new Dictionary<string, SessionFile>(StringComparer.OrdinalIgnoreCase);

        public SessionMonitor(string root = null)
        {
            if (root == null)
            {
                string home = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (String.IsNullOrWhiteSpace(home))
                    home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
                root = Path.Combine(home, "sessions");
            }
            _root = root;
        }

        // File notifications are only a wake-up signal. All parsing stays on one background reader.
        public bool TakeChange() { return Interlocked.Exchange(ref _dirty, 0) != 0; }

        public void Watch()
        {
            if (_watcher != null || DateTime.UtcNow < _nextWatch) return;
            _nextWatch = DateTime.UtcNow.AddSeconds(30);
            if (!Directory.Exists(_root)) return;
            try
            {
                _watcher = new FileSystemWatcher(_root, "rollout-*.jsonl") {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
                };
                _watcher.Changed += Signal;
                _watcher.Created += Signal;
                _watcher.Renamed += Signal;
                _watcher.Deleted += Signal;
                _watcher.Error += (s, e) => Interlocked.Exchange(ref _dirty, 1);
                _watcher.EnableRaisingEvents = true;
            }
            catch (IOException) { Dispose(); }
            catch (ArgumentException) { Dispose(); }
            catch (UnauthorizedAccessException) { Dispose(); }
            catch (System.ComponentModel.Win32Exception) { Dispose(); }
        }

        private void Signal(object sender, FileSystemEventArgs args) { Interlocked.Exchange(ref _dirty, 1); }

        public void Dispose()
        {
            if (_watcher != null) _watcher.Dispose();
            _watcher = null;
        }

        public SessionSnapshot Read(string pinned)
        {
            return ReadDay(pinned, DateTime.Today);
        }

        internal SessionSnapshot ReadDay(string pinned, DateTime day)
        {
            if (!Directory.Exists(_root)) return new SessionSnapshot();
            try
            {
                var ordered = new DirectoryInfo(_root).EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories)
                    .OrderByDescending(file => file.LastWriteTimeUtc).ToList();
                // Resume files can live under a much older creation date. Include every file
                // written today, then rely on the timestamps of usage records inside it.
                var candidates = ordered.TakeWhile((file, index) => index < 14 || file.LastWriteTime >= day).ToList();
                if (!String.IsNullOrEmpty(pinned) && !candidates.Any(file => IsSession(file, pinned)))
                {
                    var selected = ordered.FirstOrDefault(file => IsSession(file, pinned));
                    if (selected != null) candidates.Add(selected);
                }
                var activePaths = new HashSet<string>(candidates.Select(file => file.FullName), StringComparer.OrdinalIgnoreCase);
                foreach (var path in _readers.Keys.Where(path => !activePaths.Contains(path)).ToArray())
                    _readers.Remove(path);
                foreach (var file in candidates)
                {
                    SessionFile reader;
                    if (!_readers.TryGetValue(file.FullName, out reader) || file.Length < reader.Offset)
                    {
                        reader = new SessionFile(file.FullName);
                        _readers[file.FullName] = reader;
                    }
                    reader.Read(file.Length);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            var unique = _readers.Values.Where(file => file.GetSnapshot() != null)
                .OrderByDescending(file => file.GetSnapshot().At).GroupBy(file => file.GetSnapshot().Id)
                .Select(group => group.First()).ToArray();
            var sessions = unique.Select(file => file.GetSnapshot()).ToArray();
            var snapshot = new SessionSnapshot {
                Recent = sessions.Where((s, i) => i < 14 || s.Id == pinned).ToArray(), UsageDay = day,
                Quota = sessions.Select(item => item.Quota).Where(item => item != null).OrderByDescending(item => item.At).FirstOrDefault()
            };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var models = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var file in unique.Where(f => f.GetSnapshot().UsageDay == day))
            {
                int before = snapshot.DayResponses;
                foreach (var r in file.DayRecords)
                {
                    // Forks can contain a copy of the original response.
                    if (!String.IsNullOrEmpty(r.Id) && !seen.Add(r.Id)) continue;
                    snapshot.DayResponses++;
                    snapshot.DayTokens += r.Tokens;
                    long previous;
                    models.TryGetValue(r.Model, out previous);
                    models[r.Model] = previous + r.Tokens;
                }
                if (before != snapshot.DayResponses) snapshot.DaySessions++;
            }
            snapshot.DayModels = models.OrderByDescending(item => item.Value).ToArray();
            return snapshot;
        }

        private static bool IsSession(FileInfo file, string id)
        {
            return Path.GetFileNameWithoutExtension(file.Name).EndsWith("-" + id, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class SessionFile
        {
            private const int LineLimit = 2 * 1024 * 1024;
            private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
            private readonly string _path;
            private readonly LocalUsage _usage = new LocalUsage();
            private readonly Queue<TurnSummary> _rounds = new Queue<TurnSummary>();
            private readonly Dictionary<string, int> _toolCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly HashSet<string> _calls = new HashSet<string>(StringComparer.Ordinal);
            private readonly HashSet<string> _starts = new HashSet<string>(StringComparer.Ordinal);
            private readonly HashSet<string> _responses = new HashSet<string>(StringComparer.Ordinal);
            public readonly List<DailyResponse> DayRecords = new List<DailyResponse>();
            private readonly Queue<string> _models = new Queue<string>();

            private bool _excluded;
            private string _turn;
            private DateTimeOffset _started;
            private long? _beforeTokens;
            private long? _beforeOutput;
            private long? _turnTokens;
            private long? _turnOutput;
            private readonly Queue<KeyValuePair<DateTimeOffset,long>> _samples = new Queue<KeyValuePair<DateTimeOffset,long>>();
            private long? _preCompactTotal;
            private long _observedTokens;
            private int _observedResponses;
            private readonly Queue<Reading> _history = new Queue<Reading>();
            private sealed class Reading
            {
                public long Tokens;
                public int Count;
                public DateTimeOffset At, Reset;
                public double Left;
                public string Model;
            }

            private void UpdateEstimate(RateWindow rate, DateTimeOffset at)
            {
                if (rate == null || rate.Minutes != 300 || !rate.ResetsAt.HasValue || rate.ResetsAt <= at ||
                    String.IsNullOrEmpty(_usage.Model) || _observedResponses == 0) return;
                var prev = _history.LastOrDefault();
                if (prev != null && at < prev.At) return;
                if (prev != null && (prev.Model != _usage.Model || prev.Left < rate.Remaining ||
                    Math.Abs((prev.Reset - rate.ResetsAt.Value).TotalSeconds) > 120 ||
                    at - prev.At > TimeSpan.FromMinutes(10)))
                {
                    _history.Clear();
                    _usage.PointsPerToken = null;
                }
                if (_history.Count > 0 && prev.Count == _observedResponses) return;
                _history.Enqueue(new Reading { Tokens = _observedTokens, Count = _observedResponses, At = at,
                    Reset = rate.ResetsAt.Value, Left = rate.Remaining, Model = _usage.Model });
                while (_history.Count > 31 || at - _history.Peek().At > TimeSpan.FromMinutes(30)) _history.Dequeue();
                var first = _history.Peek();
                double drop = first.Left - rate.Remaining;
                _usage.EstimateSamples = _observedResponses - first.Count;
                _usage.PointsPerToken = null;
                if (_usage.EstimateSamples < 8 || drop < 3 || _observedTokens <= first.Tokens || rate.Remaining <= 0) return;
                _usage.PointsPerToken = drop / (_observedTokens - first.Tokens);
                _usage.EstimateReset = rate.ResetsAt.Value;
                _usage.EstimateAt = at;
                _usage.EstimateModel = _usage.Model;
            }
            private int _beforeTools;
            private LocalUsage _snapshot;
            private bool _changed;
            public long Offset;

            public SessionFile(string path) { _path = path; }

            public void Read(long length)
            {
                if (_excluded || length <= Offset) return;
                try
                {
                    using (var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var line = new MemoryStream())
                    {
                        file.Position = Offset;
                        var buffer = new byte[65536];
                        long cursor = Offset;
                        bool clipped = false;
                        int count;
                        while (cursor < length && (count = file.Read(buffer, 0, (int)Math.Min(buffer.Length, length - cursor))) > 0)
                        {
                            int start = 0;
                            while (start < count)
                            {
                                int end = Array.IndexOf(buffer, (byte)10, start, count - start);
                                int segment = (end >= 0 ? end : count) - start;
                                if (!clipped && line.Length + segment <= LineLimit)
                                    line.Write(buffer, start, segment);
                                else if (!clipped)
                                {
                                    int available = Math.Min(segment, Math.Max(0, 256 - (int)line.Length));
                                    line.Write(buffer, start, available);
                                    clipped = true;
                                }
                                if (end < 0) break;

                                bool header = Offset == 0;
                                Offset = cursor + end + 1;
                                UseLine(line.GetBuffer(), (int)line.Length, header, clipped);
                                if (_excluded) return;
                                line.SetLength(0);
                                start = end + 1;
                                clipped = false;
                            }
                            cursor += count;
                        }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                if (_changed)
                {
                    _snapshot = _usage.Snapshot();
                    _snapshot.RecentTurns = _rounds.Reverse().ToArray();
                    _snapshot.NamedTools = _toolCounts.OrderByDescending(call => call.Value).ThenBy(call => call.Key).ToArray();
                    _snapshot.TopTools = _snapshot.NamedTools.Take(5).ToArray();
                    _changed = false;
                }
            }

            public LocalUsage GetSnapshot() { return _snapshot; }

            private void UseLine(byte[] bytes, int count, bool header, bool clipped)
            {
                string prefix = Utf8.GetString(bytes, 0, Math.Min(count, 256));
                if (!header && !Relevant(prefix)) return;
                if (clipped)
                {
                    if (header) _excluded = true;
                    else if (HasType(prefix, "compacted"))
                    {
                        Compacted();
                        _changed = true;
                    }
                    return;
                }
                string json = count <= 256 ? prefix : Utf8.GetString(bytes, 0, count);
                var entry = CodexUsage.Parse(json.TrimStart('\ufeff'));
                var payload = CodexUsage.GetMap(entry, "payload");
                string kind = CodexUsage.GetString(entry, "type");
                if (header)
                {
                    string source = CodexUsage.GetString(payload, "source");
                    _usage.Id = CodexUsage.GetString(payload, "id") ?? Path.GetFileNameWithoutExtension(_path);
                    _excluded = kind != "session_meta" || (source != "vscode" && source != "cli" && source != "appServer" &&
                        source != "app_server" && source != "desktop" && source != "codex_app");
                    return;
                }
                DateTimeOffset at;
                if (!DateTimeOffset.TryParse(CodexUsage.GetString(entry, "timestamp"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out at)) return;
                if (kind == "compacted") Compacted();
                else if (kind == "turn_context")
                {
                    string contextTurn = CodexUsage.GetString(payload, "turn_id");
                    if (contextTurn != null && _turn != null && contextTurn != _turn) return;
                    _usage.RequestedModel = CodexUsage.GetString(payload, "model") ?? _usage.RequestedModel;
                    _usage.Effort = CodexUsage.GetString(payload, "effort") ?? _usage.Effort;
                    _usage.Model = _usage.ReportedModel ?? _usage.RedirectModel ?? _usage.RequestedModel;
                }
                else if (kind == "response_item") CountTool(payload);
                else if (kind == "token_usage_record") ReadTokenRecord(payload, at);
                else if (kind == "event_msg") ReadEvent(payload, at);
                else return;

                if (at > _usage.At) _usage.At = at;
                _changed = true;
            }

            private void Compacted()
            {
                _usage.Compactions++;
                _preCompactTotal = _usage.TotalTokens;
                _usage.CarryTokens = null;
            }

            private void SampleOutput(DateTimeOffset at)
            {
                if (!_usage.TurnOpen || !_usage.TurnOutput.HasValue) return;
                long output = _usage.TurnOutput.Value;
                if (_samples.Count == 0 || output <= _samples.Last().Value || at <= _samples.Last().Key) return;
                _samples.Enqueue(new KeyValuePair<DateTimeOffset,long>(at,output));
                while (_samples.Count > 2 && (_samples.Count > 4 || (at - _samples.Peek().Key).TotalSeconds > 30))
                    _samples.Dequeue();
                var first = _samples.Peek();
                double seconds = (at - first.Key).TotalSeconds;
                if (seconds < 0.25) return;
                _usage.RecentSpeed = (output - first.Value) / seconds;
                _usage.SpeedAt = at;
            }

            private void ReadEvent(Dictionary<string, object> payload, DateTimeOffset at)
            {
                string kind = CodexUsage.GetString(payload, "type");
                switch (kind)
                {
                    case "model_rerouted":
                        var to = CodexUsage.GetString(payload, "to_model") ?? CodexUsage.GetString(payload, "toModel");
                        var turnId = CodexUsage.GetString(payload, "turn_id") ?? CodexUsage.GetString(payload, "turnId");
                        if (!String.IsNullOrEmpty(to) && (turnId == null || _turn == turnId))
                        {
                            _usage.RedirectModel = _usage.Model = to;
                            _usage.ReportedModel = null;
                            RecordModel(at, "改派", to);
                        }
                        break;
                    case "task_started":
                    case "turn_started":
                        TurnStart(payload, at);
                        break;
                    case "task_complete":
                    case "turn_completed":
                        TurnEnd(payload, at, true);
                        break;
                    case "turn_aborted":
                        TurnEnd(payload, at, false);
                        break;
                    case "token_count":
                        var info = CodexUsage.GetMap(payload, "info");
                        var mostRecent = CodexUsage.GetMap(info, "last_token_usage");
                        _usage.ContextUsed = CodexUsage.GetInt(mostRecent, "total_tokens") ?? _usage.ContextUsed;
                        _usage.ContextLimit = CodexUsage.GetInt(info, "model_context_window") ?? _usage.ContextLimit;
                        ReadTotals(CodexUsage.GetMap(info, "total_token_usage"));
                        if (_usage.Compactions == 0 || _usage.TotalTokens > _preCompactTotal)
                            _usage.CarryTokens = CodexUsage.GetInt(mostRecent, "total_tokens") ?? _usage.CarryTokens;
                        if (_usage.TurnOpen)
                        {
                            _usage.TurnTokens = Difference(_usage.TotalTokens, _beforeTokens) ?? _usage.TurnTokens;
                            _usage.TurnOutput = Difference(_usage.Output, _beforeOutput) ?? _usage.TurnOutput;
                            SampleOutput(at);
                        }
                        var quota = CodexUsage.GetMap(payload, "rate_limits");
                        var id = CodexUsage.GetString(quota, "limit_id");
                        if (id == null || String.Equals(id, "codex", StringComparison.OrdinalIgnoreCase))
                        {
                            var reading = CodexUsage.ReadQuota(quota, at, false);
                            if (reading != null) UpdateEstimate(reading.Short, at);
                            if (reading != null && (_usage.Quota == null ||
                                (at >= _usage.Quota.At && !reading.SameWindows(_usage.Quota)))) _usage.Quota = reading;
                        }
                        break;
                }
            }

            private void RecordModel(DateTimeOffset at, string source, string name)
            {
                _models.Enqueue(at.LocalDateTime.ToString("MM-dd HH:mm:ss") + "  " + source + "  " + name);
                if (_models.Count > 5) _models.Dequeue();
                _usage.ModelHistory = _models.Reverse().ToArray();
            }

            private void ReadTokenRecord(Dictionary<string, object> payload, DateTimeOffset at)
            {
                string response = CodexUsage.GetString(payload, "response_id");
                var detail = CodexUsage.GetMap(payload, "usage");
                long? tokens = CodexUsage.GetInt(detail, "total_tokens");
                if (!tokens.HasValue || tokens < 0) return;
                if (!String.IsNullOrEmpty(response) && !_responses.Add(response)) return;
                var reported = CodexUsage.GetString(payload, "model");
                if (at.LocalDateTime.Date >= _usage.UsageDay)
                {
                    if (at.LocalDateTime.Date != _usage.UsageDay)
                    {
                        _usage.UsageDay = at.LocalDateTime.Date;
                        _usage.DayTokens = 0;
                        _usage.DayResponses = 0;
                        DayRecords.Clear();
                    }
                    _usage.DayTokens += tokens.Value;
                    _usage.DayResponses++;
                    DayRecords.Add(new DailyResponse { Id = response, Tokens = tokens.Value, Model = reported ?? "未提供模型" });
                }
                string turnId = CodexUsage.GetString(payload, "turn_id");
                if (_turn != null && turnId != null && turnId != _turn) return;
                if (reported != null && reported != _usage.ReportedModel) RecordModel(at, "用量", reported);
                _usage.ReportedModel = reported;
                _usage.ReportedAt = at;
                _usage.Model = reported ?? _usage.RedirectModel ?? _usage.RequestedModel;
                _usage.LastTokens = tokens;
                _usage.LastInput = CodexUsage.GetInt(detail, "input_tokens");
                _usage.LastCached = CodexUsage.GetInt(detail, "cached_input_tokens");
                _usage.LastOutput = CodexUsage.GetInt(detail, "output_tokens");
                _usage.LastReasoning = CodexUsage.GetInt(detail, "reasoning_output_tokens");
                _usage.ContextUsed = tokens ?? _usage.ContextUsed;
                _usage.CarryTokens = tokens;
                _observedTokens += tokens.Value;
                _observedResponses++;
                ReadTotals(CodexUsage.GetMap(payload, "thread_token_usage"));
                if (!_usage.TurnOpen || CodexUsage.GetString(payload, "turn_id") != _turn) return;
                var turn = CodexUsage.GetMap(payload, "turn_token_usage");
                _turnTokens = CodexUsage.GetInt(turn, "total_tokens") ?? _turnTokens;
                _turnOutput = CodexUsage.GetInt(turn, "output_tokens") ?? _turnOutput;
                _usage.TurnTokens = _turnTokens ?? Difference(_usage.TotalTokens, _beforeTokens);
                _usage.TurnOutput = _turnOutput ?? Difference(_usage.Output, _beforeOutput);
                SampleOutput(at);
            }

            private void ReadTotals(Dictionary<string, object> total)
            {
                _usage.TotalTokens = CodexUsage.GetInt(total, "total_tokens") ?? _usage.TotalTokens;
                _usage.InputTokens = CodexUsage.GetInt(total, "input_tokens") ?? _usage.InputTokens;
                _usage.CacheRead = CodexUsage.GetInt(total, "cached_input_tokens") ?? _usage.CacheRead;
                _usage.Output = CodexUsage.GetInt(total, "output_tokens") ?? _usage.Output;
                _usage.Reasoning = CodexUsage.GetInt(total, "reasoning_output_tokens") ?? _usage.Reasoning;
                _usage.CacheWrite = CodexUsage.GetInt(total, "cache_write_input_tokens") ?? _usage.CacheWrite;
            }

            private void TurnStart(Dictionary<string, object> payload, DateTimeOffset at)
            {
                _usage.ContextLimit = CodexUsage.GetInt(payload, "model_context_window") ?? _usage.ContextLimit;
                string turn = CodexUsage.GetString(payload, "turn_id") ?? at.ToString("O", CultureInfo.InvariantCulture);
                if (!_starts.Add(turn)) return;
                _usage.Turns++;
                _usage.TurnOpen = true;
                _turn = turn;
                _started = CodexUsage.ParseUnixTime(CodexUsage.GetInt(payload, "started_at")) ?? at;
                _usage.TurnStarted = _started;
                _samples.Clear();
                _samples.Enqueue(new KeyValuePair<DateTimeOffset,long>(_started, 0));
                _usage.RecentSpeed = null;
                _usage.SpeedAt = null;
                _usage.ReportedModel = _usage.RedirectModel = null;
                _usage.Model = _usage.RequestedModel = _usage.Effort = null;
                _usage.ReportedAt = null;
                _usage.LastTokens = _usage.LastInput = _usage.LastCached = _usage.LastOutput = _usage.LastReasoning = null;
                _usage.TurnTokens = _usage.TurnOutput = null;
                _beforeTokens = _usage.TotalTokens ?? (_usage.Turns == 1 ? (long?)0 : null);
                _beforeOutput = _usage.Output ?? (_usage.Turns == 1 ? (long?)0 : null);
                _beforeTools = _usage.Tools;
                _turnTokens = null;
                _turnOutput = null;
                _calls.Clear();
            }

            private void TurnEnd(Dictionary<string, object> payload, DateTimeOffset at, bool completed)
            {
                string turn = CodexUsage.GetString(payload, "turn_id");
                if (!_usage.TurnOpen || (turn != null && turn != _turn)) return;
                var end = CodexUsage.ParseUnixTime(CodexUsage.GetInt(payload, "completed_at")) ?? at;
                double elapsed = (end - _started).TotalSeconds;
                long? duration = CodexUsage.GetInt(payload, "duration_ms");
                var summary = new TurnSummary {
                    At = at, Completed = completed, Seconds = duration.HasValue ? duration.Value / 1000.0 : elapsed,
                    Tokens = _turnTokens ?? Difference(_usage.TotalTokens, _beforeTokens),
                    Output = _turnOutput ?? Difference(_usage.Output, _beforeOutput),
                    Tools = _usage.Tools - _beforeTools
                };
                _rounds.Enqueue(summary);
                _usage.TurnTokens = summary.Tokens;
                _usage.TurnOutput = summary.Output;
                if (_rounds.Count > 8) _rounds.Dequeue();
                if (completed) _usage.LatestCompletion = summary;
                _usage.TurnOpen = false;
            }

            private void CountTool(Dictionary<string, object> payload)
            {
                string kind = CodexUsage.GetString(payload, "type");
                if (kind != "function_call" && kind != "custom_tool_call" && kind != "web_search_call") return;
                string call = CodexUsage.GetString(payload, "call_id") ?? CodexUsage.GetString(payload, "id");
                if (call != null && !_calls.Add(call)) return;
                string name = CodexUsage.GetString(payload, "name") ?? "web_search";
                string space = CodexUsage.GetString(payload, "namespace");
                if (!String.IsNullOrWhiteSpace(space) && !name.StartsWith(space + ".", StringComparison.Ordinal))
                    name = space + "." + name;
                if (name.Length > 80) name = name.Substring(0, 80);
                int count;
                _toolCounts.TryGetValue(name, out count);
                _toolCounts[name] = count + 1;
                _usage.Tools++;
            }

            private static long? Difference(long? final, long? initial)
            {
                if (final.HasValue && initial.HasValue && final >= initial) return final.Value - initial.Value;
                return null;
            }

            private static bool Relevant(string prefix)
            {
                return HasType(prefix, "token_count") || HasType(prefix, "token_usage_record") || HasType(prefix, "model_rerouted") ||
                    HasType(prefix, "task_started") || HasType(prefix, "task_complete") ||
                    HasType(prefix, "turn_started") || HasType(prefix, "turn_completed") ||
                    HasType(prefix, "turn_aborted") || HasType(prefix, "turn_context") ||
                    HasType(prefix, "compacted") || HasType(prefix, "function_call") ||
                    HasType(prefix, "custom_tool_call") || HasType(prefix, "web_search_call");
            }

            private static bool HasType(string prefix, string value)
            {
                return prefix.IndexOf("\"type\":\"" + value + "\"", StringComparison.Ordinal) >= 0 ||
                    prefix.IndexOf("\"type\": \"" + value + "\"", StringComparison.Ordinal) >= 0;
            }
        }
    }
}
