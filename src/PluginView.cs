using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DragonQuota
{
    internal sealed class PluginView : StackPanel
    {
        private InstalledPlugin[] _installed;
        private DateTimeOffset _lastRead;
        private bool _failed;
        private LocalUsage _session;
        private readonly StackPanel _list = new StackPanel();
        private readonly StackPanel _calls = new StackPanel();
        private TextBox _search;
        private TextBlock _status;
        private bool _enabledOnly;
        public bool Loading;
        private Button _cloud;
        private bool _cloudFailed;
        private bool _withCloud;
        public event Action CloudRequested;

        public PluginView() { Restyle(); }

        public void Restyle()
        {
            string query = _search == null ? "" : _search.Text;
            Children.Clear();
            var toolbar = new StackPanel();
            _status = PanelTheme.Text("", 12, PanelTheme.Muted);
            toolbar.Children.Add(PanelTheme.Row(PanelTheme.Text("已安装插件", 14, bold: true), _status));
            _search = new TextBox {
                Text = query, FontFamily = PanelTheme.Font, FontSize = 12.5, MaxLength = 80,
                VerticalContentAlignment = VerticalAlignment.Center, Background = PanelTheme.Paper, Foreground = PanelTheme.Ink,
                BorderBrush = PanelTheme.Lavender, CaretBrush = PanelTheme.Purple,
                Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(8, 4, 8, 4)
            };
            AutomationProperties.SetName(_search, "搜索插件名或来源");
            _search.TextChanged += (s, e) => RenderList();
            var input = new Grid();
            var hint = PanelTheme.Text("搜索名称或来源", 12, PanelTheme.Muted);
            hint.Margin = new Thickness(10, 0, 12, 0);
            hint.IsHitTestVisible = false;
            Action syncHint = () => hint.Visibility = _search.Text.Length > 0 || _search.IsKeyboardFocused ? Visibility.Collapsed : Visibility.Visible;
            _search.TextChanged += (s, e) => syncHint();
            _search.IsKeyboardFocusedChanged += (s, e) => syncHint();
            input.Children.Add(_search);
            input.Children.Add(hint);
            syncHint();
            Button filter = null;
            filter = PanelTheme.Button("仅启用", () => {
                _enabledOnly = !_enabledOnly;
                PanelTheme.Highlight(filter, _enabledOnly);
                RenderList();
            }, _enabledOnly);
            var row = PanelTheme.Row(input, filter);
            row.Margin = new Thickness(0, 10, 0, 0);
            toolbar.Children.Add(row);
            _cloud = PanelTheme.Button("查询云端插件", () => {
                if (!Loading && CloudRequested != null) CloudRequested();
            });
            _cloud.ToolTip = "按需通过 Codex 同步远程目录，失败时仍可浏览本机列表。";
            _cloud.Margin = new Thickness(0, 7, 0, 0);
            toolbar.Children.Add(_cloud);
            Children.Add(PanelTheme.Card(toolbar));
            Children.Add(_calls);
            Children.Add(_list);
            RenderList();
            RenderCalls();
        }

        public bool ShouldRefresh(bool force)
        {
            return !Loading && (force || _installed == null || DateTimeOffset.UtcNow - _lastRead > TimeSpan.FromSeconds(60));
        }

        public void Finish(InstalledPlugin[] plugins, bool cloud = false)
        {
            _cloudFailed = cloud && (plugins == null || !plugins.Any(p => p.Source == "openai-curated-remote"));
            _failed = !cloud && plugins == null;
            Loading = false;
            if (!_failed && !_cloudFailed)
            {
                _lastRead = DateTimeOffset.UtcNow;
                _installed = plugins;
                _withCloud = cloud;
            }
            RenderList();
        }

        public void UpdateSession(LocalUsage session, bool cloud = false)
        {
            _cloud.IsEnabled = !Loading;
            _cloud.Content = Loading && cloud ? "正在查询云端，仍可浏览本机列表…" :
                _cloudFailed ? "未返回云端条目 · 点击重试" : _withCloud ? "已含云端插件 · 再次同步" : "查询云端插件";
            if (Loading && !cloud) _status.Text = "正在读取…";
            if (_session == session) return;
            _session = session;
            RenderCalls();
        }

        private void RenderCalls()
        {
            _calls.Children.Clear();
            if (_session == null || _session.NamedTools.Length == 0) return;
            var content = new StackPanel();
            content.Children.Add(PanelTheme.Row(PanelTheme.Text("会话工具", 13, bold: true),
                PanelTheme.Text(_session.Tools + " 次调用", 12, PanelTheme.Purple, true)));
            var tools = _session.NamedTools;
            foreach (var call in tools.Take(5))
            {
                var name = PanelTheme.Text(call.Key, 12, PanelTheme.Ink, false, WidgetFonts.Mono);
                name.ToolTip = call.Key;
                var row = PanelTheme.Row(name, PanelTheme.Text(call.Value + " 次", 12, PanelTheme.Muted));
                row.Margin = new Thickness(0, 5, 0, 0);
                content.Children.Add(row);
            }
            var caption = PanelTheme.Text("仅统计日志中明确记录的工具，exec 可能包含多次操作。", 11.5, PanelTheme.Muted);
            caption.TextWrapping = TextWrapping.Wrap;
            caption.Margin = new Thickness(0, 6, 0, 0);
            content.Children.Add(caption);
            _calls.Children.Add(PanelTheme.Card(content, PanelTheme.Tint, 11));
        }

        private void RenderList()
        {
            _list.Children.Clear();
            if (_status == null) return;
            _status.Text = Loading ? "正在读取…" : _installed == null ? "未取得列表" :
                (_failed || (_cloudFailed && _withCloud) ? "缓存 · " : "") + _installed.Count(p => p.Enabled) + " 已启用 / " + _installed.Length + " 已安装";
            if (_failed)
            {
                var error = PanelTheme.Text("本机插件列表读取失败，请按 F5 重试，或检查 Codex 版本。", 12, PanelTheme.Rose);
                error.TextWrapping = TextWrapping.Wrap;
                _list.Children.Add(PanelTheme.Card(error));
            }
            if (_installed == null) return;
            string query = _search.Text.Trim();
            var matches = _installed.Where(p => (!_enabledOnly || p.Enabled) &&
                (p.Name + " " + p.Source).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (matches.Length == 0)
                _list.Children.Add(PanelTheme.Card(PanelTheme.Text(_installed.Length == 0 ? "尚未安装插件" : "没有匹配的插件", 12, PanelTheme.Muted)));
            foreach (var group in matches.GroupBy(p => p.Source))
            {
                string source = group.Key;
                string label = source == "openai-primary-runtime" ? "OpenAI 运行时" :
                    source == "openai-bundled" ? "Codex 内置" :
                    source == "openai-curated-remote" ? "精选插件" : source;
                var section = new StackPanel();
                var title = PanelTheme.Text(String.IsNullOrEmpty(label) ? "其他来源" : label, 12, PanelTheme.Purple, true);
                title.ToolTip = source;
                section.Children.Add(title);
                foreach (var item in group)
                {
                    var names = new StackPanel();
                    var name = PanelTheme.Text(item.Name == "white-dragon" ? "白龙额度" : item.Name, 12.5, bold: true);
                    name.ToolTip = item.Name;
                    names.Children.Add(name);
                    names.Children.Add(PanelTheme.Text(item.Version, 11, PanelTheme.Muted, false, WidgetFonts.Mono));
                    var row = PanelTheme.Row(names, PanelTheme.Pill(item.Enabled ? "已启用" : "已关闭",
                        item.Enabled ? PanelTheme.Green : PanelTheme.Muted, item.Enabled ? PanelTheme.Mint : PanelTheme.Tint));
                    row.Margin = new Thickness(0, 9, 0, 0);
                    section.Children.Add(row);
                }
                _list.Children.Add(PanelTheme.Card(section));
            }
        }
    }
}
