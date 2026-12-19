using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DeskPanel.Ui;

internal sealed class Bar : FrameworkElement
{
    public static readonly DependencyProperty AccentProperty =
        DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(Bar),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    public event Action<double> Animated;

    private double _target;
    private double _value;
    private double _velocity;
    private bool _running;
    private bool _initialized;
    private double _lastTime;
    private bool _pausedByVisibility;

    public void SetTarget(double pct)
    {
        double next = Math.Max(0, Math.Min(100, pct));

        if (!_initialized)
        {
            _initialized = true;
            _target = next;
            _value = next;
            _velocity = 0;
            InvalidateVisual();
            Animated?.Invoke(_value);
            return;
        }

        // 目标没实质变化就别重启弹簧。面板是分层窗口：任何一帧失效都会让整个
        // 329×1104 DIP 的窗口重新做一次软件合成，一秒一次的无谓动画足够把单核吃掉几个点。
        if (Math.Abs(next - _target) < 0.5) return;

        _target = next;

        if (!_running && !_pausedByVisibility)
        {
            _running = true;
            _lastTime = 0;
            CompositionTarget.Rendering += OnFrame;
        }
    }

    private void OnFrame(object sender, EventArgs e)
    {
        double now = e is RenderingEventArgs rea ? rea.RenderingTime.TotalSeconds : _lastTime + 1.0 / 60;
        double dt = _lastTime <= 0 ? 1.0 / 60 : now - _lastTime;
        _lastTime = now;
        dt = Math.Clamp(dt, 0.001, 0.05);

        double omega = Theme.BarOmega;
        double zeta = Theme.BarZeta;
        double accel = omega * omega * (_target - _value) - 2 * zeta * omega * _velocity;
        _velocity += accel * dt;
        _value += _velocity * dt;

        if (Math.Abs(_target - _value) < 0.08 && Math.Abs(_velocity) < 0.4)
        {
            _value = _target;
            _velocity = 0;
            Stop();
        }

        InvalidateVisual();
        Animated?.Invoke(_value);
    }

    private void Stop()
    {
        if (!_running) return;
        _running = false;
        _pausedByVisibility = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    /// <summary>窗口被完全遮挡 / 隐藏时冻结弹簧，不再订阅 WPF 的逐帧回调。</summary>
    public void Suspend()
    {
        if (!_running) return;
        _running = false;
        _pausedByVisibility = true;
        CompositionTarget.Rendering -= OnFrame;
    }

    /// <summary>重新可见后从原来的位置和速度继续收敛。</summary>
    public void Resume()
    {
        if (!_pausedByVisibility) return;
        _pausedByVisibility = false;
        _running = true;
        _lastTime = 0;
        CompositionTarget.Rendering += OnFrame;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double r = h / 2;
        dc.DrawRoundedRectangle(Theme.Track, null, new Rect(0, 0, w, h), r, r);

        double pct = Math.Max(0, Math.Min(100, _value)) / 100.0;
        double fw = w * pct;
        if (fw < 0.5) return;
        fw = Math.Max(fw, h);
        dc.DrawRoundedRectangle(Accent, null, new Rect(0, 0, fw, h), r, r);
    }
}

internal sealed class MetricRow : Grid
{
    private readonly TextBlock _value;
    private readonly TextBlock _label;
    private readonly TextBlock _meta;
    private readonly Bar _bar;
    private string _standardLabel;
    private string _capacity;

    public void Capacity(string standardLabel, double used, double total)
    {
        _standardLabel = standardLabel;
        _capacity = total <= 0 ? "" : total >= 1024
            ? $"{used / 1024:0.##} / {total / 1024:0.##} TB"
            : $"{used:0.#} / {total:0.#} GB";
        if (!Theme.IsPaper) SetLabel(standardLabel);
        else SetMeta(_capacity);
    }

    public MetricRow(string name, Brush accent, Brush valueBrush = null)
    {
        Margin = new Thickness(0, 0, 0, 16);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _label = new TextBlock
        {
            Text = name,
            FontFamily = Theme.Ui,
            FontSize = 11.5,
            Foreground = Theme.Dim,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 3),
        };

