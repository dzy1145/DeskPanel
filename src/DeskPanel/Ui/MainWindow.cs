using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeskPanel.Interop;
using DeskPanel.Metrics;
using DeskPanel.Services;
using DeskPanel.Startup;
using DeskPanel.Update;
using Microsoft.Win32;

namespace DeskPanel.Ui;

public sealed class MainWindow : Window
{
	private readonly Config _cfg;


	private bool _acrylicActive;

	private readonly Dictionary<string, MetricRow> _metricRows = new Dictionary<string, MetricRow>(StringComparer.OrdinalIgnoreCase);

	/// <summary>指标区的容器（盘符行热替换要用）。</summary>
	private StackPanel _metricHost;

	private readonly StackPanel _startupList = new StackPanel();

	private ScrollViewer _startupScroll;

	/// <summary>上次扫描结果的签名；没变化就不重建列表。</summary>
	private string _startupSig = "";
	private bool _startupBusy;



	private FrameworkElement _rootUi;

	private readonly TextBlock _clock = new TextBlock();
    private readonly TextBlock _seconds = new();

    private void UpdateClockText()
    {
        var now = DateTime.Now;
        bool seconds = _cfg.ClockSeconds > 0;
        _clock.Text = now.ToString(seconds && !Theme.IsPaper ? "HH:mm:ss" : "HH:mm");
        _seconds.Visibility = Theme.IsPaper && _cfg.ShowClock && seconds ? Visibility.Visible : Visibility.Collapsed;
        if (_seconds.Visibility == Visibility.Visible) _seconds.Text = now.ToString(":ss");
    }

	private readonly TextBlock _hint = new TextBlock();

	private Ellipse _servicesDot;

	private readonly List<ServiceRow> _serviceRows = new();

	/// <summary>内置的「屏蔽网线」服务行（不属于可编辑的 _cfg.Services）。</summary>
	private ServiceRow _wiredRow;
	private bool _wiredBlocked;
	private bool _wiredBusy;
	private int _serviceRunning;

	private StackPanel _servicesSection;


	private DesktopLayer _layer;

	/// <summary>主面板隐藏 / 被全屏应用完全盖住时为 true：所有周期更新、动画和采集都停。</summary>
	private volatile bool _renderingPaused;

	private MetricsEngine _metrics;

	private Tray _tray;

	private AppPanel _appPanel;

	private FileDropTarget _dropTarget;

	private DispatcherTimer _clockTimer;

	private DispatcherTimer _botTimer;

	private DispatcherTimer _startupTimer;

	private DispatcherTimer _usageTimer;

	/// <summary>自动检测更新的定时器（间隔取配置）。</summary>
	private DispatcherTimer _updateTimer;

	/// <summary>启动后那一次延迟检测（Loaded 可能触发多次，用它做幂等）。</summary>
	private DispatcherTimer _updateFirst;

	private bool _updateBusy;

	/// <summary>最近一次检测结果。</summary>
	private UpdateInfo _updateInfo;

	/// <summary>头部齿轮与新版本小红点。</summary>
	private Border _gear;
	private Border _gearDot;

	private UsageRing _ring5h;

	private UsageRing _ringWeek;

	private UsageRing _ringMonth;

	private TextBlock _usageHint;

	/// <summary>额度视图切换的淡出定时器；快速连点时必须停掉上一只，否则旧 tick 会把新选中的视图折叠。</summary>
	private DispatcherTimer _usageSwitchTimer;

	private bool _usageBusy;

	private Border _usageTitle;

	private TextBlock _usageTitleText;

	private Grid _usageBody;

	private StackPanel _usageSection;

	private UniformGrid _goView;
    private readonly StackPanel _customView = new() { VerticalAlignment = VerticalAlignment.Center,
        Cursor = Cursors.Hand, Background = Brushes.Transparent, Visibility = Visibility.Collapsed };
    private readonly TextBlock _customValue = new() { FontSize = 22, Foreground = Theme.Text };
    private readonly Border _customTrack = new() { Height = 5, Background = Theme.Track, Margin = new Thickness(4, 12, 4, 0) };
    private readonly Border _customFill = new() { Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left };
    private CancellationTokenSource _customRequest;
    private double _customRatio;

    private void StopCustom()
    {
        _customRequest?.Cancel();
        _customRequest = null;
    }

    private async void RefreshCustom()
    {
        var source = _cfg.Usage.Custom.FirstOrDefault(x => x.Id == _mode);
        if (source == null || !_cfg.Usage.Active(_mode) || _customRequest != null) return;
        using var request = new CancellationTokenSource();
        _customRequest = request;
        _usageHint.Text = "刷新中";
        var reading = await source.FetchAsync(request.Token);
        if (_customRequest != request || request.IsCancellationRequested) return;
        _customRequest = null;
        _customValue.Text = reading.Text;
        _customRatio = reading.Ratio ?? 0;
        _customTrack.Visibility = reading.Ratio.HasValue ? Visibility.Visible : Visibility.Collapsed;
        _customFill.Width = _customTrack.ActualWidth * _customRatio;
        _usageHint.Text = reading.Error == null ? DateTime.Now.ToString("HH:mm") : "刷新失败";
        _usageHint.ToolTip = reading.Error;
        _customView.ToolTip = reading.Error ?? reading.Text;
    }

	private FrameworkElement _dsView;

	// 百度千帆 Token Plan（积分制）
	private FrameworkElement _qfView;
	private TextBlock _qfPercent;
	private TextBlock _qfLine;
	private TextBlock _qfReset;
	private Border _qfFill;
	private Border _qfTimeFill;
	private Border _qfTimeTrack;
	private double _qfTrackWidth;
	private bool _qfBusy;
	private QianfanCredits.Snapshot _lastQianfan;

	private TextBlock _dsTotal;

	private TextBlock _dsSub;

	private string _mode = "go";

	private bool _balanceBusy;

	private DeepSeekBalance.Snapshot _lastBalance;

	private OpenCodeUsage.Snapshot _lastUsage;
	private FrameworkElement _currentUsageView;

	// Antigravity 模型额度（Gemini / Claude & GPT，通过 agy usage --json 读取）
	private AntigravityUsageView _agView;
	private bool _agBusy;
	private AntigravityUsage.Snapshot _lastAntigravity;
	private DateTime _lastAntigravityAttemptUtc;
	private CancellationTokenSource _agCts;

	public MainWindow()
	{
		_cfg = Config.Load();
		_wiredBlocked = WiredGuard.IsBlocked;
		_cfg.Theme = Theme.Normalize(_cfg.Theme);
		Theme.Apply(_cfg.Theme, _cfg.Style());
		base.Title = "DeskPanel";
		base.WindowStyle = WindowStyle.None;
		base.ResizeMode = ResizeMode.NoResize;
		base.ShowInTaskbar = false;
		base.AllowsTransparency = true;
		base.Background = Brushes.Transparent;
		base.Width = _cfg.Width;
		base.Height = 900.0;
		base.WindowStartupLocation = WindowStartupLocation.Manual;
		_rootUi = (FrameworkElement)BuildUi();
		base.Content = _rootUi;
		base.Loaded += OnLoaded;
		base.Closed += OnClosed;
	}

