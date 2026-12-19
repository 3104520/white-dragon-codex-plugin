using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;

namespace DragonQuota
{
    internal sealed class GalleryView : StackPanel
    {
        private readonly WidgetSettings _settings;
        private readonly DragonArt _art;
        private readonly Action _changed;
        private readonly Action<DragonPose> _preview;
        private readonly Dictionary<DragonPose, Image> _images = new Dictionary<DragonPose, Image>();
        private readonly Dictionary<DragonPose, Button> _tiles = new Dictionary<DragonPose, Button>();
        private readonly Button _classic, _pearl, _reset;
        private readonly TextBlock _caption = PanelTheme.Text("", 12, PanelTheme.Muted);
        private readonly TextBlock _title = PanelTheme.Text("", 14, PanelTheme.Ink, true);
        private DragonPose _selected = DragonPose.Idle;
        private static readonly DragonPose[] Order = {
            DragonPose.Idle, DragonPose.Blink, DragonPose.Thinking, DragonPose.Poke, DragonPose.Celebrate,
            DragonPose.Wink, DragonPose.Sleep, DragonPose.Worried, DragonPose.Cheer
        };
        private static readonly string[] Labels = { "待机", "眨眼", "思考", "戳一下", "庆祝", "俏皮", "打盹", "担心", "加油" };
        private static readonly string[] Tips = {
            "等待新消息时陪着你", "待机时偶尔眨眼", "正在处理这一轮对话", "轻点白龙查看额度",
            "对话完成，或连续轻点三次", "连续轻点两次", "空闲 3 分钟后休息，移入鼠标唤醒",
            "额度降到 10% 或以下", "开始新一轮工作"
        };

        public GalleryView(WidgetSettings settings, DragonArt art, Action changed, Action<DragonPose> preview)
        {
            _settings = settings;
            _art = art;
            _changed = changed;
            _preview = preview;
            var styles = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 7) };
            _pearl = PanelTheme.Button("轻绘 · 9 种", () => SwitchStyle(false));
            _classic = PanelTheme.Button("原版 · 4 种", () => SwitchStyle(true));
            _pearl.Margin = _classic.Margin = new Thickness(2, 0, 2, 0);
            styles.Children.Add(_pearl);
            styles.Children.Add(_classic);
            Children.Add(styles);
            var grid = new UniformGrid { Columns = 3 };
            for (int i = 0; i < Order.Length; i++)
            {
                DragonPose pose = Order[i];
                var image = new Image { Width = 76, Height = 76, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                var content = new StackPanel();
                content.Children.Add(image);
                var name = PanelTheme.Text(Labels[i], 12, PanelTheme.Ink, true);
                name.TextAlignment = TextAlignment.Center;
                name.Margin = new Thickness(0, 2, 0, 0);
                content.Children.Add(name);
                var tile = PanelTheme.Button(Labels[i], () => { _selected = pose; Update(); _preview(pose); });
                tile.ToolTip = Tips[i] + " · 点击预览";
                tile.Content = content;
                tile.Padding = new Thickness(2, 5, 2, 5);
                tile.Margin = new Thickness(3);
                AutomationProperties.SetName(tile, "预览" + Labels[i]);
                _tiles[pose] = tile;
                _images[pose] = image;
                grid.Children.Add(tile);
            }
            Children.Add(grid);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            _reset = PanelTheme.Button("还原", () => { _art.Reset(_selected); Changed(); });
            _reset.ToolTip = "只还原当前表情，不删除自定义文件";
            _reset.Margin = new Thickness(0, 0, 5, 0);
            actions.Children.Add(_reset);
            actions.Children.Add(PanelTheme.Button("换图", PickFile, true));
            var details = new StackPanel();
            details.Children.Add(PanelTheme.Row(_title, actions));
            _caption.Margin = new Thickness(0, 5, 0, 0);
            _caption.TextWrapping = TextWrapping.Wrap;
            details.Children.Add(_caption);
            var card = PanelTheme.Card(details);
            card.Margin = new Thickness(3, 7, 3, 6);
            Children.Add(card);
            Update();
        }

        private void SwitchStyle(bool classic)
        {
            _settings.ClassicArt = classic;
            Changed();
        }

        private void Changed()
        {
            Update();
            _changed();
            _preview(_selected);
        }

        private void Update()
        {
            PanelTheme.Highlight(_classic, _settings.ClassicArt);
            PanelTheme.Highlight(_pearl, !_settings.ClassicArt);
            foreach (var entry in _images)
            {
                var pose = entry.Key;
                entry.Value.Source = _art.Get(pose);
                _tiles[pose].Background = pose == _selected ? PanelTheme.Tint : PanelTheme.Paper;
                _tiles[pose].BorderBrush = pose == _selected ? PanelTheme.Purple : PanelTheme.Line;
            }
            int index = Array.IndexOf(Order, _selected);
            bool custom = _art.IsCustom(_selected);
            _reset.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            _title.Text = Labels[index] + (custom ? " · 自定义" : _art.IsCustom(DragonPose.Idle) ? " · 跟随主图" : "");
            _caption.Text = _settings.ClassicArt && !custom && (int)_selected > (int)DragonPose.Celebrate
                ? "原版会复用相近表情。可单独换图，或切到轻绘版。" : Tips[index] + "。点击上方表情可预览。";
        }

        private void PickFile()
        {
            var dialog = new OpenFileDialog {
                Title = "选择表情图片", CheckFileExists = true, Filter = "图片|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp|所有文件|*.*"
            };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try { _art.Import(_selected, dialog.FileName); }
            catch (Exception error)
            {
                if (!(error is IOException || error is InvalidDataException || error is FormatException ||
                    error is NotSupportedException || error is InvalidOperationException || error is UnauthorizedAccessException ||
                    error is System.Runtime.InteropServices.COMException)) throw;
                _caption.Text = error is InvalidDataException ? error.Message : "图片无法读取，请换一张 PNG。";
                return;
            }
            Changed();
        }
    }
}
