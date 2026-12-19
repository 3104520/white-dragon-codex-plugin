using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace DragonQuota
{
    internal sealed class StatsWindow : Window
    {
        private readonly IntPtr _handle;
        private readonly TextBlock _text;
        private readonly Border _frame;
        private string _usage;
        private Int32Rect _position;

        public StatsWindow()
        {
            Title = "白龙会话统计栏";
            Width = 382;
            Height = 24;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowActivated = false;
            ShowInTaskbar = false;
            Topmost = true;
            UseLayoutRounding = true;
            WidgetFonts.SmoothText(this);
            _text = PanelTheme.Text("", 11.5, PanelTheme.Ink);
            _text.TextAlignment = TextAlignment.Center;
            Content = _frame = new Border {
                CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 2, 8, 2), Child = _text
            };
            ApplyTheme();
            _handle = new WindowInteropHelper(this).EnsureHandle();
            NativeWindows.KeepKeyboardOnHost(_handle, true);
        }

        public void ApplyTheme()
        {
            _frame.Background = PanelTheme.Surface;
            _frame.BorderBrush = PanelTheme.Lavender;
            _text.Foreground = PanelTheme.Ink;
        }

        public void UpdateUsage(LocalUsage session)
        {
            _usage = session == null ? "" : "上下文 " + PanelTheme.Percent(session.ContextPercent) +
                "  ·  " + PanelTheme.Count(session.TotalTokens) + " tok  ·  缓存 " + PanelTheme.Percent(session.CachePercent);
            _text.Text = _usage;
        }

        public void UpdateQuota(QuotaSample sample, DateTimeOffset now, int cadence)
        {
            var rate = sample == null ? null : sample.Short ?? sample.Long;
            string prefix = rate == null || rate.ResetsAt <= now ||
                now - sample.At >= TimeSpan.FromSeconds(Math.Max(30, 2 * cadence)) ? "" :
                WidgetView.WindowName(rate) + "余 " + WidgetView.Percent(rate.Remaining);
            if (sample != null && (sample.OrdinaryUsageAllowed == false || sample.SpendControlReached == true))
                prefix = "额度受限";
            string value = prefix + (prefix.Length > 0 && !String.IsNullOrEmpty(_usage) ? "  ·  " : "") + _usage;
            if (_text.Text != value) _text.Text = value;
        }

        public void Follow(NativeWindows.Bounds host, double dpi)
        {
            if (_text.Text.Length == 0 || host.Width < 500 * dpi || host.Height < 280 * dpi)
            {
                if (IsVisible) Hide();
                return;
            }
            int width = (int)Math.Round(382 * dpi);
            int height = (int)Math.Round(24 * dpi);
            int x = host.Left + (host.Width - width) / 2;
            int y = host.Bottom - height - (int)Math.Round(5 * dpi);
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