	private UIElement BuildUi()
	{
		Grid grid = new Grid();
		Border element = new Border
		{
			Background = Theme.Surface,
			BorderBrush = Theme.Hair,
			BorderThickness = new Thickness(1.0, 0.0, 0.0, 0.0)
		};
		grid.Children.Add(element);
		// 暖纸皮肤的纸纹与轻微受光，铺在底色之上、所有控件之下。
		grid.Children.Add(new PaperTexture());
		Grid grid2 = new Grid
		{
			// 纸感版面先把四周松开：左右 20 / 18，上下 18 / 14 DIP（旧：15 / 14，16 / 12）。
			Margin = new Thickness(20.0, 18.0, 18.0, 14.0)
		};
		for (int i = 0; i < 9; i++)
		{
			grid2.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
		}
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Grid grid3 = new Grid();
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		_clock.FontFamily = Theme.Num;
		_clock.FontSize = 19.0;
		_clock.Foreground = Theme.Text;
		UpdateClockText();
		_clock.Visibility = (_cfg.ShowClock ? Visibility.Visible : Visibility.Collapsed);
		var clockHost = new StackPanel { Orientation = Orientation.Horizontal };
        var logo = new Image { Width = 34, Height = 34, Margin = new Thickness(-3, 0, 6, 0) };
        _seconds.FontFamily = Theme.Num;
        _seconds.FontSize = 14;
        _seconds.Foreground = Theme.Faint;
        _seconds.VerticalAlignment = VerticalAlignment.Center;
        _seconds.Margin = new Thickness(1, 5, 0, 0);
        // Claude 顶栏的陶土色放射花饰。其余主题仍按各自原来的图标规则显示。
        var rosette = new Canvas { Width = 26, Height = 26, Margin = new Thickness(0, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        for (int i = 0; i < 9; i++)
        {
            rosette.Children.Add(new System.Windows.Shapes.Line
            {
                X1 = 13, X2 = 13, Y1 = i % 2 == 0 ? 0 : 2, Y2 = 25,
                Stroke = Theme.Accent, StrokeThickness = 2.35,
                RenderTransform = new RotateTransform(i * 20 + 6, 13, 13)
            });
        }
        var mark = new Border { Child = rosette };
        mark.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = _clock });
        clockHost.Children.Add(mark);
        clockHost.Children.Add(logo);
        clockHost.Children.Add(_clock);
        clockHost.Children.Add(_seconds);
        grid3.Children.Add(clockHost);
		_hint.FontFamily = Theme.Ui;
		_hint.FontSize = 10.0;
		_hint.Foreground = Theme.Faint;
		_hint.VerticalAlignment = VerticalAlignment.Bottom;
		_hint.Margin = new Thickness(0.0, 0.0, 0.0, 3.0);
		_hint.Text = "Win+D";
        clockHost.PaperLayout(on =>
        {
            rosette.Visibility = Theme.IsClaude ? Visibility.Visible : Visibility.Collapsed;
            logo.Visibility = Theme.IsDusk ? Visibility.Visible : Visibility.Collapsed;
            if (Theme.IsDusk && logo.Source == null)
            {
                var frames = System.Windows.Media.Imaging.BitmapDecoder.Create(
                    new Uri("pack://application:,,,/DeskPanel;component/Resources/app.ico"),
                    System.Windows.Media.Imaging.BitmapCreateOptions.None,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames;
                logo.Source = frames.OrderBy(f => Math.Abs(f.PixelWidth - 64)).First();
            }
            _clock.FontSize = Theme.IsClaude ? 28 : on ? 26 : 19;
            _clock.FontWeight = Theme.IsDusk ? FontWeights.SemiBold : FontWeights.Normal;
            _clock.VerticalAlignment = on ? VerticalAlignment.Center : VerticalAlignment.Stretch;
            grid2.Margin = on ? new Thickness(20, 14, 20, 16) : new Thickness(20, 18, 18, 14);
            if (_hint.Text is "Win+D" or "") _hint.Text = on ? "" : "Win+D";
            UpdateClockText();
        });
		Grid.SetColumn(_hint, 2);
		grid3.Children.Add(_hint);

		// 右上角齿轮：打开可视化设置
		_gearDot = new Border
		{
			Width = 5,
			Height = 5,
			CornerRadius = new CornerRadius(3),
			Background = Theme.Accent,
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0, 0, 0, 0),
			Visibility = Visibility.Collapsed,
		};

		var gearContent = new Grid();
		gearContent.Children.Add(new TextBlock
		{
			Text = "\u2699",
			FontFamily = Theme.Ui,
			FontSize = 12.5,
			Foreground = Theme.Faint,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		});
		gearContent.Children.Add(_gearDot);

		var gear = new Border
		{
			Width = 22,
			Height = 22,
			Margin = new Thickness(0, 0, 6, 0),
			Background = Brushes.Transparent,
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.Hand,
			ToolTip = "设置",
			Child = gearContent,
		};
		gear.WithRadius(CornerRole.IconButton);
        gear.PaperLayout(on =>
        {
            gear.Margin = new Thickness(0, 0, on ? 0 : 6, 0);
            ((TextBlock)gearContent.Children[0]).FontSize = on ? 17 : 12.5;
        });
		_gear = gear;
		gear.MouseEnter += delegate { gear.Background = Theme.Hover; };
		gear.MouseLeave += delegate { gear.Background = Brushes.Transparent; };
		gear.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
		{
			e.Handled = true;
			OpenSettings();
		};
		Grid.SetColumn(gear, 1);
		grid3.Children.Add(gear);
		grid2.Children.Add(grid3);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 17.0, 0.0, 0.0)
		};
		_metricHost = stackPanel;
		AddMetric(stackPanel, "CPU", "cpu", Theme.Accent);
		AddMetric(stackPanel, "GPU", "gpu", Theme.Purple);
		AddMetric(stackPanel, "内存", "mem", Theme.Text);
		foreach (string drife in _cfg.Drives)
		{
			AddMetric(stackPanel, drife, "drive:" + drife, Theme.Drive);
		}
		Grid.SetRow(stackPanel, 1);
		grid2.Children.Add(stackPanel);
		Border element2 = Parts.Divider();
		Grid.SetRow(element2, 2);
		grid2.Children.Add(element2);
		AppPanel element3 = (_appPanel = new AppPanel(_cfg, delegate(string msg)
		{
			_hint.Text = msg;
		}));
		Grid.SetRow(element3, 3);
		grid2.Children.Add(element3);
		Border element4 = Parts.Divider();
		Grid.SetRow(element4, 4);
		grid2.Children.Add(element4);
		StackPanel stackPanel2 = new StackPanel();
		Grid grid4 = new Grid();
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid4.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		_servicesDot = MakeDot();
		_servicesDot.Margin = new Thickness(0.0, 0.0, 5.0, 0.0);
		stackPanel3.Children.Add(_servicesDot);
		stackPanel3.Children.Add(new TextBlock
		{
			Text = "服务",
			FontFamily = Theme.Display,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = Theme.Dim,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0)
		});
		grid4.Children.Add(stackPanel3);
        var serviceTitle = (TextBlock)stackPanel3.Children[1];
        serviceTitle.AsPanelHeading();
        stackPanel3.PaperLayout(on =>
        {
            _servicesDot.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            serviceTitle.Margin = new Thickness(on ? 0 : 4, 0, 0, 0);
        });
		// 服务标题右侧的「+ 新增」
		var addService = new Pill("+ 新增", Theme.Dim, delegate
		{
			AddServiceClicked();
		});
		addService.HorizontalAlignment = HorizontalAlignment.Right;
		addService.VerticalAlignment = VerticalAlignment.Center;
		Grid.SetColumn(addService, 1);
		grid4.Children.Add(addService);
		stackPanel2.Children.Add(grid4);

		_servicesSection = new StackPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(_servicesSection);
		RebuildServiceRows();
		stackPanel2.Visibility = Visibility.Visible;
		Grid.SetRow(stackPanel2, 5);
		grid2.Children.Add(stackPanel2);
		Border element5 = Parts.Divider();
		Grid.SetRow(element5, 6);
		grid2.Children.Add(element5);
		Grid grid5 = new Grid();
		grid5.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid5.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		Grid grid6 = new Grid();
		grid6.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid6.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		var startupTitle = Parts.Section("开机启动");
        startupTitle.AsPanelHeading();
        grid6.Children.Add(startupTitle);
		Pill addStartup = null;
		addStartup = new Pill("+ 新增", Theme.Dim, delegate
		{
			ShowStartupAddMenu(addStartup);
		});
		addStartup.VerticalAlignment = VerticalAlignment.Top;
		Grid.SetColumn(addStartup, 1);
		grid6.Children.Add(addStartup);
		grid5.Children.Add(grid6);
		ScrollViewer scrollViewer = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Content = _startupList,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			MaxHeight = StartupRow.RowHeight * 7
		};
		Grid.SetRow(scrollViewer, 1);
		_startupScroll = scrollViewer;
		grid5.Children.Add(scrollViewer);

		Grid.SetRow(grid5, 7);
		grid2.Children.Add(grid5);
		StackPanel stackPanel5 = new StackPanel
		{
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		Grid grid7 = new Grid();
		grid7.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid7.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		_usageTitle = new Border
		{
			Background = Brushes.Transparent,
			Padding = new Thickness(4.0, 2.0, 6.0, 2.0),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Cursor = Cursors.Hand,
			ToolTip = null
		};
		_usageTitle.WithRadius(CornerRole.Ghost);
		TextBlock titleText = Parts.Section("额度");
		titleText.Margin = new Thickness(0.0);
        titleText.TextTrimming = TextTrimming.CharacterEllipsis;
        titleText.LineHeight = 22;
        titleText.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
		titleText.VerticalAlignment = VerticalAlignment.Center;
		_usageTitleText = titleText;
		_usageTitle.Child = titleText;
		_usageTitle.MouseEnter += delegate
		{
			titleText.Foreground = Theme.Text;
			_usageTitle.Background = Theme.Hover;
		};
		_usageTitle.MouseLeave += delegate
		{
			titleText.Foreground = Theme.IsClaude ? Theme.Text : Theme.Dim;
			_usageTitle.Background = Brushes.Transparent;
		};
		_usageTitle.MouseLeftButtonUp += delegate(object _, MouseButtonEventArgs e)
		{
			e.Handled = true;
			ToggleUsageMode();
		};
		grid7.Children.Add(_usageTitle);
		_usageHint = new TextBlock
		{
			Text = "",
			FontFamily = Theme.Ui,
			FontSize = 10.0,
			Foreground = Theme.Faint,
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(_usageHint, 1);
		grid7.Children.Add(_usageHint);
		stackPanel5.Children.Add(grid7);
		_usageBody = new Grid
		{
			Height = 88.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		_goView = new UniformGrid
		{
			Columns = 3,
			Cursor = Cursors.Hand,
			Background = Brushes.Transparent,
			ToolTip = "OpenCode Go 订阅额度，点一下重新拉取"
		};
		_ring5h = new UsageRing
		{
			Label = "5h",
			Window = TimeSpan.FromHours(5.0)
		};
		_ringWeek = new UsageRing
		{
			Label = "周",
			Window = TimeSpan.FromDays(7.0)
		};
		_ringMonth = new UsageRing
		{
			Label = "月",
			Window = TimeSpan.FromDays(30.0)
		};
		_goView.Children.Add(_ring5h);
		_goView.Children.Add(_ringWeek);
		_goView.Children.Add(_ringMonth);
		_goView.MouseLeftButtonUp += delegate(object _, MouseButtonEventArgs e)
		{
			e.Handled = true;
			RefreshUsage();
		};
		_usageBody.Children.Add(_goView);
        _codexShort.Visibility = Visibility.Collapsed;
        _codexView.Children.Add(_codexShort);
        _codexView.Children.Add(_codexWeek);
        _codexView.MouseLeftButtonUp += (_, _) => RefreshCodex();
        _usageBody.Children.Add(_codexView);
		_dsView = BuildDeepSeekView();
		_usageBody.Children.Add(_dsView);
		_qfView = BuildQianfanView();
		_usageBody.Children.Add(_qfView);
		_agView = new AntigravityUsageView
		{
			Visibility = Visibility.Collapsed
		};
		_agView.RefreshRequested += delegate
		{
			RefreshAntigravity(force: true);
		};
		_usageBody.Children.Add(_agView);
		_customValue.FontFamily = Theme.Num;
        _customView.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = _customValue });
        _customTrack.Child = _customFill;
        _customTrack.SizeChanged += (_, _) => _customFill.Width = _customTrack.ActualWidth * _customRatio;
        _customView.Children.Add(_customTrack);
        _customView.MouseLeftButtonUp += (_, _) => RefreshCustom();
        _usageBody.Children.Add(_customView);
        stackPanel5.Children.Add(_usageBody);
		Grid.SetRow(stackPanel5, 10);
		grid2.Children.Add(stackPanel5);
		_usageSection = stackPanel5;
        titleText.AsPanelHeading();
        _usageBody.PaperLayout(_ => UpdateUsageLayout());
		// 没启用额度区就整块隐藏，也不发请求
		stackPanel5.Visibility = (_cfg.Usage.HasSources ? Visibility.Visible : Visibility.Collapsed);
		OpenCodeUsage.Snapshot snapshot = _cfg.Usage.Active("go") ? OpenCodeUsage.LoadCache() : null;
		if (snapshot != null)
		{
			ApplyUsage(snapshot, stale: true);
		}
		DeepSeekBalance.Snapshot snapshot2 = _cfg.Usage.Active("deepseek") ? DeepSeekBalance.LoadCache() : null;
		if (snapshot2 != null)
		{
			ApplyBalance(snapshot2, stale: true);
		}
		QianfanCredits.Snapshot snapshot3 = _cfg.Usage.Active("qianfan") ? QianfanCredits.LoadCache() : null;
		if (snapshot3 != null)
		{
			ApplyQianfan(snapshot3, stale: true);
		}
		AntigravityUsage.Snapshot snapshot4 = _cfg.Usage.Active("antigravity") ? AntigravityUsage.LoadCache() : null;
		if (snapshot4 != null)
		{
			ApplyAntigravity(snapshot4, stale: true);
		}
		_mode = _cfg.Usage.Resolve(_cfg.Usage.Mode);
		if (_cfg.Usage.HasSources) ShowUsageBody(animated: false);
		RefreshUsage();
		RefreshBalance();
		RefreshQianfan();
		_usageTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMinutes(1.0)
		};
		_usageTimer.Tick += delegate
		{
			if (_renderingPaused) return;
			RefreshUsage();
			RefreshBalance();
			RefreshQianfan();
			RefreshCodex();
			RefreshAntigravity(force: false);
			RefreshCustom();
			ApplyQianfanBar(_lastQianfan);   // 时间条每分钟自己走，不用等网络
			_agView?.RedrawTimeBars();
		};
		if (_cfg.Usage.HasSources)
		{
			_usageTimer.Start();
		}
		grid.Children.Add(grid2);
		return grid;
	}

	private FrameworkElement BuildDeepSeekView()
	{
		StackPanel obj = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center,
			Cursor = Cursors.Hand,
			ToolTip = "DeepSeek 官方余额，点一下重新拉取",
			Visibility = Visibility.Collapsed
		};
		_dsTotal = new TextBlock
		{
			Text = "¥--",
			FontFamily = Theme.Num,
			FontSize = 30.0,
			Foreground = Theme.Text,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		_dsTotal.AsMetricValue();
		obj.Children.Add(_dsTotal);
		_dsSub = new TextBlock
		{
			Text = "",
			FontFamily = Theme.Ui,
			FontSize = 10.5,
			Foreground = Theme.Faint,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		obj.Children.Add(_dsSub);
		obj.MouseLeftButtonUp += delegate(object _, MouseButtonEventArgs e)
		{
			e.Handled = true;
			RefreshBalance();
		};
		return obj;
	}

	/// <summary>百度千帆 Token Plan：套餐余量进度条 + 百分比 + 剩余/总量积分（照官方控制台那一块）。</summary>
	private FrameworkElement BuildQianfanView()
	{
		var panel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = Cursors.Hand,
			ToolTip = "百度千帆 Token Plan 余量，点一下重新拉取",
			Visibility = Visibility.Collapsed,
		};

		_qfReset = new TextBlock
		{
			Text = "套餐余量",
			FontFamily = Theme.Ui,
			FontSize = 9.5,
			Foreground = Theme.Faint,
			Margin = new Thickness(0, 0, 0, 2),
		};
		panel.Children.Add(_qfReset);

		var row = new Grid();
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

		_qfPercent = new TextBlock
		{
			Text = "--%",
			FontFamily = Theme.Num,
			FontSize = 26,
			Foreground = Theme.Text,
		};
		_qfPercent.AsMetricValue();
		row.Children.Add(_qfPercent);

		_qfLine = new TextBlock
		{
			Text = "剩余 -- / 总量 -- 积分",
			FontFamily = Theme.Ui,
			FontSize = 9.5,
			Foreground = Theme.Faint,
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Bottom,
			Margin = new Thickness(0, 0, 0, 4),
		};
		Grid.SetColumn(_qfLine, 1);
		row.Children.Add(_qfLine);
		panel.Children.Add(row);

		var track = new Border
		{
			Height = 6,
			CornerRadius = new CornerRadius(3),
			Background = Theme.Track,
			Margin = new Thickness(0, 8, 0, 0),
			ClipToBounds = true,
		};
		_qfFill = new Border
		{
			Height = 6,
			CornerRadius = new CornerRadius(3),
			Background = Theme.Accent,
			HorizontalAlignment = HorizontalAlignment.Left,
			Width = 0,
		};
		track.Child = _qfFill;
		track.SizeChanged += delegate
		{
			_qfTrackWidth = track.ActualWidth;
			ApplyQianfanBar(_lastQianfan);
		};
		panel.Children.Add(track);

		// 余量条下面那条更细的：套餐剩余时间（越靠近重置越短），颜色和 OpenCode 三环一致
		_qfTimeTrack = new Border
		{
			Height = 2,
			CornerRadius = new CornerRadius(1),
			Background = Theme.Hair,
			Margin = new Thickness(0, 5, 0, 0),
			ClipToBounds = true,
		};
		_qfTimeFill = new Border
		{
			Height = 2,
			CornerRadius = new CornerRadius(1),
			Background = Theme.Purple,   // 和 OpenCode Go 外环「刷新进度」同一个紫
			HorizontalAlignment = HorizontalAlignment.Left,
			Width = 0,
		};
		_qfTimeTrack.Child = _qfTimeFill;
		_qfTimeTrack.SizeChanged += delegate { ApplyQianfanBar(_lastQianfan); };
		panel.Children.Add(_qfTimeTrack);

		panel.MouseLeftButtonUp += delegate(object _, MouseButtonEventArgs e)
		{
			e.Handled = true;
			RefreshQianfan();
		};
		return panel;
	}

	private void ApplyQianfan(QianfanCredits.Snapshot snap, bool stale)
	{
		if (snap == null) return;
		_lastQianfan = snap;

		_qfPercent.Text = snap.Ok ? snap.Percent.ToString("0.##") + "%" : "--%";
		_qfLine.Text = snap.Ok
			? $"剩余 {snap.Remaining:#,0.##} / 总量 {snap.Total:#,0.##} 积分"
			: "未取到余量";
		_qfReset.Text = snap.Ok
			? (string.IsNullOrWhiteSpace(snap.ResetText) ? "套餐余量" : "套餐余量 · " + snap.ResetText + " 重置")
			: "套餐余量";
		_qfPercent.Foreground = snap.Ok ? Theme.Text : Theme.Faint;
		ApplyQianfanBar(snap);

		if (_mode == "qianfan")
		{
			_usageHint.Text = snap.FetchedAt.ToString("HH:mm") + (stale ? " · 缓存" : "");
			_usageHint.ToolTip = snap.Ok ? null : snap.Error;
		}
	}

	private void ApplyQianfanBar(QianfanCredits.Snapshot snap)
	{
		if (_qfFill != null && _qfTrackWidth > 0)
		{
			double pct = snap != null && snap.Ok ? Math.Clamp(snap.Percent, 0, 100) : 0;
			_qfFill.Width = Math.Max(0, _qfTrackWidth * pct / 100.0);
		}

		// 下面那条：套餐剩余时间，越接近重置越短（跟余量条同一套宽度，视觉上就是两条在赛跑）
		if (_qfTimeTrack == null || _qfTimeFill == null) return;

		double remainFraction = 0;
		bool known = false;
		if (snap?.PeriodStart is DateTime start && snap.PeriodEnd is DateTime end && end > start)
		{
			known = true;
			double totalSeconds = (end - start).TotalSeconds;
			double leftSeconds = (end - DateTime.Now).TotalSeconds;
			remainFraction = totalSeconds <= 0 ? 0 : Math.Clamp(leftSeconds / totalSeconds, 0, 1);
		}

		_qfTimeTrack.Visibility = known ? Visibility.Visible : Visibility.Collapsed;
		if (known)
		{
			double width = _qfTimeTrack.ActualWidth;
			_qfTimeFill.Width = Math.Max(1.5, width * remainFraction);
		}
	}

	private void RefreshQianfan()
	{
		if (!_cfg.Usage.Active("qianfan") || _qfBusy) return;
		if (string.IsNullOrWhiteSpace(_cfg.Usage.QianfanCurl)) return;

		_qfBusy = true;
		string curl = _cfg.Usage.QianfanCurl;
		Task.Run(() => QianfanCredits.FetchAsync(curl)).ContinueWith(delegate(Task<QianfanCredits.Snapshot> t)
		{
			if (t.Status != TaskStatus.RanToCompletion) return;
			QianfanCredits.Snapshot snap = t.Result;
			base.Dispatcher.BeginInvoke((Action)delegate
			{
				_qfBusy = false;
				if (_renderingPaused) return;
				if (snap.Ok)
				{
					ApplyQianfan(snap, stale: false);
					QianfanCredits.SaveCache(snap);
					Log.Write($"qianfan: {snap.Percent:0.##}% 剩余 {snap.Remaining:0.##}/{snap.Total:0.##}");
				}
				else
				{
					QianfanCredits.Snapshot cached = _lastQianfan ?? QianfanCredits.LoadCache();
					if (cached != null) ApplyQianfan(cached, stale: true);
					if (_mode == "qianfan")
					{
						_usageHint.Text = "取余量失败";
						_usageHint.ToolTip = snap.Error;
					}
					Log.Write("qianfan: " + snap.Error);
				}
			});
		});
	}
	private void ToggleUsageMode()
	{
		var next = _cfg.Usage.Resolve(_mode, advance: true);
        if (next == "" || next == _mode) return;
        _mode = next;
        _cfg.Usage.Mode = _mode;
		bool saved = _cfg.Save();
		ShowUsageBody(animated: true);
		if (!saved) _hint.Text = "保存失败：" + _cfg.LastSaveError;
		switch (_mode)
		{
            case "codex": break;
            case "antigravity": break;
            case string id when id.StartsWith("custom:"): break;
			case "deepseek":
				RefreshBalance();
				break;
			case "qianfan":
				RefreshQianfan();
				break;
			default:
				RefreshUsage();
				break;
		}
	}

	private void ShowUsageBody(bool animated)
	{
		_usageSwitchTimer?.Stop();
		_usageSwitchTimer = null;
		_usageHint.Text = "";
        _usageHint.ToolTip = null;
        UpdateUsageLayout();
        RefreshCodex();
        StopCustom();
        var custom = _cfg.Usage.Custom.FirstOrDefault(x => x.Id == _mode);
        if (custom != null)
        {
            _customValue.Text = "--";
            _customTrack.Visibility = Visibility.Collapsed;
            _customView.ToolTip = null;
            RefreshCustom();
        }
        FrameworkElement frameworkElement = _mode switch
		{
			"deepseek" => _dsView,
			"qianfan" => _qfView,
            "codex" => _codexView,
            "antigravity" => _agView,
			_ => custom != null ? _customView : _goView,
		};
		var sourceName = _mode switch
		{
			"deepseek" => "DeepSeek",
			"qianfan" => "千帆",
            "codex" => "Codex",
            "antigravity" => "Antigravity",
			_ => custom?.Name ?? "Go",
		};
		if (_mode == "antigravity")
		{
			if (_lastAntigravity != null && _lastAntigravity.Ok)
			{
				_usageHint.Text = _lastAntigravity.FetchedAt.ToString("HH:mm");
				_usageHint.ToolTip = "Antigravity 额度（基于 agy CLI），点卡片重新拉取";
			}
			RefreshAntigravity(force: false);
		}
		var names = _cfg.Usage.All.Where(x => _cfg.Usage.Visible(x.Id)).Select(x => x.Name).ToArray();
        _usageTitle.IsHitTestVisible = names.Length > 1;
        _usageTitle.ToolTip = names.Length > 1 ? string.Join(" · ", names) : null;
        _usageTitleText.Text = names.Length > 1 ? $"额度 ⇄ {sourceName}" : $"额度 · {sourceName}";
        FrameworkElement[] allViews = { _goView, _dsView, _qfView, _codexView, _agView, _customView };
        FrameworkElement hide = _currentUsageView != null && _currentUsageView != frameworkElement && _currentUsageView.Visibility == Visibility.Visible
            ? _currentUsageView
            : null;
        _currentUsageView = frameworkElement;
        foreach (FrameworkElement other in allViews)
		{
			if (other != null && other != frameworkElement && (!animated || other != hide))
			{
				other.BeginAnimation(UIElement.OpacityProperty, null);
				other.Opacity = 1.0;
				other.Visibility = Visibility.Collapsed;
				other.IsHitTestVisible = false;
			}
		}
		frameworkElement.BeginAnimation(UIElement.OpacityProperty, null);
		frameworkElement.Visibility = Visibility.Visible;
		frameworkElement.IsHitTestVisible = true;
		if (!animated || hide == null)
		{
			if (hide != null)
			{
				hide.BeginAnimation(UIElement.OpacityProperty, null);
				hide.Visibility = Visibility.Collapsed;
				hide.Opacity = 1.0;
			}
			frameworkElement.Opacity = 1.0;
			frameworkElement.RenderTransform = Transform.Identity;
			return;
		}
		IEasingFunction ease = Theme.Ease;
		frameworkElement.Opacity = 0.0;
		TranslateTransform translateTransform = (TranslateTransform)(frameworkElement.RenderTransform = new TranslateTransform(0.0, 10.0));
		hide.IsHitTestVisible = false;
		hide.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, Theme.Ms(110.0))
		{
			EasingFunction = ease
		});
		translateTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0.0, Theme.Ms(260.0))
		{
			EasingFunction = ease
		});
		frameworkElement.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, Theme.Ms(210.0))
		{
			EasingFunction = ease,
			BeginTime = Theme.Ms(70.0)
		});
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = Theme.Ms(130.0)
		};
		_usageSwitchTimer = timer;
		timer.Tick += delegate
		{
			timer.Stop();
			if (ReferenceEquals(_usageSwitchTimer, timer)) _usageSwitchTimer = null;
			if (!ReferenceEquals(_currentUsageView, hide))
			{
				hide.Visibility = Visibility.Collapsed;
				hide.BeginAnimation(UIElement.OpacityProperty, null);
				hide.Opacity = 1.0;
			}
		};
		timer.Start();
	}

	private void RefreshBalance()
	{
		if (!_cfg.Usage.Active("deepseek") || _balanceBusy)
		{
			return;
		}
		_balanceBusy = true;
		string key = _cfg.Usage.DeepSeekKey;
		Task.Run(() => DeepSeekBalance.FetchAsync(key)).ContinueWith(delegate(Task<DeepSeekBalance.Snapshot> t)
		{
			if (t.Status == TaskStatus.RanToCompletion)
			{
				DeepSeekBalance.Snapshot snap = t.Result;
				base.Dispatcher.BeginInvoke((Action)delegate
				{
					_balanceBusy = false;
					if (_renderingPaused) return;
					if (snap.Error != null)
					{
						DeepSeekBalance.Snapshot snapshot = _lastBalance ?? DeepSeekBalance.LoadCache();
						if (snapshot != null)
						{
							ApplyBalance(snapshot, stale: true);
							if (_mode == "deepseek")
							{
								_usageHint.Text = snapshot.FetchedAt.ToString("HH:mm") + " · 缓存";
								_usageHint.ToolTip = "这一轮没取到（" + snap.Error + "），显示上次成功的余额";
							}
						}
						else if (_mode == "deepseek")
						{
							_usageHint.Text = "取余额失败";
							_usageHint.ToolTip = snap.Error;
						}
						Log.Write("balance: " + snap.Error);
					}
					else
					{
						ApplyBalance(snap, stale: false);
						DeepSeekBalance.SaveCache(snap);
						Log.Write($"balance: {snap.Total:0.00} {snap.Currency}");
					}
				});
			}
		});
	}

	private void ApplyBalance(DeepSeekBalance.Snapshot snap, bool stale)
	{
		_lastBalance = snap;
		string value = (string.Equals(snap.Currency, "CNY", StringComparison.OrdinalIgnoreCase) ? "¥" : "$");
		_dsTotal.Text = $"{value}{snap.Total:0.00}";
		_dsTotal.Foreground = ((snap.Total <= 5.0) ? Theme.Warn : Theme.Text);
		_dsSub.Text = $"赠金 {value}{snap.Granted:0.00} · 充值 {value}{snap.ToppedUp:0.00}";
		if (!stale && _mode == "deepseek")
		{
			_usageHint.Text = snap.FetchedAt.ToString("HH:mm");
			_usageHint.ToolTip = "DeepSeek 官方余额，点数字重新拉取";
		}
	}

	private readonly UniformGrid _codexView = new() { Columns = 1, Background = Brushes.Transparent, Cursor = Cursors.Hand };
    private readonly UsageRing _codexShort = new() { Label = "5h", Window = TimeSpan.FromHours(5) };
    private readonly UsageRing _codexWeek = new() { Label = "周", Window = TimeSpan.FromDays(7) };
    private bool _readingCodex;

    private void UpdateUsageLayout()
    {
        bool codexSingle = _codexView.Columns == 1;
        bool duskSingle = Theme.IsDusk && codexSingle;
        bool claudeSingle = Theme.IsClaude && codexSingle;
        // 多来源时固定外层高度，避免底部对齐使切换入口随卡片上下移动。
        bool compact = duskSingle && _mode == "codex" && !_cfg.Usage.All.Any(x => x.Id != "codex" && _cfg.Usage.Visible(x.Id));
        bool tall = _cfg.Usage.Active("antigravity") && !compact;
        _usageBody.Height = compact ? 58 : tall ? AntigravityUsageView.PreferredHeight : 88;
        _usageBody.Margin = new Thickness(0, compact ? 8 : tall ? 4 : 2, 0, 0);
        _codexView.Height = duskSingle ? 58 : claudeSingle ? 88 : double.NaN;
        _codexView.VerticalAlignment = (duskSingle || claudeSingle) ? VerticalAlignment.Center : VerticalAlignment.Stretch;
        _usageTitle.Padding = new Thickness(Theme.IsPaper ? 0 : 4, 2, 6, 2);
        _usageHint.FontSize = Theme.IsPaper ? 12 : 10;
        // 保持与当前 Codex 列数和皮肤绑定，避免切离 Codex 淡出期间回退成圆环闪现。
        _codexShort.HorizontalSummary = _codexWeek.HorizontalSummary = duskSingle || claudeSingle;
    }

    private void StopAntigravity()
    {
        try { _agCts?.Cancel(); } catch { }
        _agCts?.Dispose();
        _agCts = null;
        _agBusy = false;
    }

    private void RefreshAntigravity(bool force)
    {
        if (_mode != "antigravity" || !_cfg.Usage.Active("antigravity") || _agBusy) return;
        if (!force && _lastAntigravityAttemptUtc != default &&
            DateTime.UtcNow - _lastAntigravityAttemptUtc < TimeSpan.FromMinutes(2))
            return;

        _agBusy = true;
        _lastAntigravityAttemptUtc = DateTime.UtcNow;
        if (_mode == "antigravity")
        {
            _usageHint.Text = _lastAntigravity is { Ok: true }
                ? _lastAntigravity.FetchedAt.ToString("HH:mm") + " · 刷新中"
                : "刷新中";
        }

        _agCts?.Dispose();
        var cts = new CancellationTokenSource();
        _agCts = cts;
        Task.Run(() => AntigravityUsage.FetchAsync(cts.Token)).ContinueWith(delegate (Task<AntigravityUsage.Snapshot> t)
        {
            if (t.Status != TaskStatus.RanToCompletion) return;
            AntigravityUsage.Snapshot snap = t.Result;
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke((Action)delegate
            {
                if (!ReferenceEquals(_agCts, cts)) return;
                _agBusy = false;
                if (_renderingPaused || cts.IsCancellationRequested) return;
                if (snap.Ok)
                {
                    ApplyAntigravity(snap, stale: false);
                    AntigravityUsage.SaveCache(snap);
                    string summary = string.Join(", ", snap.Groups.Select(g =>
                        $"{g.ShortName}(5h={g.Short?.UsedPercent}%,w={g.Weekly?.UsedPercent}%)"));
                    Log.Write("antigravity: " + summary);
                }
                else
                {
                    AntigravityUsage.Snapshot cached = _lastAntigravity ?? AntigravityUsage.LoadCache();
                    if (cached != null && cached.Ok)
                    {
                        ApplyAntigravity(cached, stale: true);
                        if (_mode == "antigravity")
                        {
                            _usageHint.Text = cached.FetchedAt.ToString("HH:mm") + " · 缓存";
                            _usageHint.ToolTip = "本次未取到（" + snap.Error + "），显示上次成功数据；点卡片重试";
                        }
                    }
                    else
                    {
                        _agView?.Apply(snap);
                        if (_mode == "antigravity")
                        {
                            _usageHint.Text = "读取失败";
                            _usageHint.ToolTip = snap.Error;
                        }
                    }
                    Log.Write("antigravity: " + snap.Error);
                }
            });
        });
    }

    private void ApplyAntigravity(AntigravityUsage.Snapshot snap, bool stale)
    {
        if (snap == null) return;
        _lastAntigravity = snap;
        _agView?.Apply(snap);
        if (_mode == "antigravity")
        {
            _usageHint.Text = snap.FetchedAt.ToString("HH:mm") + (stale ? " · 缓存" : "");
            _usageHint.ToolTip = stale
                ? "缓存的 Antigravity 额度，点卡片重新拉取"
                : "Antigravity 额度（基于 agy CLI），点卡片重新拉取";
        }
    }

    private async void RefreshCodex()
    {
        if (_mode != "codex" || !_cfg.Usage.Active("codex") || _readingCodex) return;
        _readingCodex = true;
        CodexUsage data = null;
        try { data = await Task.Run(CodexUsage.Read); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException) { }
        // 构造窗口时可能尚未安装 WPF 同步上下文，显式回到窗口线程。
        if (!Dispatcher.HasShutdownStarted)
            _ = Dispatcher.InvokeAsync(() => ApplyCodex(data));
    }

    private void ApplyCodex(CodexUsage data)
    {
        _readingCodex = false;
        if (_mode != "codex" || !_cfg.Usage.Active("codex")) return;
        var now = DateTime.Now;
        void Apply(UsageRing ring, UsageWindow window)
        {
            bool valid = window != null && window.ResetsAt > now;
            ring.Set(valid ? window.Percent : 0, valid ? window.ResetsAt : default, valid);
            ring.ToolTip = valid ? $"已用 {window.Percent}% · {window.ResetsAt:MM-dd HH:mm} 重置" : "暂无有效记录";
        }
        // 按实际返回的窗口布局，避免仅有周额度时保留空的 5h 环。
        _codexShort.Visibility = data?.Short != null ? Visibility.Visible : Visibility.Collapsed;
        _codexWeek.Visibility = data?.Week != null || data?.Short == null ? Visibility.Visible : Visibility.Collapsed;
        _codexView.Columns = data?.Short != null && data.Week != null ? 2 : 1;
        UpdateUsageLayout();
        Apply(_codexShort, data?.Short);
        Apply(_codexWeek, data?.Week);
        _usageHint.Text = data == null ? "暂无记录" : data.At.ToString(data.At.Date == now.Date ? "HH:mm" : "MM-dd HH:mm");
        _usageHint.ToolTip = data == null ? null : $"Codex 本地记录 · {data.At:yyyy-MM-dd HH:mm:ss}";
    }

    private void RefreshUsage()
	{
		if (!_cfg.Usage.Active("go") || _usageBusy)
		{
			return;
		}
		_usageBusy = true;
		string key = _cfg.Usage.OpenCodeKey;
		Task.Run(() => OpenCodeUsage.FetchAsync(key)).ContinueWith(delegate(Task<OpenCodeUsage.Snapshot> t)
		{
			if (t.Status == TaskStatus.RanToCompletion)
			{
				OpenCodeUsage.Snapshot snap = t.Result;
				base.Dispatcher.BeginInvoke((Action)delegate
				{
					_usageBusy = false;
					if (_renderingPaused) return;
					if (snap.Error != null)
					{
						OpenCodeUsage.Snapshot snapshot = _lastUsage ?? OpenCodeUsage.LoadCache();
						if (snapshot != null)
						{
							ApplyUsage(snapshot, stale: true);
							if (_mode == "go")
							{
								_usageHint.Text = snapshot.FetchedAt.ToString("HH:mm") + " · 缓存";
								_usageHint.ToolTip = "这一轮没取到（" + snap.Error + "），显示的是上次成功的数据；点环重试";
							}
						}
						else
						{
							_ring5h.Set(0, default(DateTime), hasData: false);
							_ringWeek.Set(0, default(DateTime), hasData: false);
							_ringMonth.Set(0, default(DateTime), hasData: false);
							if (_mode == "go")
							{
								_usageHint.Text = "取额度失败（点环重试）";
								_usageHint.ToolTip = snap.Error;
							}
						}
						Log.Write("usage: " + snap.Error);
					}
					else
					{
						ApplyUsage(snap, stale: false);
						OpenCodeUsage.SaveCache(snap);
						Log.Write($"usage: 5h={snap.Rolling.Percent}% 周={snap.Weekly.Percent}% 月={snap.Monthly.Percent}%");
					}
				});
			}
		});
	}

	private void ApplyUsage(OpenCodeUsage.Snapshot snap, bool stale)
	{
		_lastUsage = snap;
		_ring5h.Set(snap.Rolling.Percent, snap.Rolling.ResetsAt, hasData: true, snap.Rolling.Ok);
		_ringWeek.Set(snap.Weekly.Percent, snap.Weekly.ResetsAt, hasData: true, snap.Weekly.Ok);
		_ringMonth.Set(snap.Monthly.Percent, snap.Monthly.ResetsAt, hasData: true, snap.Monthly.Ok);
		if (!stale && _mode == "go")
		{
			_usageHint.Text = snap.FetchedAt.ToString("HH:mm");
			_usageHint.ToolTip = "OpenCode Go 订阅额度，点环重新拉取";
		}
	}

	/// <summary>按当前配置重建盘符行（盘符热更改用）。</summary>
	private void RebuildDriveRows()
	{
		if (_metricHost == null)
		{
			return;
		}

		foreach (string key in _metricRows.Keys.Where(k => k.StartsWith("drive:", StringComparison.OrdinalIgnoreCase)).ToList())
		{
			if (_metricRows.TryGetValue(key, out MetricRow row))
			{
				_metricHost.Children.Remove(row);
				_metricRows.Remove(key);
			}
		}

		foreach (string drive in _cfg.Drives)
		{
			AddMetric(_metricHost, drive, "drive:" + drive, Theme.Drive);
		}
	}
	private void AddMetric(Panel host, string label, string key, Brush accent)
	{
		MetricRow metricRow = new MetricRow(label, accent);
		_metricRows[key] = metricRow;
		host.Children.Add(metricRow);
	}

	private static Ellipse MakeDot()
	{
		return new Ellipse
		{
			Width = 6.0,
			Height = 6.0,
			Fill = Theme.DotOff,
			VerticalAlignment = VerticalAlignment.Center
		};
	}

	private void OnLoaded(object sender, RoutedEventArgs e)
	{
		nint handle = new WindowInteropHelper(this).Handle;
		HwndSource.FromHwnd(handle)?.AddHook(WndProc);
		_layer = new DesktopLayer(this, _cfg.DesktopLayer, _cfg.NoActivate);
		_layer.PausedChanged += OnLayerPausedChanged;
		_layer.Attach();
		SyncWidthAndPlace();
		SystemParameters.StaticPropertyChanged += OnSystemParamsChanged;
		Native.DragAcceptFiles(handle, accept: true);
		_dropTarget = new FileDropTarget(delegate(string[] paths, Point screenPx)
		{
			_appPanel?.AcceptFiles(paths, screenPx);
		}, delegate(bool hovering)
		{
			if (hovering)
			{
				_hint.Text = "松手放到常用";
			}
		});
		OleDrop.Install(handle, _dropTarget);
		ApplyBlur(_cfg);
		_tray = new Tray(handle, this);
		base.AllowDrop = true;
		base.DragEnter += delegate(object _, DragEventArgs e2)
		{
			Log.Write($"drop: 窗口 DragEnter，FileDrop={e2.Data.GetDataPresent(DataFormats.FileDrop)}");
		};
		base.DragOver += delegate(object _, DragEventArgs e2)
		{
			if (e2.Data.GetDataPresent(DataFormats.FileDrop))
			{
				e2.Effects = DragDropEffects.Copy;
				e2.Handled = true;
			}
		};
		base.Drop += delegate(object _, DragEventArgs e2)
		{
			if (e2.Data.GetData(DataFormats.FileDrop) is string[] array && array.Length != 0)
			{
				_appPanel?.AcceptFiles(array, PointToScreen(e2.GetPosition(this)));
			}
			e2.Handled = true;
		};
		_metrics = new MetricsEngine(_cfg.RefreshMs, _cfg.Drives);
		_metrics.Suspended = delegate
		{
			return _renderingPaused;
		};
		_metrics.Sampled += OnSample;
		_clockTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_clockTimer.Tick += delegate
		{
			if (_renderingPaused) return;
			UpdateClockText();
		_clock.Visibility = (_cfg.ShowClock ? Visibility.Visible : Visibility.Collapsed);
		};
		_clockTimer.Start();
		ReloadStartup();
		CheckWriteAccess();
		_startupTimer = new DispatcherTimer
		{
			// 扫描已挪到后台线程，间隔可以放宽：启动项不会自己变，真正变了也只在下次扫描时重建
			Interval = TimeSpan.FromSeconds(60.0)
		};
		_startupTimer.Tick += delegate
		{
			if (_renderingPaused) return;
			ReloadStartup();
		};
		_startupTimer.Start();
		_botTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(5.0)
		};
		_botTimer.Tick += delegate
		{
			if (_renderingPaused) return;
			ScheduleProbe(0);
		};
		_botTimer.Start();
		ScheduleProbe(300);
		StartUpdateTimer();
	}

	/// <summary>启动后延迟查一次，之后按配置间隔查。</summary>
	private void StartUpdateTimer()
	{
		if (_cfg.Update == null || !_cfg.Update.Enabled) return;
		// Loaded 可能被触发多次（贴桌面层会重新 Show），这里必须幂等
		if (_updateTimer != null || _updateFirst != null) return;

		int hours = Math.Clamp(_cfg.Update.CheckHours, 1, 24 * 7);
		_updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(hours) };
		_updateTimer.Tick += delegate
		{
			if (!_renderingPaused) _ = CheckUpdateAsync(false);
		};
		_updateTimer.Start();

		// 启动 12 秒后再查，别和指标 / 额度抢启动那一下
		_updateFirst = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12.0) };
		_updateFirst.Tick += delegate
		{
			_updateFirst.Stop();
			if (_renderingPaused) return;
			_ = CheckUpdateAsync(false);
		};
		_updateFirst.Start();
	}

	private void StopUpdateTimers()
	{
		_updateFirst?.Stop();
		_updateTimer?.Stop();
		_updateFirst = null;
		_updateTimer = null;
	}

	private void RestartUpdateTimers()
	{
		StopUpdateTimers();
		StartUpdateTimer();
	}

	internal bool HasUpdate => _updateInfo != null && _updateInfo.HasUpdate;

	internal string LatestVersion => _updateInfo?.Latest ?? "";

	internal string UpdateStatusText
	{
		get
		{
			if (_updateInfo == null) return "未检测";
			if (!_updateInfo.Ok) return "检测失败：" + _updateInfo.Error;
			return _updateInfo.HasUpdate
				? $"可更新至 {_updateInfo.Latest}"
				: "已是最新版本";
		}
	}

	/// <summary>手动检查：有新版就弹一次确认，可以跳下载页。</summary>
	internal async Task CheckUpdateNow()
	{
		UpdateInfo info = await CheckUpdateAsync(true);
		if (info == null || !info.Ok || !info.HasUpdate) return;
		OfferUpdate(info);
	}

	private async Task<UpdateInfo> CheckUpdateAsync(bool interactive)
	{
		if (_updateBusy) return _updateInfo;
		_updateBusy = true;
		try
		{
			return await CheckUpdateCoreAsync(interactive);
		}
		finally
		{
			_updateBusy = false;
		}
	}

	private async Task<UpdateInfo> CheckUpdateCoreAsync(bool interactive)
	{
		UpdateInfo info;
		try
		{
			info = await UpdateChecker.CheckAsync();
		}
		catch (Exception ex)
		{
			Log.Ex(ex);
			return null;
		}

		if (_renderingPaused) return info;
		_updateInfo = info;
		if (_gearDot != null)
		{
			_gearDot.Visibility = info.Ok && info.HasUpdate ? Visibility.Visible : Visibility.Collapsed;
		}
		if (info.Ok)
		{
			Log.Write($"update: 当前 {info.Current}，最新 {info.Latest}，有新版本={info.HasUpdate}");
		}
		if (info.Ok && info.HasUpdate)
		{
			_hint.Text = "新版 " + info.Latest;
		}
		else if (interactive)
		{
			_hint.Text = info.Ok ? "已是最新 " + info.Current : "检查更新失败";
		}
		return info;
	}

	/// <summary>设置页点了「去下载」：用最近一次检测结果弹确认。</summary>
	internal void OfferUpdateForLatest() => OfferUpdate(_updateInfo);

	/// <summary>问一句要不要打开下载页（界面里只在手动检查时用）。</summary>
	internal void OfferUpdate(UpdateInfo info)
	{
		if (info == null || !info.HasUpdate) return;
		string message = $"当前 {info.Current}，最新 {info.Latest}";
		if (!string.IsNullOrWhiteSpace(info.Notes)) message += "\n\n" + info.Notes;
		var dialog = new ConfirmDialog("发现新版本", message, "去下载");
		if (dialog.ShowDialog() == true)
		{
			try
			{
				Process.Start(new ProcessStartInfo(info.ReleaseUrl) { UseShellExecute = true });
			}
			catch (Exception ex)
			{
				Log.Ex(ex);
			}
		}
	}

	internal void ApplyResponsiveLayout()
	{
		double height = SystemParameters.WorkArea.Height;
		int rows = ((height >= 1150.0) ? 8 : ((height >= 880.0) ? 7 : ((height >= 800.0) ? 6 : ((height >= 720.0) ? 5 : 4))));
		if (_startupScroll != null)
		{
			_startupScroll.MaxHeight = rows * StartupRow.RowHeight;
		}
		Log.Write($"layout: 工作区高 {height:0} DIP → 开机启动 {rows} 行");
		base.Dispatcher.BeginInvoke((Action)delegate
		{
			FitToHeight(rows);
		}, DispatcherPriority.Loaded);
	}

	private void FitToHeight(int rows)
	{
		try
		{
			if (_rootUi == null || base.ActualHeight <= 0.0)
			{
				return;
			}
			UpdateLayout();
			int num = 0;
			while (_rootUi.DesiredSize.Height > base.ActualHeight - 10.0 && rows > 3 && num++ < 8)
			{
				rows--;
				if (_startupScroll != null)
				{
					_startupScroll.MaxHeight = rows * StartupRow.RowHeight;
				}
				UpdateLayout();
			}
			double height = _rootUi.DesiredSize.Height;
			double num2 = Math.Max(100.0, base.ActualHeight - 10.0);
			double num3 = ((height > num2 && height > 0.0) ? Math.Max(0.75, num2 / height) : 1.0);
			if (!(_rootUi.LayoutTransform is ScaleTransform scaleTransform) || !(Math.Abs(scaleTransform.ScaleY - num3) < 0.01))
			{
				if (num3 >= 0.999)
				{
					_rootUi.LayoutTransform = Transform.Identity;
					Log.Write($"layout: 内容 {height:0} DIP / 可用 {base.ActualHeight:0} DIP，无需缩放");
				}
				else
				{
					ScaleTransform layoutTransform = new ScaleTransform(num3, num3);
					_rootUi.LayoutTransform = layoutTransform;
					Log.Write($"layout: 内容 {height:0} DIP > 可用 {base.ActualHeight:0} DIP，整体缩到 {num3:P0}");
				}
			}
		}
		catch (Exception ex)
		{
			Log.Ex(ex);
		}
	}

	private void CheckWriteAccess()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
			if (registryKey == null)
			{
				throw new UnauthorizedAccessException("Run 键打不开可写");
			}
		}
		catch (Exception ex)
		{
			Log.Write("自检: 注册表不可写 :: " + ex.Message);
			_hint.Text = "权限受限：托盘退出后双击桌面快捷方式重启面板";
		}
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		switch (msg)
		{
		case 5121:
			_tray?.OnMessage(((IntPtr)lParam).ToInt32());
			handled = true;
			break;
		case 126:
		case 736:
			base.Dispatcher.BeginInvoke((Action)delegate
			{
				try
				{
					SyncWidthAndPlace();
				}
				catch (Exception ex)
				{
					Log.Ex(ex);
				}
			});
			break;
		case 563:
			HandleDropFiles(wParam);
			handled = true;
			break;
		}
		return IntPtr.Zero;
	}

	private void HandleDropFiles(nint hDrop)
	{
		try
		{
			uint num = Native.DragQueryFileW(hDrop, uint.MaxValue, null, 0u);
			List<string> list = new List<string>();
			for (uint num2 = 0u; num2 < num; num2++)
			{
				StringBuilder stringBuilder = new StringBuilder(1024);
				if (Native.DragQueryFileW(hDrop, num2, stringBuilder, (uint)stringBuilder.Capacity) != 0)
				{
					list.Add(stringBuilder.ToString());
				}
			}
			double num3 = VisualTreeHelper.GetDpi(this).DpiScaleX;
			if (num3 <= 0.0)
			{
				num3 = 1.0;
			}
			Point screenPoint = new Point(0.0, 0.0);
			if (Native.DragQueryPoint(hDrop, out var point))
			{
				screenPoint = PointToScreen(new Point((double)point.X / num3, (double)point.Y / num3));
			}
			Native.DragFinish(hDrop);
			Log.Write($"drop: WM_DROPFILES 收到 {list.Count} 项");
			if (list.Count > 0)
			{
				_appPanel?.AcceptFiles(list.ToArray(), screenPoint);
			}
		}
		catch (Exception ex)
		{
			Log.Ex(ex);
		}
	}

	private void OnSystemParamsChanged(object sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName != "WorkArea")
		{
			return;
		}
		base.Dispatcher.BeginInvoke((Action)delegate
		{
			try
			{
				SyncWidthAndPlace();
			}
			catch (Exception ex)
			{
				Log.Ex(ex);
			}
		});
	}

	private void OnClosed(object sender, EventArgs e)
	{
		SystemParameters.StaticPropertyChanged -= OnSystemParamsChanged;
		_clockTimer?.Stop();
		_botTimer?.Stop();
		_startupTimer?.Stop();
		_usageTimer?.Stop();
		StopCustom();
		StopAntigravity();
		StopUpdateTimers();
		_metrics?.Dispose();
		_layer?.Dispose();
		_tray?.Dispose();
		Application.Current?.Shutdown();
	}

	/// <summary>
	/// DesktopLayer 每 500ms 检测一次：被别的窗口完全遮挡 / 隐藏 / 最小化时进入暂停态。
	/// 暂停期间不刷新任何 UI、不推进弹簧动画、不采样、不发网络请求；重新可见时立刻补一轮。
	/// 只保留 DesktopLayer 自己的 500ms 可见性探测。
	/// </summary>
	private void OnLayerPausedChanged(bool paused)
	{
		if (_renderingPaused == paused) return;
		_renderingPaused = paused;
		Log.Write(paused
			? "visibility: 被完全遮挡 / 隐藏 → 暂停渲染、动画与采集"
			: "visibility: 重新可见 → 恢复渲染、动画与采集");

		if (paused)
		{
			foreach (var row in _metricRows.Values) row.SuspendMotion();
			return;
		}

		foreach (var row in _metricRows.Values) row.ResumeMotion();
		UpdateClockText();
		ReloadStartup();
		ScheduleProbe(0);
		if (_cfg.Usage != null && _cfg.Usage.HasSources)
		{
			RefreshUsage();
			RefreshBalance();
			RefreshQianfan();
			RefreshCodex();
			RefreshAntigravity(force: false);
            RefreshCustom();
            ApplyQianfanBar(_lastQianfan);
            _agView?.RedrawTimeBars();
		}
		if ((_cfg.Update == null || _cfg.Update.Enabled) && _updateTimer != null)
		{
			_ = CheckUpdateAsync(false);
		}
	}

	private void OnSample(Sample s)
	{
		base.Dispatcher.BeginInvoke((Action)delegate
		{
			// 被全屏窗口盖住 / 隐藏时直接丢弃采样（暂停期间不产生任何 UI 更新）
			if (_renderingPaused) return;
			if (_metricRows.TryGetValue("cpu", out var value))
			{
				value.Set(s.Cpu, (s.Cpu >= 85.0) ? Theme.Warn : Theme.Text);
			}
			if (_metricRows.TryGetValue("gpu", out var value2))
			{
				value2.Set(s.Gpu, (s.Gpu >= 85.0) ? Theme.Warn : Theme.Text);
			}
			if (_metricRows.TryGetValue("mem", out var value3))
			{
				value3.Capacity("内存", s.MemUsedGb, s.MemTotalGb);
				value3.Set(s.MemPercent, (s.MemPercent >= 88.0) ? Theme.Warn : Theme.Text);
			}
			UpdateTempRows(s);
			foreach (DriveSample drife in s.Drives)
			{
				if (_metricRows.TryGetValue("drive:" + drife.Name, out var value4))
				{
					value4.Set(drife.Percent);
					value4.Capacity(drife.Name + "(" + FormatSize(drife.TotalGb) + ")", drife.TotalGb - drife.FreeGb, drife.TotalGb);
				}
			}
		});
	}

	private void UpdateTempRows(Sample s)
	{
		if (_metricRows.TryGetValue("cpu", out var value))
		{
			MetricRow metricRow = value;
			double? cpuTemp = s.CpuTemp;
			object text;
			if (cpuTemp.HasValue)
			{
				double valueOrDefault = cpuTemp.GetValueOrDefault();
				text = $"{valueOrDefault:0}℃";
			}
			else
			{
				text = "";
			}
			cpuTemp = s.CpuTemp;
			Brush color;
			if (cpuTemp.HasValue)
			{
				double valueOrDefault2 = cpuTemp.GetValueOrDefault();
				color = TemperatureBrush(valueOrDefault2);
			}
			else
			{
				color = Theme.Faint;
			}
			metricRow.SetMeta((string)text, color);
		}
		if (_metricRows.TryGetValue("gpu", out var value2))
		{
			double? cpuTemp = s.GpuTemp;
			object obj;
			if (cpuTemp.HasValue)
			{
				double valueOrDefault3 = cpuTemp.GetValueOrDefault();
				obj = $"{valueOrDefault3:0}℃";
			}
			else
			{
				obj = "";
			}
			string text2 = (string)obj;
			cpuTemp = s.GpuPower;
			if (cpuTemp.HasValue)
			{
				double valueOrDefault4 = cpuTemp.GetValueOrDefault();
				text2 = ((text2.Length > 0) ? (text2 + " · ") : "") + $"{valueOrDefault4:0}W";
			}
			MetricRow metricRow2 = value2;
			string text3 = text2;
			cpuTemp = s.GpuTemp;
			Brush color2;
			if (cpuTemp.HasValue)
			{
				double valueOrDefault5 = cpuTemp.GetValueOrDefault();
				color2 = TemperatureBrush(valueOrDefault5);
			}
			else
			{
				color2 = Theme.Faint;
			}
			metricRow2.SetMeta(text3, color2);
		}
	}

	private static Brush TemperatureBrush(double celsius)
	{
		if (!(celsius >= 85.0))
		{
			if (!(celsius >= 75.0))
			{
				return Theme.Text;
			}
			return Theme.Warn;
		}
		return Theme.Danger;
	}

	private void ScheduleProbe(int delayMs)
	{
		if (_cfg.Services.Count == 0)
		{
			if (_servicesDot != null)
			{
				_servicesDot.Fill = Theme.DotOff;
			}
			return;
		}
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(Math.Max(1, delayMs))
		};
		timer.Tick += delegate
		{
			timer.Stop();
			if (_renderingPaused) return;
			List<ServiceItem> items = _cfg.Services.ToList();
			Task.Run(() => ServiceRunner.Probe(items)).ContinueWith(delegate(Task<bool[]> task)
			{
				if (task.Status == TaskStatus.RanToCompletion)
				{
					bool[] states = task.Result;
					base.Dispatcher.BeginInvoke((Action)delegate
					{
						ApplyServices(states);
					});
				}
			});
		};
		timer.Start();
	}

	/// <summary>按探测结果刷每一行服务的开关点。</summary>
	private void ApplyServices(bool[] states)
	{
		if (_renderingPaused) return;
		int running = 0;
		for (int i = 0; i < _serviceRows.Count; i++)
		{
			bool on = i < states.Length && states[i];
			if (on)
			{
				running++;
			}
			_serviceRows[i].SetOn(on);
		}
		_serviceRunning = running;
		_wiredRow?.SetOn(_wiredBlocked);
		UpdateServiceDot();
	}

	private void UpdateServiceDot()
	{
		if (_servicesDot != null)
		{
			_servicesDot.Fill = (_serviceRunning > 0 || _wiredBlocked) ? Theme.Accent : Theme.DotOff;
		}
	}

	/// <summary>内置「屏蔽网线」开关：Block 禁用有线网卡，Unblock 恢复；首次由 UAC 授权一次。</summary>
	private async void RequestWiredGuard(bool block)
	{
		if (_wiredBusy) return;
		if (_wiredBlocked == block)
		{
			_hint.Text = block ? "网线已屏蔽；点 ■ 恢复网线" : "网线当前未被屏蔽";
			return;
		}

		_wiredBusy = true;
		_hint.Text = block ? "等待管理员授权，正在屏蔽网线…" : "等待管理员授权，正在恢复网线…";
		try
		{
			var result = await WiredGuard.SetBlockedAsync(block);
			if (result.Ok)
			{
				_wiredBlocked = block;
				_wiredRow?.SetOn(_wiredBlocked);
				UpdateServiceDot();
			}
			_hint.Text = result.Message;
		}
		catch (Exception ex)
		{
			Log.Ex(ex);
			_hint.Text = "网线开关出错，请看日志";
			Log.Write("wired-guard: unexpected error");
		}
		finally
		{
			_wiredBusy = false;
		}
	}

	// ------------------------------------------------------------ 服务条目的增删改

	/// <summary>按当前配置重建服务行（新增/编辑/删除之后调用）。</summary>
	private void RebuildServiceRows()
	{
		if (_servicesSection == null)
		{
			return;
		}
		_servicesSection.Children.Clear();
		_serviceRows.Clear();

		_wiredRow = new ServiceRow("屏蔽网线", hasExtra: false, confirmStop: false)
		{
			Background = Brushes.Transparent,
			ToolTip = "禁用物理有线网卡，让流量改走 WiFi。首次操作会弹管理员授权；点 ■ 立即恢复网线（再确认 UAC）。",
		};
		_wiredRow.SetOn(_wiredBlocked);
		_wiredRow.StartClicked += delegate { RequestWiredGuard(true); };
		_wiredRow.StopClicked += delegate { RequestWiredGuard(false); };
		_servicesSection.Children.Add(_wiredRow);

		for (int i = 0; i < _cfg.Services.Count; i++)
		{
			int index = i;
			ServiceItem item = _cfg.Services[i];
			ServiceRow row = new ServiceRow(item.Name, hasExtra: false)
			{
				Background = Brushes.Transparent
			};
			row.StartClicked += delegate
			{
				ServiceRunner.Start(item);
				_hint.Text = "正在启动：" + item.Name;
				ScheduleProbe(1500);
			};
			row.StopClicked += delegate
			{
				ServiceRunner.Stop(item);
				_hint.Text = "已停止：" + item.Name;
				ScheduleProbe(800);
			};
			row.MouseRightButtonUp += delegate
			{
				ShowServiceMenu(index, row);
			};
			_serviceRows.Add(row);
			_servicesSection.Children.Add(row);
		}

		if (_cfg.Services.Count == 0)
		{
			_servicesSection.Children.Add(new TextBlock
			{
				Text = "还没有自定义服务。点右上角「+ 新增」添加一条；「屏蔽网线」是内置开关，不用配置。",
				FontFamily = Theme.Ui,
				FontSize = 9.5,
				Foreground = Theme.Faint,
				Margin = new Thickness(14.0, 2.0, 0.0, 0.0),
				TextWrapping = TextWrapping.Wrap
			});
		}

		ScheduleProbe(0);
	}

	private void AddServiceClicked()
	{
		ServiceEditor editor = new ServiceEditor(new ServiceItem());
		if (editor.ShowDialog() != true)
		{
			return;
		}
		_cfg.Services.Add(editor.Result);
		bool saved = _cfg.Save();
		RebuildServiceRows();
		_hint.Text = saved ? "已添加服务：" + editor.Result.Name : "已添加服务，但保存失败：" + _cfg.LastSaveError;
	}

	private void ShowServiceMenu(int index, ServiceRow row)
	{
		if (index < 0 || index >= _cfg.Services.Count)
		{
			return;
		}
		new MiniMenu().Add("编辑…", delegate
		{
			EditService(index);
		}).AddSeparator().Add("删除", delegate
		{
			DeleteService(index);
		}).Show(row);
	}

	private void EditService(int index)
	{
		if (index < 0 || index >= _cfg.Services.Count)
		{
			return;
		}
		ServiceEditor editor = new ServiceEditor(_cfg.Services[index]);
		if (editor.ShowDialog() != true)
		{
			return;
		}
		_cfg.Services[index] = editor.Result;
		bool saved = _cfg.Save();
		RebuildServiceRows();
		_hint.Text = saved ? "已保存服务：" + editor.Result.Name : "修改未写入配置：" + _cfg.LastSaveError;
	}

	private void DeleteService(int index)
	{
		if (index < 0 || index >= _cfg.Services.Count)
		{
			return;
		}
		ServiceItem item = _cfg.Services[index];
		ConfirmDialog dialog = new ConfirmDialog("删除服务", "把「" + item.Name + "」从服务列表移除？\n\n不会结束正在运行的进程。", "删除");
		if (dialog.ShowDialog() != true)
		{
			return;
		}
		_cfg.Services.RemoveAt(index);
		bool saved = _cfg.Save();
		RebuildServiceRows();
		_hint.Text = saved ? "已移除：" + item.Name : "已移除，但保存失败：" + _cfg.LastSaveError;
	}


	private void ReloadStartup()
	{
		// 扫描要遍历 110 个 AppModel family 的注册表（实测 100~200ms），不能放在 UI 线程上。
		// 以前是每 20 秒同步跑一次 —— 全屏看视频时就是一个很规律的周期性卡顿。
		if (_startupBusy) return;
		_startupBusy = true;

		Task.Run(delegate
		{
			List<StartupItem> list;
			try
			{
				list = StartupStore.Load();
			}
			catch
			{
				list = new List<StartupItem>();
			}
			base.Dispatcher.BeginInvoke((Action)delegate
			{
				_startupBusy = false;
				ApplyStartupList(list);
			});
		});
	}

	/// <summary>内容没变就一个控件都不碰，更不会把用户的滚动位置顶回顶部。</summary>
	private void ApplyStartupList(List<StartupItem> list)
	{
		var sig = new System.Text.StringBuilder();
		foreach (StartupItem it in list)
		{
			sig.Append(it.Name).Append('\u0001').Append(it.Source).Append('\u0001')
				.Append(it.Enabled ? '1' : '0').Append('\u0002');
		}
		string key = sig.ToString();
		if (key == _startupSig) return;
		_startupSig = key;

		double keepOffset = _startupScroll?.VerticalOffset ?? 0.0;

		_startupList.Children.Clear();
		foreach (StartupItem item in list)
		{
			StartupItem captured = item;
			StartupRow row = new StartupRow(item.Name, item.Source, item.Enabled, StartupNotes.Describe(item));
			row.Toggled += delegate(bool enabled)
			{
				string text = StartupStore.SetEnabled(captured, enabled);
				if (text != null)
				{
					_hint.Text = "写入失败：" + text;
					Log.Write("startup: 切换失败 " + captured.Name + " :: " + text);
					// 行视觉已经先翻了，但磁盘/注册表还是旧状态。强制下次扫描重建，别让开关停在错误位置。
					_startupSig = "";
					ReloadStartup();
				}
				else
				{
					captured.Enabled = enabled;
					_hint.Text = captured.Name + " 已" + (enabled ? "启用" : "禁用");
				}
			};
			_startupList.Children.Add(row);
			row.MouseRightButtonUp += delegate(object _, MouseButtonEventArgs e)
			{
				e.Handled = true;
				ShowStartupItemMenu(row, captured);
			};
		}
		if (list.Count == 0)
		{
			_startupList.Children.Add(new TextBlock
			{
				Text = "没有启动项",
				FontFamily = Theme.Ui,
				FontSize = 11.0,
				Foreground = Theme.Faint
			});
		}

		if (keepOffset > 0.5)
		{
			_startupScroll?.ScrollToVerticalOffset(keepOffset);
		}
	}

	private void ShowStartupAddMenu(UIElement anchor)
	{
		new MiniMenu().Add("注册表 Run（推荐）", AddStartupToRun).Add("启动文件夹", AddStartupToFolder).AddSeparator()
			.Add("打开启动文件夹", delegate
			{
				try
				{
					Process.Start("explorer.exe", Environment.GetFolderPath(Environment.SpecialFolder.Startup));
				}
				catch (Exception ex)
				{
					Log.Ex(ex);
				}
			})
			.Show(anchor, PlacementMode.Bottom);
	}

	private void AddStartupToRun()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "选要开机启动的程序",
			Filter = "程序与快捷方式|*.exe;*.lnk;*.bat;*.cmd;*.url|所有文件|*.*",
			CheckFileExists = true
		};
		if (openFileDialog.ShowDialog() == true)
		{
			AppEditor appEditor = new AppEditor(new AppItem
			{
				Name = System.IO.Path.GetFileNameWithoutExtension(openFileDialog.FileName),
				Target = openFileDialog.FileName
			});
			if (appEditor.ShowDialog() == true)
			{
				string text = StartupStore.AddRun(appEditor.Result.Name, appEditor.Result.Target, appEditor.Result.Args);
				_hint.Text = ((text == null) ? ("已新增启动项 " + appEditor.Result.Name) : ("新增失败：" + text));
				ReloadStartup();
			}
		}
	}

	private void AddStartupToFolder()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "选要开机启动的程序",
			Filter = "程序与快捷方式|*.exe;*.lnk;*.bat;*.cmd;*.url|所有文件|*.*",
			CheckFileExists = true
		};
		if (openFileDialog.ShowDialog() == true)
		{
			AppEditor appEditor = new AppEditor(new AppItem
			{
				Name = System.IO.Path.GetFileNameWithoutExtension(openFileDialog.FileName),
				Target = openFileDialog.FileName
			});
			if (appEditor.ShowDialog() == true)
			{
				string text = StartupStore.AddLink(appEditor.Result.Target, appEditor.Result.Name, appEditor.Result.Args);
				_hint.Text = ((text == null) ? ("已放进启动文件夹：" + appEditor.Result.Name) : ("新增失败：" + text));
				ReloadStartup();
			}
		}
	}

	private void ShowStartupItemMenu(StartupRow row, StartupItem item)
	{
		bool next = !row.Enabled;
		new MiniMenu().Add(row.Enabled ? "禁用" : "启用", delegate
		{
			string text = StartupStore.SetEnabled(item, next);
			if (text != null)
			{
				_hint.Text = "写入失败：" + text;
			}
			ReloadStartup();
		}).AddSeparator().Add("移除…", delegate
		{
			if (new ConfirmDialog("移除启动项", "把「" + item.Name + "」从开机启动里移除？\n\n" + item.Command, "移除").ShowDialog() == true)
			{
				string text = StartupStore.Remove(item);
				_hint.Text = ((text == null) ? ("已移除 " + item.Name) : ("移除失败：" + text));
				ReloadStartup();
			}
		})
			.Show(row);
	}

	private void Launch(AppItem item)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(item.Target) || !File.Exists(item.Target))
			{
				_hint.Text = "未找到：" + item.Name;
				return;
			}
			Process.Start(new ProcessStartInfo(item.Target, item.Args)
			{
				UseShellExecute = true,
				WorkingDirectory = (System.IO.Path.GetDirectoryName(item.Target) ?? "")
			});
		}
		catch (Exception ex)
		{
			_hint.Text = "启动失败：" + ex.Message;
		}
	}

	private static void OpenUrl(string url)
	{
		try
		{
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			});
		}
		catch
		{
		}
	}

	private static string FormatSize(double gb)
	{
		CultureInfo invariantCulture = CultureInfo.InvariantCulture;
		if (!(gb >= 1024.0))
		{
			return Math.Round(gb).ToString("0", invariantCulture) + "G";
		}
		return (gb / 1024.0).ToString("0.#", invariantCulture) + "T";
	}

	internal void Quit()
	{
		Close();
	}

	/// <summary>托盘「重新载入配置」：把 config.json 的改动应用回来，不重启进程。</summary>
	internal int PanelWidth => _cfg.Width;

	/// <summary>打开可视化设置窗口。</summary>
	internal void OpenSettings()
	{
		var window = new SettingsWindow(this, _cfg);
		window.ShowDialog();
	}

	/// <summary>最近一次设置保存失败的原因；成功为空串。</summary>
	internal string LastSettingsError { get; private set; } = "";

    private void ApplyBlur(Config cfg)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var color = Theme.Surface.Color;
        bool enable = Theme.BlurEnabled(cfg) && color.A is > 0 and < 255;
        if (!enable && !_acrylicActive) return;
        int tint = (1 << 24) | (color.B << 16) | (color.G << 8) | color.R;
        try
        {
            bool applied = Acrylic.TryApply(handle, tint, enable);
            _acrylicActive = applied && enable;
        }
        catch (EntryPointNotFoundException) { _acrylicActive = false; }
    }

    internal void PreviewTransparency(Config draft)
    {
        int transparency = draft.Style().Transparency ?? Theme.DefaultTransparency(draft.Theme);
        var color = Theme.Surface.Color;
        color.A = (byte)Math.Round(255 * (100 - Math.Clamp(transparency, 0, 100)) / 100.0);
        Theme.Surface.Color = color;
        ApplyBlur(draft);
    }

    internal void PreviewAppearance(Config draft = null)
    {
        var selected = draft ?? _cfg;
        Theme.Apply(selected.Theme, selected.Style());
        ApplyBlur(selected);
        PreviewWidth(selected.Width);
        ApplyResponsiveLayout();
    }

    internal void PreviewWidth(int width, bool trace = false)
    {
        int requested = Math.Clamp(width, 220, 600);
        if (_layer == null) Width = requested;
        else _layer.Place(requested, trace);
    }

	/// <summary>把设置窗口里的草稿应用到运行中的面板。</summary>
	internal bool ApplySettings(Config draft, bool save = true)
	{
		string nextTheme = Theme.Normalize(draft.Theme);
		// 先尝试落盘：写不进去就不要假装保存成功，更不要把半套内存状态应用出去。
		if (save && !draft.Save())
		{
			LastSettingsError = draft.LastSaveError;
			_hint.Text = "保存失败：" + LastSettingsError;
			Log.Write("settings: 保存失败 :: " + LastSettingsError);
			return false;
		}
		LastSettingsError = "";

		bool drivesChanged = !(_cfg.Drives ?? new List<string>()).SequenceEqual(draft.Drives ?? new List<string>());
		bool refreshChanged = _cfg.RefreshMs != draft.RefreshMs;

		bool layerChanged = _cfg.DesktopLayer != draft.DesktopLayer;

		bool noActivateChanged = _cfg.NoActivate != draft.NoActivate;
		UpdateCfg nextUpdate = draft.Update ?? new UpdateCfg();
		UpdateCfg oldUpdate = _cfg.Update ?? new UpdateCfg();
		bool updateChanged = oldUpdate.Enabled != nextUpdate.Enabled || oldUpdate.CheckHours != nextUpdate.CheckHours;

		_cfg.Width = draft.Width;
		_cfg.RefreshMs = draft.RefreshMs;
		_cfg.Theme = nextTheme;
		_cfg.Skins = draft.Skins;
		_cfg.ShowClock = draft.ShowClock;
		_cfg.ClockSeconds = draft.ClockSeconds;
		_cfg.DesktopLayer = draft.DesktopLayer;
		_cfg.NoActivate = draft.NoActivate;
		_cfg.Drives = draft.Drives;
		_cfg.Launcher = draft.Launcher;
		_cfg.Services = draft.Services;
		_cfg.Usage = draft.Usage;
		_cfg.Update = nextUpdate;
        Theme.Apply(nextTheme, _cfg.Style());
        ApplyBlur(_cfg);

		// 盘符变了：先重建行，再按新盘重建引擎
		if (drivesChanged)
		{
			RebuildDriveRows();
		}

		// 采样参数或盘符变了就重建指标引擎：先建新的再丢旧的，避免中途失败留下已释放实例
		if (refreshChanged || drivesChanged)
		{
			try
			{
				var next = new MetricsEngine(_cfg.RefreshMs, _cfg.Drives);
				next.Sampled += OnSample;
				next.Suspended = delegate
				{
					return _renderingPaused;
				};
				var old = _metrics;
				_metrics = next;
				old?.Dispose();
			}
			catch (Exception ex) { Log.Ex(ex); }
		}

		// 额度区：显隐 + 定时器 + 默认视图
		_mode = _cfg.Usage.Resolve(_cfg.Usage.Mode);
		if (_usageSection != null)
			_usageSection.Visibility = (_cfg.Usage.HasSources ? Visibility.Visible : Visibility.Collapsed);
		if (_cfg.Usage.HasSources)
		{
			if (_usageTimer != null && !_usageTimer.IsEnabled) _usageTimer.Start();
			ShowUsageBody(false);
			RefreshUsage();
			RefreshBalance();
			RefreshQianfan();
		}
		else
		{
			_usageTimer?.Stop();
            StopCustom();
            StopAntigravity();
		}

		// 时钟
		if (_clock != null)
		{
			_clock.Visibility = (_cfg.ShowClock ? Visibility.Visible : Visibility.Collapsed);
			UpdateClockText();
		}

		RebuildServiceRows();
		ReloadStartup();
		if (updateChanged) RestartUpdateTimers();
		SyncWidthAndPlace();

		if (layerChanged || noActivateChanged)
			_hint.Text = "已保存；桌面层 / 不抢焦点需重启面板";
		else
			_hint.Text = "设置已保存";
		return true;
	}

    internal void SyncWidthAndPlace(bool reloadApps = true)
    {
        Height = Math.Max(400, SystemParameters.WorkArea.Height);
        PreviewWidth(_cfg.Width, trace: true);
		if (reloadApps) _appPanel?.Reload();
		ApplyResponsiveLayout();
	}
	internal void ReloadFromConfig()
	{
		try
		{
			Config fresh = Config.Load();
			ApplySettings(fresh, save: false);   // 复用同一套同步逻辑；Load 已经读过了，不必再写一次
			_hint.Text = "配置已重新载入";
		}
		catch (Exception ex)
		{
			Log.Ex(ex);
			_hint.Text = "配置载入失败，详情见日志";
		}
	}

	/// <summary>托盘里切换面板宽度（DIP）。</summary>
	internal void SetPanelWidth(int width)
	{
		if (width < 220 || width > 600)
		{
			return;
		}
		_cfg.Width = width;
		bool saved = _cfg.Save();
		SyncWidthAndPlace();
		_hint.Text = saved ? "面板宽度：" + width : "宽度已临时改变，但保存失败：" + _cfg.LastSaveError;
	}

	internal void ReloadStartupItems()
	{
		ReloadStartup();
	}
}
