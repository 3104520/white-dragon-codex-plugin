using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace DragonQuota
{
    internal sealed class StatsWindow : Window
    {
        private readonly IntPtr _handle;
        private readonly TextBlock[] _cells = new TextBlock[7];
        private readonly Border[] _segments = new Border[7];
        private readonly Border _frame;
        private LocalUsage _session;
        private string _quota = "";
        private int _mode = 2;
        private Int32Rect _position;

        public StatsWindow()
        {
            Title = "白龙会话统计栏";
            Width = 730;
            Height = 20;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowActivated = false;
            ShowInTaskbar = false;
            Topmost = true;
            UseLayoutRounding = true;
            WidgetFonts.SmoothText(this);
            var row = new Grid();
            for (int i = 0; i < _cells.Length; i++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                var label = _cells[i] = PanelTheme.Text("", 11.5, PanelTheme.Ink, i == 0 || i == 1 || i >= 5);
                label.TextAlignment = TextAlignment.Center;
                var part = _segments[i] = new Border { Child = label, VerticalAlignment = VerticalAlignment.Center,
                    BorderThickness = new Thickness(i > 0 ? 1 : 0,0,0,0) };
                Grid.SetColumn(part, i);
                row.Children.Add(part);
            }
            Content = _frame = new Border {
                CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
                Padding = new Thickness(4, 0, 4, 0), Child = row
            };
            ApplyTheme();
            _handle = new WindowInteropHelper(this).EnsureHandle();
            NativeWindows.KeepKeyboardOnHost(_handle, true);
        }

        public void ApplyTheme()
        {
            _frame.Background = PanelTheme.Surface;
            _frame.BorderBrush = PanelTheme.Lavender;
            for (int i = 0; i < _cells.Length; i++)
            {
                _segments[i].BorderBrush = PanelTheme.Line;
                _cells[i].Foreground = i == 1 ? PanelTheme.Green : i == 5 || i == 0 ? PanelTheme.Purple :
                    i == 6 ? PanelTheme.Amber : PanelTheme.Ink;
            }
        }

        public void UpdateUsage(LocalUsage session)
        {
            _session = session;
            Draw(DateTimeOffset.Now);
        }

        public void UpdateQuota(QuotaSample sample, DateTimeOffset now, int cadence)
        {
            var rate = sample == null ? null : sample.Short ?? sample.Long;
            _quota = rate == null || rate.ResetsAt <= now ||
                now - sample.At >= TimeSpan.FromSeconds(Math.Max(30, 2 * cadence)) ? "" :
                WidgetView.WindowName(rate) + "余 " + WidgetView.Percent(rate.Remaining);
            if (sample != null && (sample.OrdinaryUsageAllowed == false || sample.SpendControlReached == true))
                _quota = "额度受限";
            Draw(now);
        }

        private void Set(int i, string value)
        {
            var shown = String.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            if (_segments[i].Visibility != shown) _segments[i].Visibility = shown;
            if (_cells[i].Text != value) _cells[i].Text = value;
        }

        internal void Fit(double width)
        {
            int mode = width < 560 ? 0 : width < 690 ? 1 : 2;
            if (_mode == mode && _segments[0].Padding.Left != 0) return;
            _mode = mode;
            int pad = mode == 2 ? 7 : mode == 1 ? 5 : 3;
            foreach (var segment in _segments) segment.Padding = new Thickness(pad,0,pad,0);
            Draw(DateTimeOffset.Now);
        }

        private void Draw(DateTimeOffset now)
        {
            var s = _session;
            Set(0, s == null ? "Codex" : s.Model ?? "Codex");
            Set(6, _quota);
            if (s == null)
            {
                for (int i = 1; i < 6; i++) Set(i, "");
                return;
            }
            var speed = s.Speed(now);
            Set(1, (s.TurnOpen ? "" : "均速 ") + (speed.HasValue ? speed.Value.ToString("0.0", CultureInfo.InvariantCulture) : "—") + " tok/s");
            Set(2, _mode == 0 ? "" : (s.TurnTokens.HasValue ? (s.TurnOpen ? "本轮 " : "上轮 ") : "累计 ") +
                PanelTheme.Count(s.TurnTokens ?? s.TotalTokens) + (_mode == 2 ? " tok" : ""));
            Set(3, _mode < 2 ? "" : "上下文 " + PanelTheme.Percent(s.ContextPercent));
            Set(4, "压缩 " + s.Compactions + " 次");
            string cost = s.CarryCost(now);
            Set(5, "下轮 " + (s.CarryTokens.HasValue ? "≈" + PanelTheme.Count(s.CarryTokens) : "—") + " tok" +
                (cost == null ? "" : " · " + cost));
        }

        public void Follow(NativeWindows.Bounds host, double dpi)
        {
            if ((_session == null && _quota.Length == 0) || host.Width < 500 * dpi || host.Height < 280 * dpi)
            {
                if (IsVisible) Hide();
                return;
            }
            double available = host.Width / dpi;
            double sidebar = Math.Min(264, Math.Max(0, (available - 760) * .72));
            int width = (int)Math.Round(Math.Min(730, Math.Max(482, available - sidebar - 200)) * dpi);
            Fit(width / dpi);
            int height = (int)Math.Round(20 * dpi);
            int x = host.Left + (host.Width - width + (int)Math.Round(sidebar * dpi)) / 2;
            int y = host.Bottom - height - (int)Math.Round(dpi);
            var rect = new Int32Rect(x, y, width, height);
            if (!IsVisible)
            {
                NativeWindows.Place(_handle, x, y, width, height);
                Show();
                _position = Int32Rect.Empty;
            }
            if (_position != rect || !NativeWindows.IsWindowVisible(_handle))
            {
                NativeWindows.Place(_handle, x, y, width, height, true);
                _position = rect;
            }
        }
    }
}
