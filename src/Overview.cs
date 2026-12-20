using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DragonQuota
{
    internal sealed partial class TelemetryPanel
    {
        private void RenderSummary()
        {
            _body.Children.Clear();
            var quota = new StackPanel();
            string plan = _quota == null ? "" : _quota.Plan;
            var planLabel = PanelTheme.Pill((plan ?? "").Replace('_', ' ').ToUpperInvariant(), PanelTheme.Purple, PanelTheme.Tint);
            if (String.IsNullOrWhiteSpace(plan)) planLabel.Visibility = Visibility.Collapsed;
            string name = _quota == null ? "Codex" : _quota.Name ?? "Codex";
            quota.Children.Add(PanelTheme.Row(Heading(name + " 剩余额度", 14), planLabel));
            if (_quota == null)
            {
                var empty = Muted(_loading ? "正在从 Codex 读取额度…" : "暂时读不到额度。确认已登录 Codex 后，点右上角刷新。");
                empty.TextWrapping = TextWrapping.Wrap;
                empty.Margin = new Thickness(0, 10, 0, 0);
                quota.Children.Add(empty);
            }
            else
            {
                var windows = new[] { _quota.Short, _quota.Long }.Where(w => w != null).ToArray();
                if (windows.Length > 0)
                {
                    var gauges = new UniformGrid { Columns = windows.Length, Margin = new Thickness(0, 5, 0, 0) };
                    foreach (var window in windows) gauges.Children.Add(Gauge(window));
                    quota.Children.Add(gauges);
                }
                AddAccountInfo(quota, _quota);
            }
            _body.Children.Add(PanelTheme.Card(quota));

            var session = new StackPanel();
            var model = Muted(_session == null ? "暂无会话记录" : _session.Model ?? "Codex");
            model.MaxWidth = 165;
            model.ToolTip = model.Text;
            session.Children.Add(PanelTheme.Row(Heading(_settings.PinnedSession == null ? "最近会话" : "固定会话", 14), model));
            var context = _session == null ? null : _session.ContextPercent;
            var label = _session == null ? "等待记录" : PanelTheme.Count(_session.ContextUsed) + " / " + PanelTheme.Count(_session.ContextLimit);
            var meter = PanelTheme.Row(Muted("上下文   " + label),
                PanelTheme.Text(PanelTheme.Percent(context), 13, _rim.Ink, true, WidgetFonts.Mono));
            meter.Margin = new Thickness(0, 7, 0, 0);
            session.Children.Add(meter);
            session.Children.Add(PanelTheme.Progress(context, context >= 90 ? PanelTheme.Rose : PanelTheme.Purple));
            var counts = new UniformGrid { Columns = 3, Margin = new Thickness(0, 9, 0, 0) };
            counts.Children.Add(Stat("累计 Token", PanelTheme.Count(_session == null ? null : _session.TotalTokens), PanelTheme.Ink));
            counts.Children.Add(Stat("缓存命中", PanelTheme.Percent(_session == null ? null : _session.CachePercent), PanelTheme.Green));
            counts.Children.Add(Stat("工具调用", _session == null ? "—" : _session.Tools.ToString(), PanelTheme.Purple));
            session.Children.Add(counts);
            _body.Children.Add(PanelTheme.Card(session));

            if (_session != null)
            {
                string turns = _session.Turns + " 轮对话";
                var completed = _session.LatestCompletion;
                if (completed != null && completed.OutputRate.HasValue)
                    turns += "   ·   上轮 " + Rate(completed.OutputRate.Value);
                var foot = PanelTheme.Row(Muted(turns), Muted("压缩 " + _session.Compactions + " 次"));
                foot.Margin = new Thickness(5, 0, 5, 10);
                _body.Children.Add(foot);
            }
            if (_quota != null && _quota.OtherPools.Length > 0)
            {
                var extra = new StackPanel();
                extra.Children.Add(Heading("其他额度"));
                foreach (var pool in _quota.OtherPools)
                {
                    var header = PanelTheme.Row(PanelTheme.Text(pool.Name ?? pool.Id, 12, PanelTheme.Ink, true),
                        Muted(QuotaRefresh.Age(pool.At, _at)));
                    header.Margin = new Thickness(0, 9, 0, 5);
                    extra.Children.Add(header);
                    AddRate(extra, pool.Short);
                    AddRate(extra, pool.Long);
                    AddAccountInfo(extra, pool);
                }
                _body.Children.Add(PanelTheme.Card(extra));
            }

        }

        private void AddAccountInfo(Panel panel, QuotaSample pool)
        {
            if (pool.SpendControlReached == true || pool.OrdinaryUsageAllowed == false)
            {
                var notice = PanelTheme.Pill(pool.SpendControlReached == true ? "已达到支出上限" : "常规额度暂不可用",
                    PanelTheme.Rose, PanelTheme.Blush);
                notice.Margin = new Thickness(0, 8, 0, 0);
                panel.Children.Add(notice);
            }
            if (pool.IndividualRemaining.HasValue)
            {
                string remaining = pool.IndividualReset <= _at ? "等待同步" : "剩余 " + PanelTheme.Percent(pool.IndividualRemaining);
                var limit = PanelTheme.Row(Muted("个人支出限额"), Muted(remaining));
                limit.Margin = new Thickness(0, 8, 0, 0);
                if (pool.IndividualReset.HasValue) limit.ToolTip = "重置时间 " + WidgetView.LocalTime(pool.IndividualReset.Value, _at);
                panel.Children.Add(limit);
            }
            if (pool.ResetCredits > 0)
            {
                var credits = PanelTheme.Row(Muted("可用重置次数"), PanelTheme.Text(pool.ResetCredits + " 次", 12, PanelTheme.Purple, true));
                credits.Margin = new Thickness(0, 7, 0, 0);
                credits.ToolTip = "仅显示次数。请在 Codex 内使用。";
                panel.Children.Add(credits);
            }
        }

        private FrameworkElement Gauge(RateWindow window)
        {
            bool expired = window.ResetsAt <= _at;
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
            var dial = new Grid { Width = 98, Height = 98 };
            var value = Math.Min(100, Math.Max(0, window.Remaining));
            var color = value <= 10 ? PanelTheme.Rose : value <= 25 ? PanelTheme.Amber :
                window.Minutes >= 1440 ? PanelTheme.Green : PanelTheme.Purple;
            var track = new Ellipse { Stroke = PanelTheme.Tint, StrokeThickness = 6, Margin = new Thickness(4) };
            dial.Children.Add(track);
            if (!expired && value > 0)
            {
                var ink = new LinearGradientBrush(((SolidColorBrush)color).Color,
                    ((SolidColorBrush)(value <= 25 ? PanelTheme.Rose : window.Minutes >= 1440 ?
                        WidgetView.Paint(PanelTheme.Dark ? "#82CBFC" : "#50B4B4") :
                        WidgetView.Paint(PanelTheme.Dark ? "#FFBEE1" : "#BD8AEA"))).Color, 70);
                if (value == 100) track.Stroke = ink;
                else
                {
                    var angle = value / 100 * Math.PI * 2;
                    var shape = new StreamGeometry();
                    using (var path = shape.Open())
                    {
                        path.BeginFigure(new Point(49, 7), false, false);
                        path.ArcTo(new Point(49 + 42 * Math.Sin(angle), 49 - 42 * Math.Cos(angle)), new Size(42, 42),
                            0, value > 50, SweepDirection.Clockwise, true, false);
                    }
                    shape.Freeze();
                    dial.Children.Add(new Path { Data = shape, Stroke = ink, StrokeThickness = 6,
                        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                }
            }
            var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            middle.Children.Add(Centered(WidgetView.WindowName(window), 12, PanelTheme.Muted, false));
            string number = WidgetView.Percent(value);
            middle.Children.Add(Centered(expired ? "待同步" : number, expired ? 15 : number.Length >= 6 ? 17 : 20, expired ? PanelTheme.Muted : _rim.QuotaInk, true));
            dial.Children.Add(middle);
            stack.Children.Add(dial);
            string reset = expired ? "等待更新" : WidgetView.ResetText(window, _at);
            if (String.IsNullOrEmpty(reset)) reset = "重置时间未知";
            stack.Children.Add(Centered(reset, 12, PanelTheme.Ink, true));
            if (window.ResetsAt.HasValue)
            {
                var local = window.ResetsAt.Value.LocalDateTime;
                string at = local.Date == _at.LocalDateTime.Date ? "今天 " + local.ToString("HH:mm") : local.ToString("MM-dd HH:mm");
                stack.Children.Add(Centered(at, 11.5, PanelTheme.Muted, false));
                stack.ToolTip = WidgetView.WindowName(window) + "额度 · " + reset + "\n" + local.ToString("yyyy-MM-dd HH:mm:ss");
            }
            if (value == Math.Truncate(value))
                stack.ToolTip = (stack.ToolTip == null ? "" : stack.ToolTip + "\n") + "来源提供整数百分比，末尾的 0 仅用于统一显示。";
            return stack;
        }

        private static TextBlock Centered(string text, double size, Brush color, bool bold)
        {
            var label = PanelTheme.Text(text, size, color, bold, size >= 20 ? WidgetFonts.Mono : null);
            label.TextAlignment = TextAlignment.Center;
            return label;
        }

        private static FrameworkElement Stat(string title, string number, Brush brush)
        {
            var section = new StackPanel();
            section.Children.Add(Centered(number, 17, brush, true));
            section.Children.Add(Centered(title, 11.5, PanelTheme.Muted, false));
            return section;
        }

        private FrameworkElement TurnChart(TurnSummary[] turns)
        {
            var chart = new UniformGrid { Columns = turns.Length, Margin = new Thickness(0, 6, 0, 0) };
            long peak = Math.Max(1L, turns.Max(t => t.Tokens ?? 0));
            foreach (var turn in turns.Reverse())
            {
                var column = new Grid { Height = 45, Margin = new Thickness(3, 0, 3, 0) };
                column.Children.Add(new Border { Background = PanelTheme.Tint, CornerRadius = new CornerRadius(4) });
                column.Children.Add(new Border {
                    Background = turn.Completed ? PanelTheme.Purple : PanelTheme.Rose, CornerRadius = new CornerRadius(4),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Height = turn.Tokens > 0 ? Math.Max(2, 45.0 * turn.Tokens.Value / peak) : 0
                });
                column.ToolTip = WidgetView.LocalTime(turn.At, _at) + "  ·  " + PanelTheme.Count(turn.Tokens) + " tok";
                chart.Children.Add(column);
            }
            var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            stack.Children.Add(Muted("每轮 Token 用量 · 从左到右由早到晚"));
            stack.Children.Add(chart);
            return stack;
        }
    }
}
