using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Threading;

namespace DragonQuota
{
    internal static class PanelTheme
    {
        public static readonly FontFamily Font = WidgetFonts.Sans;
        [ThreadStatic] private static bool _dark;
        public static bool Dark { get { return _dark; } }
        private static readonly Brush[] Day = Colors("#2D2541 #6C607F #6949AF #F0EAFA #E6DFF3 #FFFFFF #127564 #99551A #AD3457 #F8F6FE #E1D5FA #E2F5EF #FCE5EC");
        private static readonly Brush[] Night = Colors("#F9F5FF #C7BEDB #A486E9 #372F4E #49405F #2A253D #71DAC1 #FFD294 #FF9DB4 #211D32 #514171 #244843 #522C46");
        private static Brush[] Palette { get { return _dark ? Night : Day; } }
        public static Brush Ink { get { return Palette[0]; } }
        public static Brush Muted { get { return Palette[1]; } }
        public static Brush Purple { get { return Palette[2]; } }
        public static Brush Tint { get { return Palette[3]; } }
        public static Brush Line { get { return Palette[4]; } }
        public static Brush Paper { get { return Palette[5]; } }
        public static readonly Brush White = WidgetView.Paint("#FFFFFF");
        public static Brush Green { get { return Palette[6]; } }
        public static Brush Amber { get { return Palette[7]; } }
        public static Brush Rose { get { return Palette[8]; } }
        public static Brush Surface { get { return Palette[9]; } }
        public static Brush Lavender { get { return Palette[10]; } }
        public static Brush Mint { get { return Palette[11]; } }
        public static Brush Blush { get { return Palette[12]; } }
        public static Brush AccentText { get { return Dark ? WidgetView.Paint("#201531") : White; } }

        private static Brush[] Colors(string values) { return Array.ConvertAll(values.Split(' '), WidgetView.Paint); }

