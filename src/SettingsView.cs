using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DragonQuota
{
    internal sealed class SettingsView : StackPanel
    {
        private readonly WidgetSettings _settings;
        private readonly WidgetView _bubblePreview;
        private readonly Action _apply;
        private readonly Dictionary<DockCorner, Button> _corners = new Dictionary<DockCorner, Button>();
        public SettingsView(WidgetSettings settings, DragonArt art, Action apply)
        {
            _settings = settings;
            _apply = apply;
            _bubblePreview = new WidgetView(art) { HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
            AutomationProperties.SetName(_bubblePreview, "额度气泡预览");
            SetMotion(settings.Motion);
            AddOptions("配色", new[] { "跟随系统", "云白", "月夜" },
                new[] { ColorMode.System, ColorMode.Light, ColorMode.Dark }, settings.Theme, value => settings.Theme = value);
            AddToggle("动作和流光", () => settings.Motion, value => settings.Motion = value, "开启", "关闭");
            AddSlider("挂件大小", 64, 180, settings.MascotSize, " px", value => settings.MascotSize = value);
            AddSlider("形象不透明度", 35, 100, settings.Opacity, "%", value => settings.Opacity = value);
            AddBubbleSize();
            Group("外观");
            AddToggle("对话完成时弹出额度", () => settings.CompletionBubble, value => settings.CompletionBubble = value, "开启", "关闭");
            AddToggle("完成时庆祝", () => settings.Celebrate, value => settings.Celebrate = value, "开启", "关闭");
            AddToggle("剩余 ≤ 10% 时提醒", () => settings.LowAlert, value => settings.LowAlert = value, "开启", "关闭");
            AddToggle("底部统计栏", () => settings.ShowStats, value => settings.ShowStats = value, "显示", "隐藏");
            AddOptions("气泡停留时间", new[] { "5 秒", "10 秒", "20 秒" }, new[] { 5, 10, 20 },
                settings.BubbleSeconds, value => settings.BubbleSeconds = value);
            AddOptions("前台额度查询间隔", new[] { "10 秒", "15 秒", "60 秒" }, new[] { 10, 15, 60 },
                settings.QuotaRefreshSeconds, value => settings.QuotaRefreshSeconds = value);
            _quiet = PanelTheme.Button("", () => {
                var now = DateTimeOffset.Now;
                settings.QuietUntil = settings.QuietUntil > now ? DateTimeOffset.MinValue : now.AddMinutes(30);
                UpdateQuiet();
                _apply();
            });
            Children.Add(_quiet);
            UpdateQuiet();
            Group("提醒与同步");
            AddCorners();
            var shortcuts = PanelTheme.Text("中键打开设置，Ctrl + 滚轮调整大小。面板内按 Ctrl + 1–7 切换页面，F5 刷新，Esc 收起。", 12, PanelTheme.Muted);
            shortcuts.TextWrapping = TextWrapping.Wrap;
            shortcuts.Margin = new Thickness(0, 8, 0, 0);
            Children.Add(shortcuts);
            Group("位置与操作");
            AddDialogue();
            Group("对白");
            var about = PanelTheme.Text("白龙额度   v" + typeof(SettingsView).Assembly.GetName().Version.ToString(3), 11, PanelTheme.Muted);
            about.HorizontalAlignment = HorizontalAlignment.Center;
            about.Margin = new Thickness(0, 0, 0, 8);
            Children.Add(about);
            UpdateCorner();
        }

        private readonly Button _quiet;
        private int _sectionStart;

        private void Group(string section)
        {
            var stack = new StackPanel();
            var title = PanelTheme.Text(section, 14, PanelTheme.Purple, true);
            title.Margin = new Thickness(0, 0, 0, 10);
            stack.Children.Add(title);
            while (Children.Count > _sectionStart)
            {
                var child = Children[_sectionStart];
                Children.RemoveAt(_sectionStart);
                stack.Children.Add(child);
            }
            Children.Add(PanelTheme.Card(stack));
            _sectionStart = Children.Count;
        }

        private void UpdateQuiet()
        {
            var until = _settings.QuietUntil;
            bool quiet = until > DateTimeOffset.Now;
            _quiet.Content = quiet ? "恢复提醒  ·  已暂停至 " + until.LocalDateTime.ToString("HH:mm") : "暂停自动提醒 30 分钟";
            PanelTheme.Highlight(_quiet, quiet);
        }

        public void SetMotion(bool enabled) { _bubblePreview.SetMotion(enabled); }

        public void UpdateCorner()
        {
            foreach (var corner in _corners)
                PanelTheme.Highlight(corner.Value, !_settings.Position.HasValue && corner.Key == _settings.Corner);
        }

        public void UpdateBubblePreview(QuotaSample quota, LocalUsage session, bool loading, DateTimeOffset now, string status)
        {
            UpdateQuiet();
            _bubblePreview.SetLimits(quota, session, loading, now, status: status);
        }

        private void AddOptions<T>(string title, string[] labels, T[] values, T current, Action<T> change)
        {
            Children.Add(PanelTheme.Text(title, 12.5, bold: true));
            var row = new UniformGrid { Columns = values.Length, Margin = new Thickness(0, 6, 0, 10) };
            for (int i = 0; i < values.Length; i++)
            {
                T option = values[i];
                int index = i;
                var button = PanelTheme.Button(labels[i], () => {
                    change(option);
                    for (int j = 0; j < row.Children.Count; j++) PanelTheme.Highlight((Button)row.Children[j], index == j);
                    _apply();
                }, EqualityComparer<T>.Default.Equals(option, current));
                button.Padding = new Thickness(1, 6, 1, 6);
                AddCell(row, button);
            }
            Children.Add(row);
        }

        private void AddSlider(string title, int min, int max, int value, string suffix, Action<int> apply)
        {
            var indicator = PanelTheme.Text(value + suffix, 12, PanelTheme.Purple, true);
            Children.Add(PanelTheme.Row(PanelTheme.Text(title, 13, bold: true), indicator));
            var slider = PanelTheme.Slider(min, max, value);
            AutomationProperties.SetName(slider, title);
            slider.Margin = new Thickness(0, 4, 0, 13);
            slider.ValueChanged += (sender, args) => {
                int amount = (int)Math.Round(args.NewValue);
                indicator.Text = amount + suffix;
                apply(amount);
                _apply();
            };
            Children.Add(slider);
        }

        private void AddBubbleSize()
        {
            var indicator = PanelTheme.Text("", 12, PanelTheme.Purple, true);
            Children.Add(PanelTheme.Row(PanelTheme.Text("气泡大小", 13, bold: true), indicator));
            var row = new UniformGrid { Columns = 6, Margin = new Thickness(0, 7, 0, 2) };
            var preview = new Border { Child = _bubblePreview, ClipToBounds = true, Margin = new Thickness(0, 0, 0, 10) };
            Action fitPreview = () => {
                double width = preview.ActualWidth > 0 ? preview.ActualWidth : TelemetryPanel.PanelWidth - 50;
                _bubblePreview.ArrangePreview(_settings.BubbleSize / 100.0, Math.Max(150, width));
            };
            preview.SizeChanged += (sender, args) => { if (args.WidthChanged) fitPreview(); };
            var presets = new Dictionary<int, Button>();
            Action update = () => {
                double scale = _settings.BubbleSize / 100.0;
                bool compact = WidgetLayout.UsesCompactBubble(scale);
                double width = compact ? WidgetView.CompactBubbleWidth * WidgetLayout.CompactScale(scale) : WidgetView.BubbleWidth * scale;
                double height = compact ? WidgetView.CompactBubbleHeight * WidgetLayout.CompactScale(scale) : WidgetView.BubbleHeight * scale;
                indicator.Text = _settings.BubbleSize + "% · " + Math.Round(width) + "×" + Math.Round(height);
                foreach (var item in presets) PanelTheme.Highlight(item.Value, item.Key == _settings.BubbleSize);
                row.Children[0].IsEnabled = _settings.BubbleSize > 65;
                row.Children[5].IsEnabled = _settings.BubbleSize < 160;
                fitPreview();
            };
            Action<int> set = value => {
                _settings.BubbleSize = Math.Max(65, Math.Min(160, value));
                update();
                _apply();
            };
            AddCell(row, PanelTheme.Button("−", () => set(_settings.BubbleSize - 5)));
            AddBubblePreset(row, presets, "小", 80, set);
            AddBubblePreset(row, presets, "默认", 100, set);
            AddBubblePreset(row, presets, "大", 125, set);
            AddBubblePreset(row, presets, "超大", 150, set);
            AddCell(row, PanelTheme.Button("+", () => set(_settings.BubbleSize + 5)));
            Children.Add(row);
            Children.Add(preview);
            update();
        }

        private static void AddBubblePreset(UniformGrid row, Dictionary<int, Button> presets, string title, int size, Action<int> set)
        {
            var button = PanelTheme.Button(title, () => set(size));
            presets[size] = button;
            AddCell(row, button);
        }

        private void AddDialogue()
        {
            var count = PanelTheme.Text("", 11, PanelTheme.Muted);
            Children.Add(PanelTheme.Row(PanelTheme.Text("自定义气泡台词", 13, bold: true), count));
            var lines = new ListBox {
                FontFamily = PanelTheme.Font, FontSize = 11, BorderBrush = PanelTheme.Line, Background = PanelTheme.Paper, Foreground = PanelTheme.Ink,
                MinHeight = 30, MaxHeight = 100, Margin = new Thickness(0, 5, 0, 0)
            };
            AutomationProperties.SetName(lines, "已添加台词");
            var entry = new TextBox {
                FontFamily = PanelTheme.Font, FontSize = 12, MaxLength = 80, Padding = new Thickness(7, 5, 7, 5),
                Margin = new Thickness(0, 0, 7, 0), BorderBrush = PanelTheme.Line,
                Background = PanelTheme.Paper, Foreground = PanelTheme.Ink, CaretBrush = PanelTheme.Purple,
                VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "输入台词后按 Enter 添加"
            };
            AutomationProperties.SetName(entry, "输入自定义台词");
            var note = PanelTheme.Text("可用 {quota_5h}、{quota_week}、{context_pct}、{tokens}、{model}", 10.5, PanelTheme.Muted);
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(0, 6, 0, 0);
            Button remove = null;
            Action update = () => {
                count.Text = _settings.Lines.Count + " 条";
                lines.Items.Clear();
                foreach (string line in _settings.Lines) lines.Items.Add(line);
                lines.Visibility = _settings.Lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                remove.Visibility = lines.Visibility;
                remove.IsEnabled = false;
            };
            Action add = () => {
                string value = WidgetSettings.NormalizeLine(entry.Text);
                if (_settings.Lines.Count >= 50 || value == null) return;
                _settings.Lines.Add(value);
                entry.Clear();
                update();
                _apply();
            };
            remove = PanelTheme.Button("删除选中台词", () => {
                if (lines.SelectedIndex < 0) return;
                _settings.Lines.RemoveAt(lines.SelectedIndex);
                update();
                _apply();
            });
            remove.HorizontalAlignment = HorizontalAlignment.Right;
            remove.Margin = new Thickness(0, 6, 0, 0);
            lines.SelectionChanged += (sender, args) => remove.IsEnabled = lines.SelectedIndex >= 0;
            entry.KeyDown += (sender, args) => {
                if (args.Key != System.Windows.Input.Key.Enter) return;
                add();
                args.Handled = true;
            };
            var input = PanelTheme.Row(entry, PanelTheme.Button("+ 添加台词", add, true));
            input.Margin = new Thickness(0, 8, 0, 0);
            Children.Add(input);
            Children.Add(note);
            Children.Add(lines);
            Children.Add(remove);
            update();
        }

        private void AddToggle(string title, Func<bool> read, Action<bool> change, string enabled, string disabled)
        {
            Button button = null;
            Action update = () => {
                button.Content = read() ? enabled : disabled;
                PanelTheme.Highlight(button, read());
            };
            button = PanelTheme.Button(enabled, () => {
                change(!read());
                update();
                _apply();
            });
            AutomationProperties.SetName(button, title);
            button.MinWidth = 68;
            update();
            var row = PanelTheme.Row(PanelTheme.Text(title, 12, bold: true), button);
            row.Margin = new Thickness(0, 0, 0, 6);
            Children.Add(row);
        }

        private void AddCorners()
        {
            Children.Add(PanelTheme.Row(PanelTheme.Text("快速摆放", 13, bold: true), PanelTheme.Text("拖动松手后记住位置", 11, PanelTheme.Muted)));
            var row = new UniformGrid { Columns = 4, Margin = new Thickness(0, 7, 0, 2) };
            AddCorner(row, DockCorner.BottomRight, "右下角");
            AddCorner(row, DockCorner.BottomLeft, "左下角");
            AddCorner(row, DockCorner.TopRight, "右上角");
            AddCorner(row, DockCorner.TopLeft, "左上角");
            Children.Add(row);
        }

        private void AddCorner(UniformGrid row, DockCorner corner, string title)
        {
            var button = PanelTheme.Button(title, () => {
                _settings.Corner = corner;
                _settings.Position = null;
                UpdateCorner();
                _apply();
            });
            _corners[corner] = button;
            AddCell(row, button);
        }

        private static void AddCell(UniformGrid row, Button button)
        {
            button.Margin = new Thickness(2, 0, 2, 4);
            button.Padding = new Thickness(1, 6, 1, 6);
            row.Children.Add(button);
        }
    }
}
