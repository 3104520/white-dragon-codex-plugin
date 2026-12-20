using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Windows.Automation;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DragonQuota;

internal static class WidgetTests
{
    [STAThread]
    private static int Main(string[] args)
    {
        try { Run(args[0]); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static void Run(string output)
    {
        var now = DateTimeOffset.Now;
        Assert(WidgetView.Percent(7.25) == "7.25%" && WidgetView.Percent(70) == "70.0%", "preserve decimal percentages");
        var sample = new QuotaSample {
            Name = "Codex", At = now, FromService = true,
            Short = new RateWindow { Minutes = 300, Remaining = 65, ResetsAt = now.AddHours(4) },
            Long = new RateWindow { Minutes = 10080, Remaining = 12, ResetsAt = now.AddDays(4) }
        };
        var usage = new LocalUsage { At = now, ContextUsed = 310900, ContextLimit = 475000, TotalTokens = 67200000 };
        var screens = new[] { new Size(1200, 800), new Size(500, 330), new Size(280, 230), new Size(130, 130) };
        int count = 0;
        var art = new DragonArt(new WidgetSettings());
        foreach (double dpi in new[] { 1.0, 1.25, 1.5, 1.75, 2.0 })
        foreach (var screen in screens)
        foreach (int preset in new[] { 65, 80, 90, 100, 125, 160 })
        {
            var settings = new WidgetSettings { BubbleSize = preset, MascotSize = 110,
                Position = new Point((screen.Width - 110)/2, (screen.Height - 110)/2) };
            var bounds = new NativeWindows.Bounds { Right = (int)Math.Round(screen.Width * dpi), Bottom = (int)Math.Round(screen.Height * dpi) };
            var layout = WidgetLayout.Inside(bounds, dpi, settings);
            string label = screen.Width + "/" + dpi + "/" + preset;
            Assert(layout.Mascot.X == (int)Math.Round(settings.Position.Value.X * dpi) &&
                layout.Mascot.Y == (int)Math.Round(settings.Position.Value.Y * dpi), "Mascot moved: " + label);
            Assert(layout.Bubble.X >= 0 && layout.Bubble.Y >= 0 &&
                layout.Bubble.X + layout.Bubble.Width <= bounds.Right && layout.Bubble.Y + layout.Bubble.Height <= bounds.Bottom,
                "Bubble left host: " + label);
            if (preset < 90) Assert(layout.CompactBubble, "Small preset retained full text: " + label);
            var view = new WidgetView(art);
            var bubble = WidgetLayout.Relative(layout.Bubble, layout.Window, dpi);
            var size = new Size(layout.Window.Width / dpi, layout.Window.Height / dpi);
            view.ArrangeWidget(size, WidgetLayout.Relative(layout.Mascot, layout.Window, dpi), bubble, layout.BubbleSide, layout.CompactBubble, 100);
            view.ShowBubble(BubbleMode.Limits, false);
            view.SetLimits(sample, usage, false, now, null, "接口 · 刚刚");
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
            var value = Label(view, "_value");
            var footer = Label(view, "_weekly");
            Assert(value.FontSize >= 24 && footer.FontSize >= 12, "Small text: " + label);
            var labels = new[] { "_heading", "_value", "_weekly", "_context", "_tokens" };
            double previousBottom = 0;
            foreach (var id in labels)
            {
                var text = Label(view, id);
                if (text.Visibility != Visibility.Visible || text.Text.Length == 0) continue;
                double y = Canvas.GetTop(text);
                Assert(y + 1.0 >= previousBottom, "Text lines overlap in " + label + " " + id + " at " + y + " vs " + previousBottom);
                previousBottom = y + text.DesiredSize.Height;
                Assert(previousBottom <= bubble.Height + 1.0, "Text below frame: " + label + " " + id);
            }
            if (dpi == 1 && screen.Width == 1200 && (preset == 80 || preset == 100))
                Save(view, size, Path.Combine(output, "bubble-" + preset + ".png"));
            count++;
        }
        Console.WriteLine("Checked " + count + " readable layouts and unchanged drag positions at 100%, 125%, 150%, 175% and 200%.");
        CheckFeatures(output, sample, usage, now);
        CheckPanels(output, sample, usage, now);
        var live = new LocalUsage { Model = "gpt-6.3-astra", TurnOpen = true, TurnTokens = 13571000,
            ContextUsed = 136405, ContextLimit = 475000, Compactions = 3, CarryTokens = 136405,
            RecentSpeed = 52.7, SpeedAt = now, EstimateAt = now.AddSeconds(-2), EstimateReset = now.AddHours(1),
            EstimateModel = "gpt-6.3-astra", PointsPerToken = .52/136405 };
        foreach (int width in new[] { 482, 545, 595, 620, 665, 690, 730 })
        {
            PanelTheme.Apply(width == 620 ? ColorMode.Dark : ColorMode.Light);
            var bar = new StatsWindow();
            bar.Fit(width);
            bar.UpdateUsage(live);
            bar.UpdateQuota(sample, now, 15);
            var content = (FrameworkElement)bar.Content;
            bar.Content = null;
            Save(content, new Size(width, 20), Path.Combine(output, "stats-" + width + ".png"));
            if (width == 730)
            {
                var bmp = new RenderTargetBitmap(913,25,120,120,PixelFormats.Pbgra32);
                bmp.Render(content);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bmp));
                using (var file = File.Create(Path.Combine(output, "stats-125.png"))) png.Save(file);
            }
            var texts = Find<TextBlock>(content).Where(t => t.ActualWidth > 0).Select(t => t.Text).ToArray();
            Assert(texts.Any(t => t.Contains("52.7 tok/s")) && texts.Any(t => t.Contains("压缩 3 次")) &&
                texts.Any(t => t.Contains("≈136.4K tok · ≈0.52%")), "stats at " + width);
            bar.Close();
        }
    }

