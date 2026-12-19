using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace DeskPanel.Ui;

/// <summary>设置界面用的小控件，风格与面板一致：细描边、大圆角、微动效。</summary>
internal static class Widgets
{
    // ---------------------------------------------------------------- 卡片

    public static Border Card(params UIElement[] children)
    {
        var panel = new StackPanel();
        foreach (var child in children) panel.Children.Add(child);

        var card = new Border
        {
            Background = Theme.CardBg,
            BorderBrush = Theme.Hair,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 4, 18, 4),
            Margin = new Thickness(0, 0, 0, 16),
            Child = panel,
        };
        card.WithRadius(CornerRole.Card);
        return card;
    }

    /// <summary>一行设置项：左边标题 + 说明，右边控件。</summary>
    public static Grid Row(string title, string desc, UIElement control, bool divider = true)
    {
        var grid = new Grid { MinHeight = 48 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 9, 16, 9) };
        texts.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = Theme.Ui,
            FontSize = 12.5,
            Foreground = Theme.Text,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (!string.IsNullOrWhiteSpace(desc))
        {
            texts.Children.Add(new TextBlock
            {
                Text = desc,
                FontFamily = Theme.Ui,
                FontSize = 10.5,
                Foreground = Theme.Faint,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
        }
        texts.PaperLayout(_ =>
        {
            ((TextBlock)texts.Children[0]).FontSize = Theme.IsClaude ? 14 : 12.5;
            if (texts.Children.Count > 1)
                ((TextBlock)texts.Children[1]).FontSize = Theme.IsClaude ? 12 : 10.5;
        });
        grid.Children.Add(texts);

        if (control is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);

        if (!divider) return grid;

        var host = new Grid();
        host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        host.Children.Add(grid);

        var hair = new Border { Height = 1, Background = Theme.Hair };
        Grid.SetRow(hair, 1);
        host.Children.Add(hair);
        return host;
    }

    // ---------------------------------------------------------------- 开关

    public sealed class Switch : Border
    {
        private readonly Border _knob;
        private bool _on;

        public event Action<bool> Changed;

        public bool IsOn
        {
            get => _on;
            set { _on = value; Apply(false); }
        }

        public Switch(bool on)
        {
            Width = 42;
            Height = 24;
            CornerRadius = new CornerRadius(12);
            BorderThickness = new Thickness(1);
            Cursor = Cursors.Hand;
            Background = Brushes.Transparent;

            _knob = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0),
                RenderTransform = new TranslateTransform(0, 0),
            };
            Child = _knob;

            _on = on;
            Apply(false);

            MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _on = !_on;
                Apply(true);
                Changed?.Invoke(_on);
            };
        }

        private void Apply(bool animate)
        {
            var track = _on ? Theme.SwitchOnBg : Theme.Track;
            var knob = _on ? Theme.SwitchKnobOn : Theme.SwitchKnobOff;
            BorderBrush = _on ? Theme.SwitchOnBorder : Theme.HairStrong;
            Background = track;
            _knob.Background = knob;

            double to = _on ? 18 : 0;
            if (_knob.RenderTransform is TranslateTransform tt)
            {
                if (animate) tt.BeginAnimation(TranslateTransform.XProperty, Theme.Anim(to, 160));
                else tt.X = to;
            }
        }
    }

    // ---------------------------------------------------------------- 分段选择

    public sealed class Segmented : Border
    {
        private readonly StackPanel _items = new() { Orientation = Orientation.Horizontal };
        private readonly List<(string key, Border host, TextBlock label)> _buttons = new();
        private string _value;

        public event Action<string> Changed;

        public string Value
        {
            get => _value;
            set { _value = value; Sync(); }
        }

        public Segmented(string value, params (string key, string text)[] options)
        {
            _value = value;
            Background = Theme.ControlBg;
            BorderBrush = Theme.HairStrong;
            BorderThickness = new Thickness(1);
            Padding = new Thickness(3);
            Child = _items;
            this.WithRadius(CornerRole.Segment);

            foreach (var (key, text) in options)
            {
                var label = new TextBlock
                {
                    Text = text,
                    FontFamily = Theme.Ui,
                    FontSize = 11.5,
                    Foreground = Theme.Dim,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var host = new Border
                {
                    Padding = new Thickness(12, 5, 12, 5),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    Child = label,
                };
                host.WithRadius(CornerRole.SegmentItem);
                string captured = key;
                host.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    Value = captured;
                    Changed?.Invoke(captured);
                };
                _items.Children.Add(host);
                _buttons.Add((key, host, label));
            }

            Sync();
        }

        private void Sync()
        {
            foreach (var (key, host, label) in _buttons)
            {
                bool on = string.Equals(key, _value, StringComparison.OrdinalIgnoreCase);
                host.Background = on ? Theme.ControlActive : Brushes.Transparent;
                label.Foreground = on ? Theme.Text : Theme.Dim;
                label.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
    }

    // ---------------------------------------------------------------- 步进数字

    public sealed class Stepper : StackPanel
    {
        private readonly TextBlock _value;
        private int _current;
        private readonly int _min, _max, _step;

        public event Action<int> Changed;

        public int Value
        {
            get => _current;
            set { _current = Clamp(value); _value.Text = _current + _suffix; }
        }

        public Stepper(int value, int min, int max, int step, string suffix = "")
        {
            Orientation = Orientation.Horizontal;
            _min = min; _max = max; _step = step;
            _current = Clamp(value);

            var minus = Btn("\u2212", () => Nudge(-_step));
            var plus = Btn("+", () => Nudge(_step));

            _value = new TextBlock
            {
                Text = _current + suffix,
                FontFamily = Theme.Num,
                FontSize = 12.5,
                Foreground = Theme.Text,
                MinWidth = 54,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _suffix = suffix;

            Children.Add(minus);
            Children.Add(_value);
            Children.Add(plus);
        }

        public Stepper Draggable()
        {
            _value.Cursor = Cursors.SizeWE;
            _value.Background = Brushes.Transparent;
            double origin = 0;
            int initial = 0;
            _value.MouseLeftButtonDown += (_, e) =>
            {
                origin = e.GetPosition(null).X;
                initial = Value;
                _value.CaptureMouse();
                e.Handled = true;
            };
            _value.MouseMove += (_, e) =>
            {
                if (!_value.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                var next = Clamp(initial + (int)Math.Round(e.GetPosition(null).X - origin));
                if (next == Value) return;
                Value = next;
                Changed?.Invoke(next);
            };
            _value.MouseLeftButtonUp += (_, e) => { _value.ReleaseMouseCapture(); e.Handled = true; };
            return this;
        }

        private readonly string _suffix;

        private int Clamp(int v) => Math.Max(_min, Math.Min(_max, v));

        private void Nudge(int delta)
        {
            int next = Clamp(_current + delta);
            if (next == _current) return;
            _current = next;
            _value.Text = _current + _suffix;
            var anim = new DoubleAnimation(1.12, 1, Theme.Ms(160))
            {
                EasingFunction = Theme.Ease,
            };
            _value.RenderTransformOrigin = new Point(0.5, 0.5);
            _value.RenderTransform = new ScaleTransform(1, 1);
            if (_value.RenderTransform is ScaleTransform st)
            {
                st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
            }
            Changed?.Invoke(_current);
        }

        private static Border Btn(string glyph, Action onClick)
        {
            var host = new Border
            {
                Width = 26,
                Height = 26,
                Background = Theme.ControlBg,
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = glyph,
                    FontFamily = Theme.Ui,
                    FontSize = 13,
                    Foreground = Theme.Dim,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            host.WithRadius(CornerRole.MiniButton);
            host.MouseEnter += (_, _) => host.Background = Theme.Hover;
            host.MouseLeave += (_, _) => host.Background = Theme.ControlBg;
            host.MouseLeftButtonUp += (_, e) => { e.Handled = true; onClick(); };
            return host;
        }
    }

    // ---------------------------------------------------------------- 可点击的小标签（多选）

    public sealed class Chip : Border
    {
        private bool _on;
        private readonly TextBlock _label;

        public event Action<bool> Changed;

        public bool IsOn
        {
            get => _on;
            set { if (_on == value) return; _on = value; Sync(); }
        }
        public string Key { get; }

        public Chip(string key, bool on)
        {
            Key = key;
            _on = on;
            _label = new TextBlock
            {
                Text = key,
                FontFamily = Theme.Ui,
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Padding = new Thickness(11, 5, 11, 5);
            Margin = new Thickness(0, 0, 6, 0);
            Cursor = Cursors.Hand;
            Child = _label;
            this.WithRadius(CornerRole.Chip);
            Sync();

            MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _on = !_on;
                Sync();
                Changed?.Invoke(_on);
            };
        }

        private void Sync()
        {
            Background = _on ? Theme.AccentSoft : Theme.ControlBg;
            BorderBrush = _on ? Theme.AccentLine : Theme.HairStrong;
            BorderThickness = new Thickness(1);
            _label.Foreground = _on ? Theme.Text : Theme.Dim;
            _label.FontWeight = _on ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    // ---------------------------------------------------------------- 皮肤选择

    /// <summary>四张可点击的皮肤卡片：墨夜 / 亚克力 / Claude / 暮色。点一下只预览，保存才落盘。</summary>
    public sealed class SkinPicker : Grid
    {
        private sealed class Item
        {
            public string Key;
            public Border Host;
            public TextBlock Check;
        }

        private readonly List<Item> _items = new();
        private string _value;
        public event Action<string> Changed;

        public SkinPicker(string value)
        {
            _value = Theme.Normalize(value);
            for (int i = 0; i < 4; i++)
                ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            AddCard(0, Theme.Ink, "墨夜");
            AddCard(1, Theme.Glass, "亚克力");
            AddCard(2, Theme.Claude, "Claude");
            AddCard(3, Theme.Dusk, "暮色");
        }

        private void AddCard(int column, string key, string title)
        {
            var heading = new TextBlock
            {
                Text = title,
                FontFamily = Theme.Display,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.Text,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var check = new TextBlock
            {
                Text = "\u2713",
                FontFamily = new FontFamily("Segoe UI Symbol, Segoe UI"),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.AccentInk,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            var titleRow = new Grid { Margin = new Thickness(0, 9, 0, 0) };
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleRow.Children.Add(heading);
            Grid.SetColumn(check, 1);
            titleRow.Children.Add(check);

            var stack = new StackPanel();
            stack.Children.Add(Swatch(key));
            stack.Children.Add(titleRow);

            var host = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11),
                Margin = new Thickness(0, 0, column == 3 ? 0 : 12, 0),
                Cursor = Cursors.Hand,
                Child = stack,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1, 1),
            };
            host.WithRadius(CornerRole.Card);
            Grid.SetColumn(host, column);
            Children.Add(host);

            var item = new Item { Key = key, Host = host, Check = check };
            _items.Add(item);
            Sync(item);

            host.MouseEnter += (_, _) =>
            {
                if (_value != key) host.Background = Theme.Hover;
            };
            host.MouseLeave += (_, _) =>
            {
                host.Background = _value == key ? Theme.AccentSoft : Theme.ControlBg;
                Scale(host, 1);
            };
            host.PreviewMouseLeftButtonDown += (_, _) => Scale(host, 0.975);
            host.PreviewMouseLeftButtonUp += (_, e) =>
            {
                Scale(host, 1);
                if (_value == key) return;
                _value = key;
                foreach (var it in _items) Sync(it);
                Changed?.Invoke(key);
            };
        }

        private void Sync(Item item)
        {
            bool on = item.Key == _value;
            item.Host.Background = on ? Theme.AccentSoft : Theme.ControlBg;
            item.Host.BorderBrush = on ? Theme.Accent : Theme.HairStrong;
            item.Host.BorderThickness = new Thickness(on ? 1.5 : 1);
            item.Check.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        private static void Scale(Border host, double to)
        {
            if (host.RenderTransform is ScaleTransform st)
            {
                st.BeginAnimation(ScaleTransform.ScaleXProperty, Theme.Anim(to, 110));
                st.BeginAnimation(ScaleTransform.ScaleYProperty, Theme.Anim(to, 110));
            }
        }

        /// <summary>缩略图故意写死四套配色，这样每张卡片永远展示自己的皮肤，而不是当前皮肤。</summary>
        private static FrameworkElement Swatch(string key)
        {
            Color bg, border, fg, accent, track, dim;
            string family;
            double barWidth;
            bool gradient = false;

            if (key == Theme.Dusk)
            {
                bg = Color.FromRgb(0xF3, 0xEF, 0xE6);
                border = Color.FromRgb(0xDA, 0xD4, 0xC8);
                fg = Color.FromRgb(0x26, 0x25, 0x1F);
                accent = Color.FromRgb(0xC6, 0x5E, 0x37);
                track = Color.FromRgb(0xDE, 0xD9, 0xCD);
                dim = Color.FromRgb(0x72, 0x6E, 0x63);
                family = Theme.DuskFont;
                barWidth = 46;
            }
            else if (key == Theme.Claude)
            {
                bg = Color.FromRgb(0xFA, 0xF9, 0xF5);
                border = Color.FromRgb(0xD3, 0xD1, 0xC7);
                fg = Color.FromRgb(0x26, 0x26, 0x24);
                accent = Color.FromRgb(0xD9, 0x77, 0x57);
                track = Color.FromArgb(0x1F, 0x1A, 0x1A, 0x1A);
                dim = Color.FromRgb(0x67, 0x5F, 0x52);
                family = Theme.ClaudeFont;
                barWidth = 54;
            }
            else if (key == Theme.Glass)
            {
                bg = Color.FromRgb(0x36, 0x49, 0x62);
                border = Color.FromRgb(0x2A, 0x2A, 0x2E);
                fg = Color.FromRgb(0xF5, 0xF5, 0xF7);
                accent = Color.FromRgb(0x7A, 0xF0, 0xD8);
                track = Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF);
                dim = Color.FromRgb(0x9A, 0x9A, 0xA2);
                family = "Segoe UI, Microsoft YaHei UI";
                barWidth = 42;
            }
            else
            {
                bg = Color.FromRgb(0x18, 0x1A, 0x20);
                border = Color.FromRgb(0x36, 0x39, 0x43);
                fg = Color.FromRgb(0xF5, 0xF5, 0xF7);
                accent = Color.FromRgb(0x7A, 0xF0, 0xD8);
                track = Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF);
                dim = Color.FromRgb(0x9A, 0x9A, 0xA2);
                family = "Segoe UI, Microsoft YaHei UI";
                barWidth = 62;
                gradient = true;
            }

            Brush background;
            if (gradient)
            {
                var gradientBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 1),
                };
                gradientBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x24, 0x28, 0x31), 0));
                gradientBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x10, 0x12, 0x17), 1));
                background = gradientBrush;
            }
            else
            {
                background = new SolidColorBrush(bg);
            }

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var aa = new TextBlock
            {
                Text = "Aa",
                FontFamily = new FontFamily(family),
                FontSize = key == Theme.Claude ? 20 : 18,
                FontWeight = key == Theme.Claude ? FontWeights.Normal : FontWeights.SemiBold,
                Foreground = new SolidColorBrush(fg),
                VerticalAlignment = VerticalAlignment.Center,
            };
            top.Children.Add(aa);
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = new SolidColorBrush(accent),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 1, 0),
            };
            Grid.SetColumn(dot, 1);
            top.Children.Add(dot);

            var trackBar = new Border
            {
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(track),
                Child = new Border
                {
                    Width = barWidth,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    CornerRadius = new CornerRadius(2),
                    Background = new SolidColorBrush(accent),
                },
            };

            var caption = new TextBlock
            {
                Text = key == Theme.Dusk ? "日落 18:26" : key == Theme.Claude ? "午后 14:30" : key == Theme.Glass ? "glass / blue" : "dark / mint",
                FontFamily = new FontFamily(key == Theme.Dusk ? Theme.DuskFont : key == Theme.Claude ? Theme.ClaudeFont : "Segoe UI"),
                FontSize = 8.5,
                Foreground = new SolidColorBrush(dim),
                Margin = new Thickness(0, 0, 0, 3),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(top);
            stack.Children.Add(caption);
            stack.Children.Add(trackBar);

            return new Border
            {
                Height = 64,
                Padding = new Thickness(10, 6, 10, 8),
                Background = background,
                BorderBrush = new SolidColorBrush(border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                Child = stack,
            };
        }
    }

    // ---------------------------------------------------------------- 页面切换动效

    public static void SlideIn(UIElement element)
    {
        element.Opacity = 0;
        var tt = new TranslateTransform(0, 8);
        element.RenderTransform = tt;

        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(1, Theme.Ms(170)) { EasingFunction = Theme.Ease });
        tt.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(0, Theme.Ms(220)) { EasingFunction = Theme.Ease });
    }
}