        public static bool Apply(ColorMode choice)
        {
            bool dark = choice == ColorMode.Dark;
            if (choice == ColorMode.System)
            {
                try
                {
                    var light = Microsoft.Win32.Registry.GetValue(
                        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                    dark = Object.Equals(light, 0);
                }
                catch (System.Security.SecurityException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.IO.IOException) { }
            }
            bool changed = _dark != dark;
            _dark = dark;
            return changed;
        }

        public static Border Card(UIElement body, Brush fill = null, double padding = 12)
        {
            return new Border {
                Background = fill ?? Paper, BorderBrush = Line, BorderThickness = new Thickness(1),
                Padding = new Thickness(padding), CornerRadius = new CornerRadius(15),
                Margin = new Thickness(0, 0, 0, 9), Child = body
            };
        }

        public static Border Pill(string text, Brush color, Brush fill)
        {
            return new Border { Child = Text(text, 11, color, true), Padding = new Thickness(8, 3, 8, 3),
                Background = fill, CornerRadius = new CornerRadius(12), VerticalAlignment = VerticalAlignment.Center };
        }

        private static readonly ThreadLocal<ControlTemplate> ButtonChrome = new ThreadLocal<ControlTemplate>(() => (ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""Button"">
                <Border x:Name=""surface"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                    BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""8"" Padding=""{TemplateBinding Padding}"">
                    <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center"" RecognizesAccessKey=""False""/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""surface"" Property=""Opacity"" Value="".83""/></Trigger>
                    <Trigger Property=""IsPressed"" Value=""True""><Setter TargetName=""surface"" Property=""Opacity"" Value="".65""/></Trigger>
                    <Trigger Property=""IsEnabled"" Value=""False""><Setter TargetName=""surface"" Property=""Opacity"" Value="".48""/></Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>"));

        private static readonly ThreadLocal<Style> SliderStyle = new ThreadLocal<Style>(() => (Style)XamlReader.Parse(
            @"<Style xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""Slider"">
                <Setter Property=""Template"">
                    <Setter.Value>
                        <ControlTemplate TargetType=""Slider"">
                            <Grid Background=""Transparent"">
                                <Border Background=""#EAE3F2"" CornerRadius=""3"" Height=""5"" VerticalAlignment=""Center""/>
                                <Track x:Name=""PART_Track"" VerticalAlignment=""Center"">
                                    <Track.DecreaseRepeatButton>
                                        <RepeatButton Command=""Slider.DecreaseLarge"">
                                            <RepeatButton.Template><ControlTemplate TargetType=""RepeatButton"">
                                                <Border Background=""#B08FE6"" Height=""5"" CornerRadius=""3""/>
                                            </ControlTemplate></RepeatButton.Template>
                                        </RepeatButton>
                                    </Track.DecreaseRepeatButton>
                                    <Track.IncreaseRepeatButton>
                                        <RepeatButton Command=""Slider.IncreaseLarge"">
                                            <RepeatButton.Template><ControlTemplate TargetType=""RepeatButton"">
                                                <Border Background=""Transparent"" Height=""21""/>
                                            </ControlTemplate></RepeatButton.Template>
                                        </RepeatButton>
                                    </Track.IncreaseRepeatButton>
                                    <Track.Thumb>
                                        <Thumb Cursor=""SizeWE"">
                                            <Thumb.Template><ControlTemplate TargetType=""Thumb"">
                                                <Ellipse Width=""15"" Height=""15"" Fill=""#7958C3"" Stroke=""#FFF9FF"" StrokeThickness=""1.5""/>
                                            </ControlTemplate></Thumb.Template>
                                        </Thumb>
                                    </Track.Thumb>
                                </Track>
                            </Grid>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>"));

        public static TextBlock Text(string value, double size = 12, Brush color = null, bool bold = false, FontFamily font = null)
        {
            return new TextBlock {
                Text = value, FontFamily = font ?? Font, FontSize = size, Foreground = color ?? Ink,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static Button Button(string label, Action action, bool prominent = false)
        {
            var button = new Button {
                Template = ButtonChrome.Value, Content = label, FontFamily = Font, FontSize = 12.5, FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(10, 6, 10, 7), BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            Highlight(button, prominent);
            button.Click += (sender, args) => action();
            return button;
        }

        public static void Highlight(Button button, bool active)
        {
            button.Background = active ? Purple : Tint;
            button.BorderBrush = active ? Purple : Line;
            button.Foreground = active ? AccentText : Ink;
        }

        public static Grid Row(FrameworkElement left, FrameworkElement right)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(right, 1);
            row.Children.Add(left);
            row.Children.Add(right);
            return row;
        }

        public static Slider Slider(double min, double max, int value)
        {
            return new Slider {
                Style = SliderStyle.Value, Minimum = min, Maximum = max, Value = value, Height = 22,
                TickFrequency = 1, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true
            };
        }

        public static void StyleScroll(ScrollViewer viewer)
        {
            var style = new Style(typeof(System.Windows.Controls.Primitives.ScrollBar));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 9.0));
            style.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                   xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""ScrollBar"">
                   <Track x:Name=""PART_Track"" Orientation=""Vertical"" IsDirectionReversed=""True"">
                     <Track.DecreaseRepeatButton><RepeatButton Command=""ScrollBar.PageUpCommand"" Opacity=""0""/></Track.DecreaseRepeatButton>
                     <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType=""Thumb"">
                       <Border Margin=""4,1,0,1"" Background=""#889B88BC"" CornerRadius=""3""/>
                     </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                     <Track.IncreaseRepeatButton><RepeatButton Command=""ScrollBar.PageDownCommand"" Opacity=""0""/></Track.IncreaseRepeatButton>
                   </Track>
                 </ControlTemplate>")));
            viewer.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), style);
        }

        public static ComboBox SessionPicker()
        {
            var picker = new ComboBox {
                FontFamily = Font, FontSize = 12.5, Height = 32, Margin = new Thickness(0, 6, 0, 12),
                Background = Paper, BorderBrush = Lavender, Foreground = Ink, MaxDropDownHeight = 240
            };
            picker.Template = (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""ComboBox"">
                    <Grid>
                      <ToggleButton Focusable=""False"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                          IsChecked=""{Binding IsDropDownOpen,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}"">
                        <ToggleButton.Template><ControlTemplate TargetType=""ToggleButton"">
                          <Border Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""1"" CornerRadius=""8"">
                            <Path Data=""M 0 0 L 4 4 L 8 0"" Stroke=""#9374CD"" StrokeThickness=""1.5""
                              HorizontalAlignment=""Right"" VerticalAlignment=""Center"" Margin=""0,1,11,0""/>
                          </Border>
                        </ControlTemplate></ToggleButton.Template>
                      </ToggleButton>
                      <TextBlock Text=""{Binding SelectionBoxItem,RelativeSource={RelativeSource TemplatedParent}}""
                        IsHitTestVisible=""False"" VerticalAlignment=""Center"" Margin=""10,0,28,0"" TextTrimming=""CharacterEllipsis""/>
                      <Popup x:Name=""PART_Popup"" AllowsTransparency=""True"" IsOpen=""{TemplateBinding IsDropDownOpen}"" Placement=""Bottom"">
                        <Border Background=""{TemplateBinding Background}"" CornerRadius=""8"" BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""1"" Padding=""3"" Width=""{Binding ActualWidth,RelativeSource={RelativeSource TemplatedParent}}"">
                          <ScrollViewer MaxHeight=""{TemplateBinding MaxDropDownHeight}"" VerticalScrollBarVisibility=""Auto""
                              HorizontalScrollBarVisibility=""Disabled""><ItemsPresenter/></ScrollViewer>
                        </Border>
                      </Popup>
                    </Grid>
                  </ControlTemplate>");
            var style = new Style(typeof(ComboBoxItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 6, 6, 6)));
            style.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                @"<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                     xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""ComboBoxItem"">
                     <Border x:Name=""row"" Padding=""{TemplateBinding Padding}"" CornerRadius=""6"" Background=""Transparent"">
                       <TextBlock Text=""{Binding Content,RelativeSource={RelativeSource TemplatedParent}}"" TextTrimming=""CharacterEllipsis""/>
                     </Border>
                     <ControlTemplate.Triggers>
                       <Trigger Property=""IsHighlighted"" Value=""True""><Setter TargetName=""row"" Property=""Background"" Value=""#448B71CD""/></Trigger>
                     </ControlTemplate.Triggers>
                  </ControlTemplate>")));
            picker.ItemContainerStyle = style;
            return picker;
        }

        public static Border Rule()
        {
            return new Border { Background = Line, Height = 1, Margin = new Thickness(0, 12, 0, 12) };
        }

        public static Border Progress(double? percent, Brush color)
        {
            var bar = new Border {
                Height = 6, CornerRadius = new CornerRadius(3), Background = Tint, Margin = new Thickness(0, 6, 0, 4)
            };
            if (!percent.HasValue || percent.Value <= 0) return bar;
            double value = Math.Min(100, percent.Value);
            var content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(value, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - value, GridUnitType.Star) });
            content.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(3) });
            bar.Child = content;
            return bar;
        }

        public static Brush QuotaColor(double percent)
        {
            return percent <= 15 ? Rose : percent <= 35 ? Amber : Green;
        }

        public static string Count(long? value) { return value.HasValue ? WidgetView.Compact(value.Value) : "—"; }

        public static string Percent(double? value) { return value.HasValue ? WidgetView.Percent(value.Value) : "—"; }
    }
}
