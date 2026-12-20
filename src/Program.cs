using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("白龙额度 · Codex 插件")]
[assembly: AssemblyDescription("由 Codex 启动接入加载的白龙额度插件")]
[assembly: AssemblyVersion("4.1.2.0")]
[assembly: AssemblyFileVersion("4.1.2.0")]

namespace DragonQuota
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            var settings = WidgetSettings.Load();
            if (args.Length >= 2 && args[0] == "--diagnose")
            {
                bool useNetwork = args.Length != 3 || args[2] != "--local-only";
                WriteDiagnostics(args[1], settings.Proxy, useNetwork);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--render")
            {
                RenderPreview(args[1]);
                return 0;
            }
            if (args.Length == 2 && (args[0] == "--render-panels" || args[0] == "--render-insights"))
            {
                RenderPanels(args[1], args[0] == "--render-insights");
                return 0;
            }

            return 0;
        }

        private static void WriteDiagnostics(string path, string proxy, bool useNetwork)
        {
            var reading = useNetwork ? Task.Run(() => CodexUsage.ReadLiveAsync(proxy)) : Task.FromResult<QuotaSample>(null);
            var snapshot = new SessionMonitor().Read(null);
            var local = snapshot.Select(null);
            var quota = reading.GetAwaiter().GetResult() ?? snapshot.Quota;
            var result = new {
                quotaSource = quota == null ? "unavailable" : quota.FromService ? "live" : "local",
                shortWindow = SafeWindow(quota == null ? null : quota.Short),
                longWindow = SafeWindow(quota == null ? null : quota.Long),
                quotaPools = quota == null ? 0 : 1 + quota.OtherPools.Length,
                recentSessions = snapshot.Recent.Length,
                hasTokenRecord = local != null && local.ContextUsed.HasValue && local.ContextLimit.HasValue,
                turns = local == null ? 0 : local.Turns,
                toolCalls = local == null ? 0 : local.Tools,
                cacheHit = local == null ? null : local.CachePercent,
                recentTurns = local == null ? 0 : local.RecentTurns.Length,
                contextUsed = local == null ? null : local.ContextUsed,
                contextLimit = local == null ? null : local.ContextLimit,
                totalTokens = local == null ? null : local.TotalTokens
            };
            File.WriteAllText(path, new JavaScriptSerializer().Serialize(result), new UTF8Encoding(false));
        }

        private static object SafeWindow(RateWindow rate)
        {
            if (rate == null) return null;
            return new { minutes = rate.Minutes, remaining = rate.Remaining, canShowReset = rate.ResetsAt.HasValue };
        }

        private static void RenderPreview(string path)
        {
            const int width = 382;
            const int height = 389;
            DateTimeOffset now = DateTimeOffset.Now;
            var surface = new Canvas { Width = width, Height = height, Background = WidgetView.Paint("#F7F4FA") };
            WidgetFonts.SmoothText(surface);
            var frame = new Border {
                Width = width - 18, Height = height - 17,
                BorderBrush = WidgetView.Paint("#E0D8EA"), BorderThickness = new Thickness(1),
                Background = new LinearGradientBrush(Color.FromRgb(255, 253, 255), Color.FromRgb(243, 237, 248), 112),
                CornerRadius = new CornerRadius(15)
            };
            Canvas.SetLeft(frame, 9);
            Canvas.SetTop(frame, 8);
            surface.Children.Add(frame);
            var demo = new TextBlock {
                Text = "效果预览", FontSize = 11, FontFamily = WidgetFonts.Sans,
                Foreground = WidgetView.Paint("#726481")
            };
            Canvas.SetLeft(demo, 24);
            Canvas.SetTop(demo, 20);
            surface.Children.Add(demo);
            var view = new WidgetView();
            view.ShowBubble(BubbleMode.Limits);
            view.SetLimits(new QuotaSample {
                Short = new RateWindow { Minutes = 300, Remaining = 62.4, ResetsAt = now.AddHours(2).AddMinutes(16) },
                Long = new RateWindow { Minutes = 10080, Remaining = 78.2, ResetsAt = now.AddDays(4) },
                At = now, FromService = true
            }, new LocalUsage {
                ContextUsed = 164500, ContextLimit = 272000, TotalTokens = 7216930, At = now
            }, false, now, status: "接口 · 刚刚");
            Canvas.SetLeft(view, width - view.Width - 20);
            Canvas.SetTop(view, 29);
            surface.Children.Add(view);
            WritePng(surface, width, height, path);
        }

        private static void RenderPanels(string path, bool insights)
        {
            const int width = 856;
            const int height = 668;
            var now = new DateTimeOffset(2026, 12, 18, 13, 20, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 18)));
            var sample = new LocalUsage {
                Id = "preview", Model = "GPT-6", At = now, ContextUsed = 63200, ContextLimit = 512000,
                TotalTokens = 792500, InputTokens = 782200, CacheRead = 699400,
                Output = 10300, Reasoning = 2170, Turns = 3, Tools = 18, Compactions = 1,
                TurnTokens = 26150, TurnOutput = 1200, RequestedModel = "GPT-6", ReportedModel = "GPT-6",
                Effort = "high", ReportedAt = now, LastInput = 24950, LastCached = 22400, LastOutput = 1200,
                LastTokens = 26150, LastReasoning = 370, UsageDay = now.LocalDateTime.Date, DayResponses = 8,
                DayTokens = 320000, ModelHistory = new[] { "12-18 13:20:00  用量  GPT-6" }
            };
            sample.LatestCompletion = new TurnSummary { At = now, Completed = true, Seconds = 34.2, Output = 1200, Tokens = 26150, Tools = 6 };
            var quota = new QuotaSample {
                Name = "Codex", Plan = "Pro", FromService = true, At = now,
                Short = new RateWindow { Minutes = 300, Remaining = 62.4, ResetsAt = now.AddHours(2).AddMinutes(16) },
                Long = new RateWindow { Minutes = 10080, Remaining = 78.2, ResetsAt = now.AddDays(4).AddHours(3) }
            };
            var settings = new WidgetSettings();
            var art = new DragonArt(settings);
            var surface = new Canvas { Width = width, Height = height, Background = WidgetView.Paint("#F1EBF8") };
            var caption = PanelTheme.Text("白龙额度   /   4.1     ·     界面预览，数值为演示数据", 13, PanelTheme.Muted, true);
            Canvas.SetTop(caption, 14);
            Canvas.SetLeft(caption, 17);
            surface.Children.Add(caption);
            RenderPage(surface, insights ? PanelPage.Usage : PanelPage.Summary, settings, art, sample, quota, now, 16);
            PanelTheme.Apply(ColorMode.Dark);
            RenderPage(surface, insights ? PanelPage.Routing : PanelPage.Gallery, settings, art, sample, quota, now, 436);
            PanelTheme.Apply(ColorMode.Light);
            WritePng(surface, width, height, path);
        }

        private static void RenderPage(Canvas surface, PanelPage page, WidgetSettings settings, DragonArt art,
            LocalUsage sample, QuotaSample quota, DateTimeOffset now, double x)
        {
            var panel = new TelemetryPanel(settings, art, () => { }, () => { }, () => { });
            panel.SetPage(page);
            panel.UpdateData(new SessionSnapshot { Recent = new[] { sample }, Quota = quota,
                UsageDay = sample.UsageDay, DayResponses = 12, DaySessions = 2, DayTokens = 610000 }, sample, quota, false, now);
            if (page == PanelPage.Usage)
            {
                var trend = new[] { 360000, 240000, 560000, 720000, 340000, 490000, 610000 };
                var days = new object[trend.Length];
                for (int i = 0; i < days.Length; i++)
                    days[i] = new { day = now.AddDays(i-6).ToString("yyyy-MM-dd"), total = trend[i] };
                var demo = new { periods = new[] { new { days = 7, onlyCodex = true, entries = 12, total = 3320000,
                    trend = days, input = 420000, cached = 2800000, output = 100000, written = 0, reasoning = 20000 } } };
                panel.ApplyArchive(CodexUsage.Parse(new JavaScriptSerializer().Serialize(demo)));
            }
            var root = (FrameworkElement)panel.Content;
            panel.Content = null;
            panel.Close();
            root.Width = TelemetryPanel.PanelWidth;
            root.Height = panel.PanelHeight;
            Canvas.SetLeft(root, x);
            Canvas.SetTop(root, 43);
            surface.Children.Add(root);
        }

        private static void WritePng(FrameworkElement surface, int width, int height, string path)
        {
            surface.Measure(new Size(width, height));
            surface.Arrange(new Rect(0, 0, width, height));
            surface.UpdateLayout();
            var bitmap = new RenderTargetBitmap(2 * width, 2 * height, 192, 192, PixelFormats.Pbgra32);
            bitmap.Render(surface);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(path)) encoder.Save(stream);
        }
    }
}