        _value = new TextBlock
        {
            Text = "--",
            FontFamily = Theme.Num,
            FontSize = 23,
            Foreground = valueBrush ?? Theme.Text,
            HorizontalAlignment = HorizontalAlignment.Right,
            TextAlignment = TextAlignment.Right,
        };
        _value.AsMetricValue();

        // 温度/功耗这类附加读数贴在标签右边，不单独占一行
        _meta = new TextBlock
        {
            Text = "",
            FontFamily = Theme.Num,
            FontSize = 10.5,
            Foreground = Theme.Faint,
            Margin = new Thickness(7, 0, 0, 3),
            VerticalAlignment = VerticalAlignment.Bottom,
        };

        var labelBox = new Grid
        {
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        labelBox.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        labelBox.ColumnDefinitions.Add(new ColumnDefinition());
        _meta.TextTrimming = TextTrimming.CharacterEllipsis;
        SetColumn(_meta, 1);
        labelBox.Children.Add(_label);
        labelBox.Children.Add(_meta);

        head.Children.Add(labelBox);

        Grid.SetColumn(_value, 1);
        head.Children.Add(_value);
        Children.Add(head);

        _bar = new Bar
        {
            Height = 2,
            Accent = accent ?? Theme.Text,
            Margin = new Thickness(0, 8, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };

        var suffix = new TextBlock { Text = "%", FontSize = 12, FontFamily = Theme.Ui,
            Foreground = Theme.Faint, VerticalAlignment = VerticalAlignment.Center };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        SetColumn(suffix, 2);
        head.Children.Add(suffix);
        this.PaperLayout(on =>
        {
            Margin = new Thickness(0, 0, 0, Theme.IsClaude ? 11 : on ? 9 : 16);
            _label.MinWidth = on ? 49 : 0;
            _label.FontSize = Theme.IsClaude ? 13 : on ? 12.5 : 11.5;
            _label.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            _label.Foreground = on ? Theme.Text : Theme.Dim;
            _meta.FontSize = Theme.IsClaude ? 12 : on ? 11.6 : 10.5;
            _bar.Height = Theme.IsClaude ? 4 : on ? 3 : 2;
            _bar.Margin = new Thickness(0, on ? 2 : 8, 0, 0);
            _bar.Accent = Theme.IsClaude ? Theme.Accent : on && name == "GPU" ? Brushes.Peru :
                on && name == "内存" ? Theme.Purple : accent ?? Theme.Text;
            _value.FontSize = Theme.IsClaude ? 19 : on ? 20.5 : 23;
            _value.Margin = new Thickness(0, 0, on ? 3 : 0, 0);
            suffix.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (_value.Text != "--") _value.Text = _value.Text.TrimEnd('%') + (on ? "" : "%");
            if (_standardLabel != null)
            {
                SetLabel(on ? name : _standardLabel);
                SetMeta(on ? _capacity : "");
            }
        });

        _bar.Animated += v =>
        {
            string text = Theme.IsPaper ? $"{v:0}" : $"{v:0}%";
            if (_value.Text != text) _value.Text = text;
        };

        SetRow(_bar, 1);
        Children.Add(_bar);
    }

    public void SetLabel(string text)
    {
        if (_label.Text != text) _label.Text = text;
    }

    /// <summary>标签右边的小字（温度、功耗等）。传 null 或空串即隐藏。</summary>
    public void SetMeta(string text, Brush color = null)
    {
        if (_meta.Text != (text ?? "")) _meta.Text = text ?? "";
        _meta.Foreground = color ?? Theme.Faint;
    }

    public void Set(double pct, Brush color = null)
    {
        _bar.SetTarget(pct);
        if (color != null) _value.Foreground = color;
    }

    public void SuspendMotion() => _bar.Suspend();

    public void ResumeMotion() => _bar.Resume();
}

internal sealed class ServiceRow : Grid
{
    private readonly Ellipse _dot;
    private readonly Border _stop;
    private bool _confirming;
    private readonly DispatcherTimer _confirmTimer;
    private readonly bool _confirmStop;

    public event Action StartClicked;
    public event Action StopClicked;
    public event Action ExtraClicked;

    public ServiceRow(string name, bool hasExtra, bool confirmStop = true)
    {
        _confirmStop = confirmStop;
        Height = 34;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });

