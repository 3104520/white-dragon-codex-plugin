using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace DragonQuota
{
    internal enum PanelPage { Summary, Context, Plugins, Gallery, Settings, Usage, Routing }

    internal sealed partial class TelemetryPanel : Window
    {
        public const double PanelWidth = 404;
        private readonly WidgetSettings _settings;
        private readonly DragonArt _art;
        private readonly Action _changed;
        private readonly Action _refetch;
        private readonly Action _layout;
        private IridescentRim _rim = new IridescentRim();
        private readonly DockPanel _layoutRoot = new DockPanel();
        private readonly ScrollViewer _scroller;
        private readonly StackPanel _body = new StackPanel();
        private readonly DockPanel _toolbar = new DockPanel();
        private readonly UniformGrid _tabs = new UniformGrid { Columns = 7 };
        private readonly Border _shell;
        private readonly Action<DragonPose> _preview;
        private readonly Image _avatar = new Image { Width = 38, Height = 38, Margin = new Thickness(0, 0, 9, 0) };
        private TextBlock _syncText;
        private bool _closed;
        private readonly PluginView _plugins = new PluginView();
        private bool _cloudQuery;
        private SessionSnapshot _sessions = new SessionSnapshot();
        private LocalUsage _session;
        private QuotaSample _quota;
        private string _quotaStatus;
        private string _copyMessage;
        private DateTimeOffset _copyUntil;
        private bool _loading;
        private DateTimeOffset _at;
        private ComboBox _sessionPicker;
        private Button _refresh;
        private Button _copy;
        private SettingsView _preferences;
        private StackPanel _contextDetails;
        private string _choices;
        private bool _populating;

        public PanelPage Page { get; private set; }
        public double PanelHeight { get { return Page == PanelPage.Summary ? 510 : Page == PanelPage.Gallery ? 608 : 618; } }

        public TelemetryPanel(WidgetSettings settings, DragonArt art, Action changed, Action refetch, Action layout, Action<DragonPose> preview = null)
        {
            _settings = settings;
            _art = art;
            _changed = changed;
            _refetch = refetch;
            _layout = layout;
            _preview = preview ?? (pose => { });
            _plugins.CloudRequested += () => LoadPlugins(true, true);
            _at = DateTimeOffset.Now;
            Title = "白龙额度详情";
            Width = PanelWidth;
            Height = PanelHeight;
            ShowInTaskbar = false;
            ShowActivated = true;
            Topmost = true;
            WindowStyle = WindowStyle.None;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            WidgetFonts.SmoothText(this);
            _shell = new Border {
                Background = PanelTheme.Surface, BorderBrush = _rim.Brush,
                BorderThickness = new Thickness(1.6), CornerRadius = new CornerRadius(20),
                Padding = new Thickness(13, 12, 13, 5), Child = _layoutRoot
            };
            WidgetFonts.SmoothText(_shell);
            Content = _shell;
            RenderOptions.SetBitmapScalingMode(_avatar, BitmapScalingMode.HighQuality);
            _rim.Enable(_settings.Motion);
            IsVisibleChanged += (sender, args) => {
                _rim.SetVisible(IsVisible);
                if (IsVisible && Page == PanelPage.Plugins) LoadPlugins(false);
                if (IsVisible && Page == PanelPage.Usage) LoadArchive(false);
            };
            Closed += (sender, args) => { _closed = true; _rim.SetVisible(false); };
            _toolbar.Margin = new Thickness(2, 0, 0, 10);
            var tabFrame = new Border { Background = PanelTheme.Tint, Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 11), CornerRadius = new CornerRadius(12), Child = _tabs };
            DockPanel.SetDock(_toolbar, Dock.Top);
            DockPanel.SetDock(tabFrame, Dock.Top);
            _layoutRoot.Children.Add(_toolbar);
            _layoutRoot.Children.Add(tabFrame);
            _scroller = new ScrollViewer {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _body
            };
            PanelTheme.StyleScroll(_scroller);
            _layoutRoot.Children.Add(_scroller);
            _shell.SizeChanged += (s, e) => {
                if (e.WidthChanged) _avatar.Visibility = e.NewSize.Width < 340 ? Visibility.Collapsed : Visibility.Visible;
            };
            PreviewKeyDown += (sender, args) => {
                if (args.Key == Key.Escape && (_sessionPicker == null || !_sessionPicker.IsDropDownOpen)) Hide();
                else if (args.Key == Key.F5 && Page == PanelPage.Plugins) LoadPlugins(true);
                else if (args.Key == Key.F5 && Page == PanelPage.Usage) LoadArchive(true);
                else if (args.Key == Key.F5 && !_loading) _refetch();
                else if (Keyboard.Modifiers == ModifierKeys.Control && args.Key >= Key.D1 && args.Key <= Key.D7)
                    SetPage((PanelPage)((int)args.Key - (int)Key.D1));
                else return;
                args.Handled = true;
            };
            SetPage(PanelPage.Summary);
        }

        public void SyncAppearance(bool changed)
        {
            _rim.Enable(_settings.Motion);
            if (_preferences != null) _preferences.SetMotion(_settings.Motion);
            if (changed)
            {
                _rim.SetVisible(false);
                _rim = new IridescentRim();
                _rim.Enable(_settings.Motion);
                _rim.SetVisible(IsVisible);
                _shell.BorderBrush = _rim.Brush;
                _shell.Background = PanelTheme.Surface;
                ((Border)_tabs.Parent).Background = PanelTheme.Tint;
                _plugins.Restyle();
                double offset = _scroller.VerticalOffset;
                SetPage(Page);
                _scroller.ScrollToVerticalOffset(offset);
            }
            UpdateHeader();
        }

        public void SetPage(PanelPage page)
        {
            Page = page;
            _sessionPicker = null;
            _choices = null;
            _refresh = _copy = null;
            _preferences = null;
            _contextDetails = null;
            _toolbar.Children.Clear();
            _tabs.Children.Clear();
            _body.Children.Clear();
            AddHeaderButton("\uE8BB", "关闭面板  Esc", Hide);
            if (page == PanelPage.Summary) _copy = AddHeaderButton("\uE8C8", "复制额度摘要", CopyQuota);
            if (page == PanelPage.Plugins)
                _refresh = AddHeaderButton("\uE72C", "刷新插件列表  F5", () => LoadPlugins(true));
            else if (page == PanelPage.Usage)
                _refresh = AddHeaderButton("\uE72C", "刷新用量  F5", () => LoadArchive(true));
            else if (page == PanelPage.Summary || page == PanelPage.Context)
                _refresh = AddHeaderButton("\uE72C", "立即刷新  F5", _refetch);
            DockPanel.SetDock(_avatar, Dock.Left);
            _toolbar.Children.Add(_avatar);
            var heading = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            heading.Children.Add(Heading("白龙额度", 17));
            _syncText = PanelTheme.Text("", 11.5, PanelTheme.Muted);
            heading.Children.Add(_syncText);
            _toolbar.Children.Add(heading);

            string[] labels = { "概览", "会话", "插件", "表情", "设置", "用量", "路由" };
            foreach (PanelPage tab in Enum.GetValues(typeof(PanelPage)))
            {
                string label = labels[(int)tab];
                var button = PanelTheme.Button(label, () => { if (Page != tab) SetPage(tab); });
                button.Background = tab == page ? PanelTheme.Paper : Brushes.Transparent;
                button.Foreground = tab == page ? PanelTheme.Purple : PanelTheme.Muted;
                button.BorderBrush = tab == page ? PanelTheme.Line : Brushes.Transparent;
                button.Padding = new Thickness(0, 6, 0, 6);
                button.ToolTip = label + "   Ctrl+" + ((int)tab + 1);
                AutomationProperties.SetName(button, label + (tab == page ? "，当前页" : ""));
                _tabs.Children.Add(button);
            }
            if (page == PanelPage.Usage) BuildUsage();
            if (page == PanelPage.Routing) BuildRouting();
            if (page == PanelPage.Settings)
            {
                _preferences = new SettingsView(_settings, _art, _changed);
                _body.Children.Add(_preferences);
            }
            if (page == PanelPage.Gallery)
                _body.Children.Add(new GalleryView(_settings, _art, _changed, _preview));
            if (page == PanelPage.Plugins)
            {
                _body.Children.Add(_plugins);
                if (IsVisible) LoadPlugins(false);
            }
            RenderData();
            _scroller.ScrollToTop();
            _layout();
        }

        private Button AddHeaderButton(string glyph, string name, Action click)
        {
            var button = PanelTheme.Button(glyph, click);
            button.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            button.FontSize = 14;
            button.FontWeight = FontWeights.Normal;
            button.Background = PanelTheme.Paper;
            button.ToolTip = name;
            button.MinWidth = button.Height = 32;
            button.Padding = new Thickness(8, 0, 8, 0);
            button.Margin = new Thickness(5, 0, 0, 0);
            AutomationProperties.SetName(button, name);
            DockPanel.SetDock(button, Dock.Right);
            _toolbar.Children.Add(button);
            return button;
        }

        private async void LoadPlugins(bool force, bool cloud = false)
        {
            if (!_plugins.ShouldRefresh(force)) return;
            _cloudQuery = cloud;
            _plugins.Loading = true;
            RenderData();
            var proxy = _settings.Proxy;
            var result = await System.Threading.Tasks.Task.Run(() => PluginCatalog.ReadAsync(cloud, proxy));
            if (_closed) return;
            _plugins.Finish(result, cloud);
            _cloudQuery = false;
            if (Page == PanelPage.Plugins) RenderData();
        }

        public void UpdateHeader()
        {
            bool busy = _session != null && _session.IsWorking(_at);
            bool quiet = _settings.QuietUntil > _at;
            _avatar.Source = _art.Get(quiet ? DragonPose.Sleep : busy ? DragonPose.Thinking : DragonPose.Idle);
            string state = quiet ? "免打扰至 " + _settings.QuietUntil.LocalDateTime.ToString("HH:mm") :
                busy ? "思考中" : _session == null ? "等待会话" : "待机中";
            string time = _quotaStatus ?? (_quota == null ? "等待额度" : "已同步 · " + QuotaRefresh.Age(_quota.At, _at));
            _syncText.Text = state + "   ·   " + time;
            _syncText.ToolTip = _syncText.Text;
        }

        public void UpdateData(SessionSnapshot sessions, LocalUsage session, QuotaSample quota, bool loading, DateTimeOffset now,
            string quotaStatus = null)
        {
            _sessions = sessions;
            _session = session;
            _quota = quota;
            _quotaStatus = quotaStatus;
            _loading = loading;
            _at = now;
            RenderData();
        }

        public void SyncCorner()
        {
            if (_preferences != null) _preferences.UpdateCorner();
        }

        private void RenderData()
        {
            UpdateHeader();
            if (_refresh != null)
            {
                bool waiting = Page == PanelPage.Plugins ? _plugins.Loading : Page == PanelPage.Usage ? _archiveBusy : _loading;
                _refresh.IsEnabled = !waiting;
                _refresh.Content = waiting ? "\uE895" : "\uE72C";
            }
            if (_copy != null)
            {
                _copy.Content = _at < _copyUntil ? _copyMessage : "\uE8C8";
                _copy.IsEnabled = _quota != null;
            }
            if (Page == PanelPage.Summary) RenderSummary();
            if (Page == PanelPage.Context) RenderContext();
            if (Page == PanelPage.Routing || Page == PanelPage.Usage) UpdateLiveCard();
            if (Page == PanelPage.Usage && IsVisible) LoadArchive(false);
            if (Page == PanelPage.Plugins) _plugins.UpdateSession(_session, _cloudQuery);
            if (_preferences != null) _preferences.UpdateBubblePreview(_quota, _session, _loading, _at, _quotaStatus);
        }

        private void RenderContext()
        {
            if (_sessionPicker != null && _sessionPicker.IsDropDownOpen) return;
            if (_sessionPicker == null)
            {
                _sessionPicker = PanelTheme.SessionPicker();
                AutomationProperties.SetName(_sessionPicker, "选择要观察的 Codex 会话");
                _sessionPicker.SelectionChanged += (sender, args) => {
                    var item = _sessionPicker.SelectedItem as SessionOption;
                    if (_populating || item == null) return;
                    _settings.PinnedSession = item.Id;
                    _session = _sessions.Select(item.Id);
                    _changed();
                    if (!_sessionPicker.IsDropDownOpen) RenderContext();
                };
                _sessionPicker.DropDownClosed += (sender, args) => RenderContext();
                _body.Children.Add(Heading("会话来源", 12));
                _body.Children.Add(_sessionPicker);
                _contextDetails = new StackPanel();
                _body.Children.Add(_contextDetails);
            }
            var options = new List<SessionOption> { new SessionOption(null, "自动 · 最近 Codex 会话") };
            options.AddRange(_sessions.Recent.Select(item => new SessionOption(item.Id,
                WidgetView.LocalTime(item.At, _at) + "  ·  " + (item.Model ?? "Codex") + "  ·  " + ShortId(item.Id))));
            if (_settings.PinnedSession != null && !options.Any(item => item.Id == _settings.PinnedSession))
                options.Add(new SessionOption(_settings.PinnedSession, "固定会话 · 暂无可读记录"));
            string signature = String.Join("\n", options.Select(item => item.Id + "|" + item.Label));
            if (_choices != signature)
            {
                _populating = true;
                _sessionPicker.ItemsSource = options;
                _sessionPicker.SelectedItem = options.First(item => item.Id == _settings.PinnedSession);
                _populating = false;
                _choices = signature;
            }
            _contextDetails.Children.Clear();
            AddContextMeter(_contextDetails);
            _contextDetails.Children.Add(PanelTheme.Rule());
            AddUsage(_contextDetails);
            if (_session == null) return;
            AddOptionalUsage("推理 Token · 计入输出", _session.Reasoning);
            AddOptionalUsage("缓存写入 Token", _session.CacheWrite);
            _contextDetails.Children.Add(PanelTheme.Rule());
            _contextDetails.Children.Add(Heading("最近轮次"));
            if (_session.RecentTurns.Length == 0) _contextDetails.Children.Add(Muted("尚无已结束的轮次。"));
            else _contextDetails.Children.Add(TurnChart(_session.RecentTurns));
            foreach (var turn in _session.RecentTurns)
            {
                string details = turn.Completed ? "+" + PanelTheme.Count(turn.Tokens) + " tok" : "已中断";
                if (turn.OutputRate.HasValue && turn.Completed) details += " · " + Rate(turn.OutputRate.Value);
                var row = PanelTheme.Row(Muted(WidgetView.LocalTime(turn.At, _at) + " · " + turn.Tools + " 次工具"), PanelTheme.Text(details, 11.5));
                row.Margin = new Thickness(0, 7, 0, 0);
                _contextDetails.Children.Add(row);
            }
            if (_session.TopTools.Length == 0) return;
            _contextDetails.Children.Add(PanelTheme.Rule());
            _contextDetails.Children.Add(Heading("常用工具"));
            foreach (var tool in _session.TopTools)
            {
                var row = PanelTheme.Row(Muted(tool.Key), PanelTheme.Text(tool.Value + " 次", 11.5));
                row.Margin = new Thickness(0, 6, 0, 0);
                _contextDetails.Children.Add(row);
            }
        }

        private void AddContextMeter(Panel panel)
        {
            double? usage = _session == null ? null : _session.ContextPercent;
            string label = usage.HasValue ? PanelTheme.Count(_session.ContextUsed) + " / " + PanelTheme.Count(_session.ContextLimit) +
                "  ·  " + PanelTheme.Percent(usage) : "等待上下文记录";
            Brush color = usage > 90 ? PanelTheme.Rose : usage > 75 ? PanelTheme.Amber : PanelTheme.Purple;
            panel.Children.Add(PanelTheme.Row(Heading("上下文长度"), PanelTheme.Text(label, 11.5, _rim.Accent(color), true, WidgetFonts.Mono)));
            panel.Children.Add(PanelTheme.Progress(usage, color));
            if (_session != null) panel.Children.Add(Muted("上下文已压缩 " + _session.Compactions + " 次"));
        }

        private void AddUsage(Panel panel)
        {
            string summary = _session == null ? "" : _session.Turns + " 轮  ·  " + _session.Tools + " 次工具";
            panel.Children.Add(PanelTheme.Row(Heading("本会话已用 Token"), Muted(summary)));
            var metrics = new Grid { Margin = new Thickness(0, 8, 0, 7) };
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            metrics.ColumnDefinitions.Add(new ColumnDefinition());
            var cache = Metric("缓存命中率", PanelTheme.Percent(_session == null ? null : _session.CachePercent), PanelTheme.Green);
            Grid.SetColumn(cache, 2);
            metrics.Children.Add(Metric("累计 Token", PanelTheme.Count(_session == null ? null : _session.TotalTokens), PanelTheme.Ink));
            metrics.Children.Add(cache);
            panel.Children.Add(metrics);
            if (_session == null) return;
            var tokens = Muted("新输入 " + PanelTheme.Count(_session.NewInput) + "   ·   缓存读 " +
                PanelTheme.Count(_session.CacheRead) + "   ·   输出 " + PanelTheme.Count(_session.Output));
            tokens.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(tokens);
            var previous = _session.LatestCompletion;
            if (previous != null && previous.OutputRate.HasValue)
            {
                var speed = Muted("最近一轮平均输出 " + Rate(previous.OutputRate.Value));
                speed.Margin = new Thickness(0, 3, 0, 0);
                panel.Children.Add(speed);
            }
        }

        private void AddOptionalUsage(string label, long? count)
        {
            if (!count.HasValue) return;
            var row = PanelTheme.Row(Muted(label), PanelTheme.Text(PanelTheme.Count(count), 11.5));
            row.Margin = new Thickness(0, 6, 0, 0);
            _contextDetails.Children.Add(row);
        }

        private void CopyQuota()
        {
            if (_quota == null) return;
            var now = DateTimeOffset.Now;
            var lines = new List<string> { "Codex 额度", _quotaStatus ?? "记录于 " + WidgetView.LocalTime(_quota.At, now) };
            foreach (var pool in new[] { _quota }.Concat(_quota.OtherPools))
            {
                lines.Add((pool.Name ?? "Codex") + " · " + WidgetView.LocalTime(pool.At, now));
                if (pool.OrdinaryUsageAllowed == false) lines.Add("常规额度暂不可用");
                if (pool.SpendControlReached == true) lines.Add("已达到支出上限");
                if (pool.IndividualRemaining.HasValue)
                    lines.Add("个人支出限额 · " + (pool.IndividualReset <= now ? "等待同步" : "剩余 " + PanelTheme.Percent(pool.IndividualRemaining)));
                if (pool.ResetCredits > 0) lines.Add("可用重置次数 · " + pool.ResetCredits);
                foreach (var window in new[] { pool.Short, pool.Long })
                {
                    if (window == null) continue;
                    bool expired = window.ResetsAt.HasValue && window.ResetsAt.Value <= now;
                    var value = expired ? "等待同步" : "剩余 " + WidgetView.Percent(window.Remaining);
                    lines.Add(WidgetView.WindowName(window) + " · " + value +
                        (window.ResetsAt.HasValue ? " · 重置 " + window.ResetsAt.Value.LocalDateTime.ToString("MM-dd HH:mm") : ""));
                }
            }
            try
            {
                Clipboard.SetText(String.Join(Environment.NewLine, lines));
                _copyMessage = "\uE73E";
            }
            catch (System.Runtime.InteropServices.ExternalException) { _copyMessage = "\uE711"; }
            _copyUntil = now.AddSeconds(3);
            _copy.Content = _copyMessage;
        }

        private void AddRate(Panel panel, RateWindow window)
        {
            if (window == null) return;
            bool expired = window.ResetsAt.HasValue && window.ResetsAt.Value <= _at;
            var color = expired ? PanelTheme.Muted : PanelTheme.QuotaColor(window.Remaining);
            var right = PanelTheme.Text(expired ? "等待同步" : "", 11, expired ? _rim.Accent(color) : _rim.Ink, true);
            if (!expired)
            {
                right.Inlines.Add(new Run("剩 "));
                right.Inlines.Add(new Run(WidgetView.Percent(window.Remaining)) { Foreground = _rim.QuotaInk });
                if (window.ResetsAt.HasValue) right.Inlines.Add(new Run("  ·  " + WidgetView.ResetText(window, _at)));
            }
            panel.Children.Add(PanelTheme.Row(PanelTheme.Text(WidgetView.WindowName(window), 11.5, _rim.Ink), right));
            panel.Children.Add(PanelTheme.Progress(expired ? (double?)null : window.Remaining, color));
        }

        private Border Metric(string title, string value, Brush color)
        {
            var content = new StackPanel();
            content.Children.Add(Muted(title));
            content.Children.Add(PanelTheme.Text(value, 17, color == PanelTheme.Ink ? _rim.Ink : _rim.Accent(color), true, WidgetFonts.Mono));
            return new Border {
                Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(9),
                Background = PanelTheme.Tint, Child = content
            };
        }

        private TextBlock Heading(string text, double size = 13) { return PanelTheme.Text(text, size, _rim.Ink, true); }
        private TextBlock Muted(string text) { return PanelTheme.Text(text, 12, PanelTheme.Muted); }
        private static string Rate(double value) { return value.ToString("0.#", CultureInfo.InvariantCulture) + " tok/s"; }
        private static string ShortId(string id) { return id.Length <= 7 ? id : id.Substring(id.Length - 7); }

        private sealed class SessionOption
        {
            public readonly string Id;
            public readonly string Label;
            public SessionOption(string id, string label) { Id = id; Label = label; }
            public override string ToString() { return Label; }
        }
    }
}
