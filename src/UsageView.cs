using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace DragonQuota
{
    internal sealed partial class TelemetryPanel
    {
        private StackPanel _live, _history;
        private Map _archive;
        private bool _archiveBusy, _onlyCodex = true;
        private int _span = 7;
        private DateTime _archiveAfter;

        private static string Exact(long? n) { return n.HasValue ? n.Value.ToString("N0", CultureInfo.InvariantCulture) : "—"; }
        private static Map[] Items(Map root, string key)
        {
            return (CodexUsage.GetValue(root, key) as object[] ?? new object[0]).OfType<Map>().ToArray();
        }

        private static TextBlock Note(string text, Brush brush = null)
        {
            var note = PanelTheme.Text(text, 11.5, brush ?? PanelTheme.Muted);
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0, 6, 0, 0);
            return note;
        }

        private static void Detail(Panel host, string label, string value, Brush brush = null)
        {
            var right = PanelTheme.Text(value ?? "—", 12, brush ?? PanelTheme.Ink, true, WidgetFonts.Mono);
            right.ToolTip = value;
            right.HorizontalAlignment = HorizontalAlignment.Right;
            var left = PanelTheme.Text(label, 12, PanelTheme.Muted);
            left.ToolTip = label;
            var row = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            Grid.SetColumn(right, 1);
            row.Children.Add(left);
            row.Children.Add(right);
            host.Children.Add(row);
        }

        private void NewLiveCard()
        {
            _live = new StackPanel();
            _body.Children.Add(PanelTheme.Card(_live));
        }

        private void UpdateLiveCard()
        {
            var s = _session;
            bool routing = Page == PanelPage.Routing;
            _live.Children.Clear();
            bool running = s != null && s.IsWorking(_at);
            _live.Children.Add(PanelTheme.Row(Heading(routing ? "模型记录" : "会话实时用量", 14),
                PanelTheme.Pill(running ? "处理中" : "最近记录", running ? PanelTheme.Green : PanelTheme.Purple,
                    running ? PanelTheme.Mint : PanelTheme.Tint)));
            if (s == null) { _live.Children.Add(Note("暂无记录。可以在「会话」中选择要观察的对话。")); return; }
            if (routing)
            {
                Detail(_live, "会话选择", s.RequestedModel);
                Detail(_live, "响应记录", s.ReportedModel ?? "未提供", s.ReportedModel == null ? PanelTheme.Muted : PanelTheme.Green);
                if (s.RedirectModel != null) Detail(_live, "明确改派", s.RedirectModel, PanelTheme.Amber);
                if (s.Effort != null) Detail(_live, "推理强度", s.Effort);
                bool different = s.ReportedModel != null && s.RequestedModel != null && s.ReportedModel != s.RequestedModel;
                _live.Children.Add(Note(different ? "两项标签不同，可能存在别名或改派。仅凭标签无法确定底层模型。" :
                    "以上来自 Codex 日志。模型名可能是别名，不能证明服务端实际使用了哪个模型。", different ? PanelTheme.Amber : PanelTheme.Muted));
                if (s.ModelHistory.Length > 0)
                {
                    _live.Children.Add(PanelTheme.Rule());
                    _live.Children.Add(Heading("最近的模型记录", 12));
                    foreach (var item in s.ModelHistory.Take(3)) _live.Children.Add(Note(item));
                }
                return;
            }
            Detail(_live, s.ReportedModel != null ? "响应模型" : s.RedirectModel != null ? "改派模型" : "所选模型", s.Model);
            Detail(_live, running ? "本轮 Token" : "上轮 Token", Exact(s.TurnTokens), PanelTheme.Purple);
            Detail(_live, "会话累计", Exact(s.TotalTokens));
            Detail(_live, "上下文压缩", s.Compactions + " 次");
            Detail(_live, "下轮带入估算", s.CarryTokens.HasValue ? "≈ " + Exact(s.CarryTokens) + " tok" : "等待采样", PanelTheme.Purple);
            var cost = s.CarryCost(_at);
            Detail(_live, "占 5 小时总额", cost ?? "等待采样", PanelTheme.Amber);
            _live.Children.Add(Note(cost == null ? "需同模型、同周期至少 8 次响应及 3 个百分点的额度变化。"
                : "按近 " + s.EstimateSamples + " 次响应的额度降幅与 Token 总量折算，仅估算带入上下文。缓存、输出和其他会话会影响结果。"));
            Detail(_live, "本会话今日", s.UsageDay == _at.LocalDateTime.Date && s.DayResponses > 0 ? Exact(s.DayTokens) : "暂无记录");
            if (_sessions != null && _sessions.UsageDay == _at.LocalDateTime.Date && _sessions.DayResponses > 0)
            {
                Detail(_live, "本机今日", Exact(_sessions.DayTokens), PanelTheme.Green);
                var line = Note("Codex 日志 · " + _sessions.DaySessions + " 个会话 · " + _sessions.DayResponses + " 次响应");
                line.ToolTip = "按响应中的模型名统计\n" + String.Join("\n", _sessions.DayModels.Take(12)
                    .Select(pair => pair.Key + "   " + Exact(pair.Value) + " tok"));
                _live.Children.Add(line);
            }
            if (running && s.TurnStarted.HasValue)
            {
                var elapsed = (_at - s.TurnStarted.Value).TotalSeconds;
                if (elapsed > 0) Detail(_live, "本轮耗时", Math.Floor(elapsed) + " s" +
                    (s.TurnOutput.HasValue ? " · " + Rate(s.TurnOutput.Value / elapsed) : ""));
            }
            if (s.LastTokens.HasValue)
            {
                _live.Children.Add(PanelTheme.Rule());
                _live.Children.Add(PanelTheme.Row(Heading("最近一次响应", 12),
                    Muted(s.ReportedAt.HasValue ? s.ReportedAt.Value.LocalDateTime.ToString("HH:mm:ss") : "")));
                Detail(_live, "新输入", Exact(s.LastInput >= s.LastCached ? s.LastInput - s.LastCached : null));
                Detail(_live, "缓存读取", Exact(s.LastCached));
                Detail(_live, "输出", Exact(s.LastOutput));
                Detail(_live, "其中推理", Exact(s.LastReasoning));
                Detail(_live, "合计", Exact(s.LastTokens), PanelTheme.Green);
            }
        }

        private void BuildUsage()
        {
            NewLiveCard();
            _history = new StackPanel();
            _body.Children.Add(_history);
            RenderArchive();
        }

        private async void LoadArchive(bool force)
        {
            if (_archiveBusy || (!force && DateTime.UtcNow < _archiveAfter)) return;
            _archiveBusy = true;
            if (_refresh != null) _refresh.IsEnabled = false;
            var result = await System.Threading.Tasks.Task.Run(() => LocalInsights.ReadAsync(null));
            if (_closed) return;
            _archiveBusy = false;
            _archiveAfter = DateTime.UtcNow.AddSeconds(30);
            ApplyArchive(result);
        }

        internal void ApplyArchive(Map result)
        {
            _archive = result;
            if (Page != PanelPage.Usage) return;
            RenderArchive();
            RenderData();
        }

        private void RenderArchive()
        {
            _history.Children.Clear();
            var content = new StackPanel();
            _history.Children.Add(PanelTheme.Card(content));
            content.Children.Add(Heading("Token Monitor · 本机归档", 14));
            if (_archive == null) { content.Children.Add(Note("正在读取用量…")); return; }
            string error = CodexUsage.GetString(_archive, "error");
            if (error != null)
            {
                content.Children.Add(Note(error == "missing" ? "未发现 Token Monitor 归档。上方仍可查看当前会话。" :
                    error == "runtime" ? "历史统计需要 Node.js 24 和完整的插件目录。" : "暂时无法读取归档，请按 F5 重试。"));
                return;
            }
            var controls = new UniformGrid { Columns = 4, Margin = new Thickness(0, 9, 0, 5) };
            foreach (var days in new[] { 1, 7, 30 })
            {
                var b = PanelTheme.Button(days == 1 ? "今日" : days + " 天", () => { _span = days; RenderArchive(); }, _span == days);
                b.Padding = new Thickness(0, 5, 0, 5);
                b.Margin = new Thickness(1);
                controls.Children.Add(b);
            }
            var scope = PanelTheme.Button(_onlyCodex ? "Codex" : "全部", () => { _onlyCodex = !_onlyCodex; RenderArchive(); });
            scope.Padding = new Thickness(0, 5, 0, 5);
            scope.Margin = new Thickness(1);
            scope.ToolTip = "切换 Codex 或所有工具";
            controls.Children.Add(scope);
            content.Children.Add(controls);
            Map period = Items(_archive, "periods").FirstOrDefault(p => CodexUsage.GetInt(p, "days") == _span &&
                Object.Equals(CodexUsage.GetValue(p, "onlyCodex"), _onlyCodex));
            if (period == null || CodexUsage.GetInt(period, "entries") == 0)
            {
                content.Children.Add(Note("这段时间尚无归档。实时计数请看上方。"));
                return;
            }
            long? total = CodexUsage.GetInt(period,"total");
            var totalLabel = PanelTheme.Text(Exact(total) + " tok", 20, _rim.QuotaInk, true, WidgetFonts.Mono);
            totalLabel.ToolTip = totalLabel.Text;
            content.Children.Add(totalLabel);
            var trend = Items(period, "trend");
            if (trend.Length > 1)
            {
                var chart = new UniformGrid { Columns = trend.Length, Height = 50, Margin = new Thickness(0, 8, 0, 4) };
                long peak = Math.Max(1L,trend.Max(t => CodexUsage.GetInt(t,"total") ?? 0));
                foreach (var day in trend)
                {
                    long used = CodexUsage.GetInt(day,"total") ?? 0;
                    var bar = new Border { Background = PanelTheme.Tint, CornerRadius = new CornerRadius(3), Margin = new Thickness(1,0,1,0),
                        ToolTip = CodexUsage.GetString(day,"day") + "   " + Exact(used) + " tok" };
                    bar.Child = new Border { Background = PanelTheme.Purple, VerticalAlignment = VerticalAlignment.Bottom,
                        Height = Math.Max(0, 50d*used/peak), CornerRadius = new CornerRadius(3) };
                    chart.Children.Add(bar);
                }
                content.Children.Add(chart);
                content.Children.Add(PanelTheme.Row(Muted(CodexUsage.GetString(trend.First(),"day")),Muted(CodexUsage.GetString(trend.Last(),"day"))));
            }
            Detail(content, "新输入", Exact(CodexUsage.GetInt(period,"input")));
            Detail(content, "缓存读取", Exact(CodexUsage.GetInt(period,"cached")));
            Detail(content, "缓存写入", Exact(CodexUsage.GetInt(period,"written")));
            Detail(content, "输出", Exact(CodexUsage.GetInt(period,"output")));
            Detail(content, "其中推理", Exact(CodexUsage.GetInt(period,"reasoning")));
            Detail(content, "消息数", Exact(CodexUsage.GetInt(period,"messages")));
            double? ms = CodexUsage.GetNumber(period, "duration");
            double? measured = CodexUsage.GetNumber(period, "timedTokens");
            if (ms > 0 && measured > 0)
                Detail(content, "平均输出", Rate(1000 * measured.Value / ms.Value));
            double? cost = CodexUsage.GetNumber(period,"cost");
            if (cost.HasValue && Object.Equals(CodexUsage.GetValue(period,"costKnown"),true))
                Detail(content, "估算费用", "US$ " + cost.Value.ToString("N3",CultureInfo.InvariantCulture), PanelTheme.Green);
            DateTimeOffset latest;
            if (DateTimeOffset.TryParse(CodexUsage.GetString(period, "updated"), out latest))
                content.Children.Add(Note("最近归档  " + latest.LocalDateTime.ToString("yyyy-MM-dd HH:mm")));
            content.Children.Add(Note("按归档日期汇总，可能晚于实时记录。费用为 Token Monitor 估算，实际扣费以账单为准。"));
            if (!_onlyCodex) AddRanking(content, "工具用量", Items(period, "clients"), total);
            AddRanking(content, "模型用量", Items(period,"models"),total);
        }

        private void AddRanking(Panel content, string title, Map[] items, long? total)
        {
            if (items.Length == 0) return;
            content.Children.Add(PanelTheme.Rule());
            content.Children.Add(Heading(title, 13));
            foreach (var item in items.Take(12))
            {
                var n = CodexUsage.GetInt(item,"tokens");
                var name = CodexUsage.GetString(item,"name");
                var row = PanelTheme.Row(PanelTheme.Text(name,12), Muted(Exact(n)));
                row.ToolTip = name;
                content.Children.Add(row);
                content.Children.Add(PanelTheme.Progress(total > 0 ? 100d*n/total : null, PanelTheme.Purple));
            }
        }
    }
}