        _dot = new Ellipse { Width = 5, Height = 5, Fill = Theme.DotOff, VerticalAlignment = VerticalAlignment.Center };
        Children.Add(_dot);

        var label = new TextBlock
        {
            Text = name,
            FontFamily = Theme.Ui,
            FontSize = 13,
            Foreground = Theme.Text,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        label.PaperLayout(on => label.FontSize = on ? 12.5 : 13);
        Grid.SetColumn(label, 1);
        Children.Add(label);

        var start = MakeGlyph("\u25B6", Theme.Dim, () => StartClicked?.Invoke());
        Grid.SetColumn(start, 3);
        Children.Add(start);

        _stop = MakeGlyph("\u25A0", Theme.Faint, OnStop);
        Grid.SetColumn(_stop, 4);
        Children.Add(_stop);

        if (hasExtra)
        {
            var extra = MakeGlyph("\u2197", Theme.Faint, () => ExtraClicked?.Invoke());
            Grid.SetColumn(extra, 2);
            Children.Add(extra);
        }

        _confirmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        _confirmTimer.Tick += (_, _) => ResetConfirm();
    }

    public void SetOn(bool on)
    {
        _dot.Fill = on ? Theme.Accent : Theme.DotOff;
        _dot.Opacity = on ? 1 : 0.9;
    }

    private void OnStop()
    {
        if (!_confirmStop)
        {
            StopClicked?.Invoke();
            return;
        }
        if (!_confirming)
        {
            _confirming = true;
            if (_stop.Child is TextBlock t)
            {
                t.Text = "\u2715";
                t.Foreground = Theme.Danger;
            }
            _confirmTimer.Start();
            return;
        }
        ResetConfirm();
        StopClicked?.Invoke();
    }

    private void ResetConfirm()
    {
        _confirming = false;
        _confirmTimer.Stop();
        if (_stop.Child is TextBlock t)
        {
            t.Text = "\u25A0";
            t.Foreground = Theme.Faint;
        }
    }

    private static Border MakeGlyph(string glyph, Brush color, Action onClick)
    {
        var text = new TextBlock
        {
            Text = glyph,
            FontFamily = Theme.Ui,
            FontSize = 11,
            Foreground = color,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var host = new Border
        {
            Width = 20,
            Height = 20,
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Child = text,
            Cursor = Cursors.Hand,
        };
        host.WithRadius(CornerRole.IconButton);
        host.MouseEnter += (_, _) => host.Background = Theme.Hover;
        host.MouseLeave += (_, _) => host.Background = Brushes.Transparent;
        host.MouseLeftButtonUp += (_, e) => { e.Handled = true; onClick(); };
        return host;
    }
}

internal sealed class StartupRow : Grid
{
    /// <summary>启动项行高；滚动视口也按它算（旧代码散落多处 28）。</summary>
    public static double RowHeight => Theme.IsPaper ? 32 : 30;

    private readonly Border _track;
    private readonly Border _thumb;
    private readonly TextBlock _label;
    public bool Enabled { get; private set; }
    public event Action<bool> Toggled;

    public StartupRow(string name, string source, bool enabled, string note)
    {
        Height = RowHeight;
        Enabled = enabled;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

        _label = new TextBlock
        {
            Text = name,
            FontFamily = Theme.Ui,
            FontSize = 12.5,
            Foreground = Theme.Text,
            Opacity = enabled ? 1 : 0.45,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _label.ToolTip = new ToolTip
        {
            Content = new TextBlock
            {
                Text = name + "\n" + note,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 280,
                LineHeight = 19
            }
        };
        ToolTipService.SetInitialShowDelay(_label, 350);
        ToolTipService.SetShowDuration(_label, 20000);
        Children.Add(_label);

        var tag = new TextBlock
        {
            Text = source,
            FontFamily = Theme.Mono,
            FontSize = 9.5,
            Foreground = Theme.Faint,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 8, 0),
        };
        Grid.SetColumn(tag, 1);
        Children.Add(tag);

        _track = new Border
        {
            Width = 30,
            Height = 17,
            CornerRadius = new CornerRadius(9),
            Background = enabled ? Theme.Accent : Theme.Track,
            BorderBrush = enabled ? Brushes.Transparent : Theme.HairStrong,
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Cursor = Cursors.Hand,
        };

        _thumb = new Border
        {
            Width = 13,
            Height = 13,
            CornerRadius = new CornerRadius(7),
            Background = enabled ? Theme.OnAccent : Theme.Dim,
            HorizontalAlignment = enabled ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 2, 0),
        };
        this.PaperLayout(on =>
        {
            Height = RowHeight;
            ColumnDefinitions[1].Width = new GridLength(on ? 46 : 30);
            ColumnDefinitions[2].Width = new GridLength(on ? 44 : 36);
            tag.FontSize = on ? 11 : 9.5;
            _track.Width = on ? 32 : 30;
            _track.Height = on ? 18 : 17;
            _label.Opacity = Enabled ? 1 : on ? 0.65 : 0.45;
        });
        _track.Child = _thumb;
        _track.MouseLeftButtonUp += (_, e) => { e.Handled = true; Flip(); };