    private static void CheckFeatures(string folder, QuotaSample sample, LocalUsage usage, DateTimeOffset now)
    {
        string file = Path.Combine(folder, "fixture.json");
        File.WriteAllText(file, @"{""position"":{""x"":142.5,""y"":49},""mascotSize"":110,""bubbleSize"":80,""quotaRefreshSeconds"":60,""lines"":[""hi""]}");
        var settings = WidgetSettings.Load(file);
        Assert(settings.Motion && !settings.ClassicArt && settings.Position.Value.X == 142.5 && settings.Lines.Count == 1 &&
            settings.MascotSize == 110 && settings.BubbleSize == 80 && settings.QuotaRefreshSeconds == 60, "settings migration");
        settings.Motion = false;
        settings.Theme = ColorMode.Dark;
        settings.BubbleSeconds = 20;
        settings.QuietUntil = now.AddMinutes(30);
        Assert(settings.Save(), "settings save");
        settings = WidgetSettings.Load(file);
        Assert(!settings.Motion && settings.Theme == ColorMode.Dark && settings.QuietUntil > now &&
            settings.BubbleSeconds == 20 && settings.Position.Value.X == 142.5, "settings roundtrip");
        var art = new DragonArt(settings);
        var poses = Enum.GetValues(typeof(DragonPose)).Cast<DragonPose>().ToArray();
        var frames = poses.Select(p => art.Get(p)).Distinct().ToArray();
        Assert(frames.Length == 9 && frames.All(frame => frame.PixelHeight >= 390 && frame.IsFrozen), "nine individual sprite frames");
        settings.ClassicArt = true;
        Assert(poses.Select(p => art.Get(p)).Distinct().Count() == 4, "classic four drawings");
        settings.ClassicArt = false;
        art.Import(DragonPose.Wink, Path.Combine(folder, "bubble-80.png"));
        Assert(art.IsCustom(DragonPose.Wink), "import");
        art.Reset(DragonPose.Wink);
        Assert(!art.IsCustom(DragonPose.Wink), "reset only one");
        var companion = new Companion(now);
        Assert(companion.Resolve(now, false, true, false, false, false) == DragonPose.Idle, "idle");
        Assert(companion.Resolve(now, true, true, false, false, false) == DragonPose.Cheer, "turn start");
        Assert(companion.Resolve(now.AddSeconds(3), true, true, false, false, false) == DragonPose.Thinking, "turn running");
        Assert(companion.Resolve(now.AddSeconds(4), false, true, false, true, false) == DragonPose.Celebrate, "happy");
        Assert(companion.Resolve(now.AddSeconds(5), false, true, true, false, false) == DragonPose.Poke, "tap");
        companion.Wink(now.AddSeconds(6));
        Assert(companion.Resolve(now.AddSeconds(6), false, true, false, false, false) == DragonPose.Wink, "double tap");
        Assert(companion.Resolve(now.AddSeconds(7), false, true, false, false, true) == DragonPose.Worried, "warning");
        Assert(companion.Resolve(now.AddMinutes(5), false, true, false, false, false) == DragonPose.Sleep, "sleep");
        Assert(companion.Resolve(now.AddMinutes(5), false, false, false, false, false) == DragonPose.Idle, "motion off");
        companion.Wake(now);
        Assert(Enumerable.Range(1, 40).Any(i => companion.Resolve(now.AddMilliseconds(200*i), false, true, false, false, false) == DragonPose.Blink), "blinking");
        var warning = new QuotaWarning();
        var low = new QuotaSample { At = now, Short = new RateWindow { Minutes = 300, Remaining = 87, ResetsAt = now.AddHours(2) },
            Long = new RateWindow { Minutes = 10080, Remaining = 10, ResetsAt = now.AddDays(3) } };
        Assert(warning.Observe(low, now.AddMinutes(1), 15) == null, "no stale warning");
        Assert(warning.Observe(low, now, 15) == low.Long && warning.Observe(low, now.AddSeconds(1), 15) == null, "weekly warning once");
        var view = new WidgetView(art);
        view.SetMotion(false);
        view.ShowBubble(BubbleMode.Limits);
        view.SetLimits(low, usage, false, now, null, "test", 10080);
        var displayed = String.Concat(Label(view, "_value").Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
        Assert(displayed.Contains("10.0%") && Label(view, "_heading").Text.Contains("每周"), "weekly warning points at correct number " + Label(view, "_heading").Text + "/" + displayed);
        low.Short.Remaining = 4;
        Assert(warning.Observe(low, now, 15) == low.Short, "independent window");
        var bounds = new NativeWindows.Bounds { Left = 0, Top = 0, Right = 1600, Bottom = 900 };
        var original = WidgetLayout.Inside(bounds, 1.25, settings);
        var drag = new DockDrag(new Point(190,80), original.Mascot, 1.25);
        var final = drag.Move(new Point(456,313),bounds);
        settings.Position = new Point(final.X / 1.25, final.Y / 1.25);
        Assert(WidgetLayout.Inside(bounds, 1.25, settings).Mascot == final, "no snap");
        Console.WriteLine("Passed settings migration, 9 + 4 poses, timers, low thresholds, imports, free drag.");
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T) yield return (T)root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var item in Find<T>(VisualTreeHelper.GetChild(root, i))) yield return item;
    }

    private static void Click(FrameworkElement root, string label)
    {
        var b = Find<Button>(root).First(item => (item.Content as string) == label || AutomationProperties.GetName(item) == label);
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        root.UpdateLayout();
    }

    private static void CheckPanels(string folder, QuotaSample quota, LocalUsage session, DateTimeOffset now)
    {
        session.Id = "test-session";
        session.Model = session.ReportedModel = "gpt-6.3-astra";
        session.RequestedModel = "gpt-6.3-astra";
        session.Effort = "high";
        session.ModelHistory = new[] { "12-20 09:08:07  用量  gpt-6.3-astra" };
        session.TurnStarted = now.AddMinutes(-2);
        session.LastTokens = 1587;
        session.LastInput = 1500;
        session.LastCached = 1400;
        session.LastOutput = 87;
        session.LastReasoning = 32;
        session.TurnTokens = 32200;
        session.TurnOutput = 322;
        session.ReportedAt = now;
        session.UsageDay = now.LocalDateTime.Date;
        session.DayResponses = 8;
        session.DayTokens = 4231880;
        session.Turns = 8;
        session.Tools = 24;
        session.InputTokens = 1200;
        session.CacheRead = 600;
        session.RecentTurns = Enumerable.Range(1,8).Select(n => new TurnSummary { At = now.AddMinutes(-n), Completed = n != 2, Tokens = 800 * n, Tools = n }).ToArray();
        session.NamedTools = new[] { new KeyValuePair<string,int>("demo.tool",10) };
        session.TopTools = session.NamedTools;
        var snapshot = new SessionSnapshot { Recent = new[] { session }, Quota = quota, UsageDay = now.LocalDateTime.Date,
            DayResponses = 14, DaySessions = 3, DayTokens = 5340102 };
        var settings = new WidgetSettings { Theme = ColorMode.Light };
        PanelTheme.Apply(settings.Theme);
        var art = new DragonArt(settings);
        DragonPose selected = DragonPose.Idle;
        TelemetryPanel panel = null;
        panel = new TelemetryPanel(settings, art, () => panel.SyncAppearance(PanelTheme.Apply(settings.Theme)),
            () => {}, () => {}, p => selected = p);
        panel.UpdateData(snapshot, session, quota, false, now, "接口 · 刚刚");
        var root = (FrameworkElement)panel.Content;
        var fake = CodexUsage.Parse(@"{""periods"":[{""days"":7,""onlyCodex"":true,""entries"":6,""total"":23456789,""input"":320000,""output"":25000,""cached"":23111789,""written"":0,""reasoning"":123,""cost"":23.9,""costKnown"":true,""models"":[{""name"":""sample-model"",""tokens"":23456789}],""trend"":[{""day"":""12-19"",""total"":13456789},{""day"":""12-20"",""total"":10000000}]}]}");
        panel.ApplyArchive(fake);
        panel.Content = null;
        var plugins = (PluginView)typeof(TelemetryPanel).GetField("_plugins", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
        plugins.Finish(new[] { new InstalledPlugin { Name="demo", Source="local", Version="1.0", Enabled=true },
            new InstalledPlugin { Name="disabled", Source="test", Version="1.1" } });
        foreach (var theme in new[] { ColorMode.Light, ColorMode.Dark })
        {
            settings.Theme = theme;
            panel.SyncAppearance(PanelTheme.Apply(theme));
            foreach (PanelPage page in Enum.GetValues(typeof(PanelPage)))
            {
                panel.SetPage(page);
                panel.UpdateData(snapshot, session, quota, false, now, "接口 · 刚刚");
                foreach (int width in new[] { 280, 404 })
                {
                    var size = new Size(width, panel.PanelHeight);
                    root.Width = width;
                    root.Height = size.Height;
                    root.Measure(size);
                    root.Arrange(new Rect(size));
                    root.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(root);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var file = File.Create(Path.Combine(folder, theme + "-" + page + "-" + width + ".png"))) png.Save(file);
                    Assert(Find<Button>(root).Count() >= 6, "tab buttons rendered");
                }
                if (page == PanelPage.Usage)
                {
                    Assert(Find<TextBlock>(root).Any(t => t.Text == "23,456,789 tok") &&
                        Find<TextBlock>(root).Any(t => t.Text == "sample-model"), "archive and model chart");
                    Click(root,"今日");
                    Assert(Find<TextBlock>(root).Any(t => t.Text.Contains("尚无归档")), "empty archive");
                    Click(root,"7 天");
                }
                if (page == PanelPage.Routing)
                {
                    Assert(Find<TextBox>(root).Count() == 6, "three sample fields and lengths");
                    Click(root,"分析已有样本");
                    Assert(Find<TextBlock>(root).Any(t => t.Text.Contains("至少一份")), "empty samples");
                    Click(root,"清空");
                    Assert(!Find<TextBlock>(root).Any(t => t.Text.Contains("至少一份")), "clear results");
                    Find<TextBox>(root).First(t => t.MaxLength == 10000).Text = "12 88 72";
                    panel.SetPage(PanelPage.Summary);
                    panel.SetPage(PanelPage.Routing);
                    root.UpdateLayout();
                    Assert(Find<TextBox>(root).Any(t => t.Text == "12 88 72"), "keep samples while switching views");
                    Click(root,"清空");
                    Assert(!Find<TextBox>(root).Any(t => t.Text == "12 88 72"), "clear samples");
                }
                if (page == PanelPage.Gallery)
                {
                    Click(root,"预览俏皮");
                    Assert(selected == DragonPose.Wink, "gallery preview");
                    Click(root,"原版 · 4 种");
                    Assert(settings.ClassicArt, "switch classic");
                    Click(root,"轻绘 · 9 种");
                }
                if (page == PanelPage.Plugins)
                {
                    var input = Find<TextBox>(root).First();
                    input.Text = "disabled";
                    root.UpdateLayout();
                    Assert(!Find<TextBlock>(root).Any(t => t.Text == "demo"), "search");
                    input.Text = "";
                    Click(root, "仅启用");
                    Assert(!Find<TextBlock>(root).Any(t => t.Text == "disabled"), "enabled only");
                    Click(root, "仅启用");
                }
                if (page == PanelPage.Settings)
                {
                    Click(root,"小");
                    Assert(settings.BubbleSize == 80, "bubble preset");
                    Click(root,"动作和流光");
                    bool motion = settings.Motion;
                    Click(root, "动作和流光");
                    Assert(motion != settings.Motion, "motion toggle");
                    Click(root, theme == ColorMode.Light ? "月夜" : "云白");
                    Assert(PanelTheme.Dark != (theme == ColorMode.Dark), "theme changes");
                    Click(root, theme == ColorMode.Light ? "云白" : "月夜");
                    Click(root, "概览");
                    Assert(panel.Page == PanelPage.Summary, "tab click");
                }
            }
        }
        panel.Close();
        Console.WriteLine("Passed {0} WPF panel renders, navigation, theme switch, gallery, plugin filter, motion and presets.",
            4 * Enum.GetValues(typeof(PanelPage)).Length);
    }

    private static TextBlock Label(WidgetView view, string name)
    {
        return (TextBlock)typeof(WidgetView).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(view);
    }

    private static void Save(FrameworkElement content, Size size, string path)
    {
        var scene = new Grid { Width = size.Width, Height = size.Height, Background = Brushes.White };
        scene.Children.Add(content);
        scene.Measure(size);
        scene.Arrange(new Rect(size));
        scene.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(scene);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using (var output = File.Create(path)) png.Save(output);
    }

    private static void Assert(bool okay, string detail)
    {
        if (!okay) throw new InvalidOperationException(detail);
    }
}