        // 整行可点：开关只有 30×17，按名字或行空白处也应该能切换
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        MouseLeftButtonUp += (_, e) => { e.Handled = true; Flip(); };

        Grid.SetColumn(_track, 2);
        Children.Add(_track);
    }

    private void Flip()
    {
        Enabled = !Enabled;
        _track.Background = Enabled ? Theme.Accent : Theme.Track;
        _track.BorderBrush = Enabled ? Brushes.Transparent : Theme.HairStrong;
        _thumb.Background = Enabled ? Theme.OnAccent : Theme.Dim;
        _thumb.HorizontalAlignment = Enabled ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        _label.Opacity = Enabled ? 1 : Theme.IsPaper ? 0.65 : 0.45;
        Toggled?.Invoke(Enabled);
    }
}

internal sealed class Pill : Border
{
    public Pill(string text, Brush accent, Action onClick)
    {
        // 墨夜仍是原来的小药丸；Claude 改成克制的圆角矩形。
        this.WithRadius(CornerRole.Pill);
        BorderBrush = Theme.HairStrong;
        BorderThickness = new Thickness(1);
        Background = Brushes.Transparent;
        Padding = new Thickness(10, 3.5, 10, 3.5);
        Cursor = Cursors.Hand;
        Child = new TextBlock
        {
            Text = text,
            FontFamily = Theme.Ui,
            FontSize = 10.5,
            Foreground = accent,
        };
        this.PaperLayout(on =>
        {
            BorderThickness = new Thickness(on ? 0 : 1);
            Padding = on ? new Thickness(8, 3, 0, 3) : new Thickness(10, 3.5, 10, 3.5);
            ((TextBlock)Child).FontSize = on ? 12 : 10.5;
        });
        MouseEnter += (_, _) => Background = Theme.Hover;
        MouseLeave += (_, _) => Background = Brushes.Transparent;
        MouseLeftButtonUp += (_, e) => { e.Handled = true; onClick(); };
    }
}

internal static class Parts
{
    public static TextBlock Section(string text) => new()
    {
        Text = text,
        FontFamily = Theme.Display,
        FontSize = 12.5,
        FontWeight = FontWeights.SemiBold,
        Foreground = Theme.Dim,
        Margin = new Thickness(0, 0, 0, 10),
    };

    public static Border Divider() => new()
    {
        Height = 1,
        Background = Theme.Hair,
        Margin = new Thickness(0, 17, 0, 17),
    };
}
/// <summary>一行小字读数：左边标签、右边数值，没有进度条（温度这类不适合画比例）。</summary>
internal sealed class SmallRow : Grid
{
    private readonly TextBlock _value;

    public SmallRow(string label)
    {
        Height = 20;
        Margin = new Thickness(0, 2, 0, 0);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Children.Add(new TextBlock
        {
            Text = label,
            FontFamily = Theme.Ui,
            FontSize = 11,
            Foreground = Theme.Dim,
            VerticalAlignment = VerticalAlignment.Center,
        });

        _value = new TextBlock
        {
            Text = "--",
            FontFamily = Theme.Num,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme.Text,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(_value, 1);
        Children.Add(_value);
    }

    public void Set(string text, Brush color = null)
    {
        if (_value.Text != text) _value.Text = text;
        _value.Foreground = color ?? Theme.Text;
    }
}
