using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DeskPanel.Metrics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DeskPanel.Ui;

/// <summary>
/// 可视化设置：左侧分区导航 + 右侧卡片式表单。
/// 改动先写进草稿 <see cref="_draft"/>，点「保存」才落盘并让主窗口重载。
/// </summary>
internal sealed partial class SettingsWindow : Window
{
    private readonly MainWindow _main;
    private Config _draft;
    private bool _saved;

    private readonly ContentControl _pageHost = new() { Margin = new Thickness(24, 12, 24, 4) };
    private readonly List<(string id, Border host, TextBlock label)> _nav = new();
    private readonly Dictionary<string, Func<FrameworkElement>> _pages = new();
    private string _pageId = "appearance";
    private TextBlock _footerHint;
    private readonly (bool, bool) _initialWindowOptions;

    private void UpdateRestartStatus()
    {
        if (_footerHint.ToolTip != null) return; // 保留保存失败信息
        _footerHint.Text = (_draft.DesktopLayer, _draft.NoActivate) == _initialWindowOptions
            ? "" : "重启面板后生效";
    }

    public SettingsWindow(MainWindow main, Config current)
    {
        _main = main;
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/DeskPanel;component/Ui/SettingsControls.xaml")
        });
        _draft = Clone(current);
        _initialWindowOptions = (current.DesktopLayer, current.NoActivate);
        _draft.Theme = Theme.Normalize(_draft.Theme);

        Title = "DeskPanel 设置";
        Width = 800;
        Height = Math.Min(676, Math.Max(540, SystemParameters.WorkArea.Height - 40));
        UseLayoutRounding = true;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Theme.Ui;

        _pages["appearance"] = BuildAppearance;
        _pages["monitor"] = BuildMonitor;
        _pages["launcher"] = BuildLauncher;
        _pages["services"] = BuildServices;
        _pages["usage"] = BuildUsage;
        _pages["about"] = BuildAbout;

        Content = BuildShell();
        ShowPage("appearance", animate: false);

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Closed += (_, _) =>
        {
            // 只是点卡片看了预览就取消/关窗：把实时换肤退回打开设置前的皮肤，不写配置。
            if (!_saved) _main.PreviewAppearance();
        };
    }

    private static Config Clone(Config cfg)
        => JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(cfg, Config.JsonOptions), Config.JsonOptions)
           ?? new Config();

    // ---------------------------------------------------------------- 外壳

    private FrameworkElement BuildShell()
    {
        var card = new Border
        {
            Background = Theme.DialogBg,
            BorderBrush = Theme.HairStrong,
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
        };
        card.WithRadius(CornerRole.Dialog);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });

        root.Children.Add(BuildTitleBar());

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(172) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        body.Children.Add(new Border
        {
            Background = Theme.SidebarBg,
            Child = BuildNav(),
        });

        var line = new Border { Background = Theme.Hair, Width = 1 };
        Grid.SetColumn(line, 1);
        body.Children.Add(line);

        var scroll = new ScrollViewer
        {
            Content = _pageHost,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Grid.SetColumn(scroll, 2);
        body.Children.Add(scroll);

        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var footer = BuildFooter();
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        var hair = new Border { Height = 1, Background = Theme.Hair, VerticalAlignment = VerticalAlignment.Top };
        Grid.SetRow(hair, 0);
        root.Children.Add(hair);

        var layers = new Grid();
        layers.Children.Add(new PaperTexture { Margin = new Thickness(1) });
        layers.Children.Add(root);
        card.Child = layers;
        return card;
    }

    private FrameworkElement BuildTitleBar()
    {
        var grid = new Grid { Background = Brushes.Transparent };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock
        {
            Text = "设置",
            FontFamily = Theme.Display,
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme.Text,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(20, 0, 0, 0),
        };
        grid.Children.Add(title);

        var close = new Border
        {
            Width = 30,
            Height = 30,
            Margin = new Thickness(0, 0, 16, 0),
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = "\u2715",
                FontFamily = Theme.Ui,
                FontSize = 12,
                Foreground = Theme.Dim,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        close.WithRadius(CornerRole.IconButton);
        close.MouseEnter += (_, _) => close.Background = Theme.Hover;
        close.MouseLeave += (_, _) => close.Background = Brushes.Transparent;
        // 先于标题栏的 DragMove 拦下按下事件：否则 DragMove 会抢走鼠标，
        // 叉号的 MouseLeftButtonUp 收不到，表现为关闭按钮点不动。
        close.MouseLeftButtonDown += (_, e) => e.Handled = true;
        close.MouseLeftButtonUp += (_, e) => { e.Handled = true; Close(); };
        Grid.SetColumn(close, 1);
        grid.Children.Add(close);

        grid.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        return grid;
    }

    private FrameworkElement BuildNav()
    {
        var panel = new StackPanel { Margin = new Thickness(12, 10, 12, 12) };

        AddNav(panel, "appearance", "外观");
        AddNav(panel, "monitor", "监控");
        AddNav(panel, "launcher", "常用");
        AddNav(panel, "services", "服务");
        AddNav(panel, "usage", "额度");
        AddNav(panel, "about", "关于");
        return panel;
    }

    private void AddNav(StackPanel host, string id, string text)
    {
        var label = new TextBlock
        {
            Text = text,
            FontFamily = Theme.Ui,
            FontSize = 12.5,
            Foreground = Theme.Dim,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
        };
        // 仅 Claude 使用线性分区图标，路径与文字共用同一个点击区域。
        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(id switch
            {
                "appearance" => "M2,4 H18 V16 H2 Z M7,4 V16",
                "monitor" => "M1,10 H5 L8,3 12,17 15,10 H19",
                "launcher" => "M3,3 H8 V8 H3 Z M12,3 H17 V8 H12 Z M3,12 H8 V17 H3 Z M12,12 H17 V17 H12 Z",
                "services" => "M2,4 H18 V9 H2 Z M2,11 H18 V16 H2 Z M5,6 V7 M5,13 V14",
                "usage" => "M3,17 V12 M9,17 V4 M15,17 V8 M1,18 H19",
                _ => "M10,2 A8,8 0 1 1 9.99,2 M10,9 V14 M10,6 V7"
            }),
            Stroke = Theme.Dim, StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round,
            Width = 20, Height = 20, Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var contents = new StackPanel { Orientation = Orientation.Horizontal };
        contents.Children.Add(icon);
        contents.Children.Add(label);
        contents.PaperLayout(_ =>
        {
            icon.Visibility = Theme.IsClaude ? Visibility.Visible : Visibility.Collapsed;
            label.FontSize = Theme.IsClaude ? 14 : 12.5;
        });
        var item = new Border
        {
            Height = 36,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 2, 0, 2),
            Child = contents,
        };
        item.WithRadius(CornerRole.Nav);
        item.MouseEnter += (_, _) =>
        {
            if (_pageId != id) item.Background = Theme.Hover;
        };
        item.MouseLeave += (_, _) =>
        {
            if (_pageId != id) item.Background = Brushes.Transparent;
        };
        item.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            ShowPage(id, animate: true);
        };

        host.Children.Add(item);
        _nav.Add((id, item, label));
    }

    private FrameworkElement BuildFooter()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _footerHint = new TextBlock
        {
            FontFamily = Theme.Ui,
            FontSize = 10.5,
            Foreground = Theme.Faint,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(20, 0, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        grid.Children.Add(_footerHint);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 24, 0),
        };
        var cancel = Kit.Button("取消", false, Close);
        cancel.Margin = new Thickness(0, 0, 12, 0);
        buttons.Children.Add(cancel);
        buttons.Children.Add(Kit.Button("保存", true, Save));
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);

        var host = new Grid();
        host.Children.Add(grid);
        var hair = new Border { Height = 1, Background = Theme.Hair, VerticalAlignment = VerticalAlignment.Top };
        host.Children.Add(hair);
        return host;
    }

    private void ShowPage(string id, bool animate)
    {
        _pageId = id;

        foreach (var (nid, host, label) in _nav)
        {
            bool on = nid == id;
            host.Background = on ? Theme.NavActiveBg : Brushes.Transparent;
            label.Foreground = on ? Theme.NavActiveFg : Theme.Dim;
            label.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }

        if (!_pages.TryGetValue(id, out var builder)) return;

        var page = builder();
        _pageHost.Content = page;
        if (animate) Widgets.SlideIn(page);
    }

    // ---------------------------------------------------------------- 外观

    private FrameworkElement BuildAppearance()
    {
        var skin = new Widgets.SkinPicker(_draft.Theme);
        var appearance = new Border { Child = BuildStyleCard() };
        void Preview()
        {
            _main.PreviewAppearance(_draft);
            appearance.Child = BuildStyleCard();
        }
        skin.Changed += v =>
        {
            _draft.Theme = v;
            Preview();
        };
        var reset = Kit.Button("恢复默认样式", false, () =>
        {
            _draft.Skins.Remove(_draft.Theme);
            Preview();
        });

        var clock = new Widgets.Switch(_draft.ShowClock);
        clock.Changed += v => _draft.ShowClock = v;

        var seconds = new Widgets.Switch(_draft.ClockSeconds > 0);
        seconds.Changed += v => _draft.ClockSeconds = v ? 1 : 0;

        var layer = new Widgets.Switch(_draft.DesktopLayer);
        layer.Changed += v => { _draft.DesktopLayer = v; UpdateRestartStatus(); };

        var noActivate = new Widgets.Switch(_draft.NoActivate);
        noActivate.Changed += v => { _draft.NoActivate = v; UpdateRestartStatus(); };


        skin.Margin = new Thickness(0, 0, 0, 16);

        return new StackPanel
        {
            Children =
            {
                SectionTitle("外观", reset),
                skin,
                appearance,
                Widgets.Card(
                    Widgets.Row("显示时钟", null, clock),
                    Widgets.Row("显示秒数", null, seconds, divider: false)),
                Widgets.Card(
                    Widgets.Row("贴桌面层", null, layer),
                    Widgets.Row("点击不抢焦点", null, noActivate, divider: false)),
            },
        };
    }

    // ---------------------------------------------------------------- 监控

    private FrameworkElement BuildMonitor()
    {
        var refresh = new Widgets.Stepper(_draft.RefreshMs, 500, 5000, 500, " ms");
        refresh.Changed += v => _draft.RefreshMs = v;

        var chips = new StackPanel { Orientation = Orientation.Horizontal };
        var fixedDrives = Config.DetectDrivesAll();

        foreach (var drive in fixedDrives)
        {
            var chip = new Widgets.Chip(drive, _draft.Drives.Contains(drive, StringComparer.OrdinalIgnoreCase));
            chip.Changed += _ =>
            {
                var selected = chips.Children.OfType<Widgets.Chip>().Where(c => c.IsOn).Select(c => c.Key).ToList();
                if (selected.Count == 0)
                {
                    // 不允许一块都不选：把刚点的这块勾回去，免得 UI 和配置不一致
                    chip.IsOn = true;
                    return;
                }
                _draft.Drives = selected;
            };
            chips.Children.Add(chip);
        }

        return new StackPanel
        {
            Children =
            {
                SectionTitle("监控"),
                Widgets.Card(
                    Widgets.Row("刷新间隔", null, refresh),
                    Widgets.Row("监控磁盘", null, chips, divider: false)),
            },
        };
    }

    // ---------------------------------------------------------------- 常用

    private FrameworkElement BuildLauncher()
    {
        var columns = new Widgets.Stepper(_draft.Launcher.Columns, 2, 8, 1);
        columns.Changed += v => _draft.Launcher.Columns = v;

        var rows = new Widgets.Stepper(_draft.Launcher.MaxRows, 1, 8, 1);
        rows.Changed += v => _draft.Launcher.MaxRows = v;

        var clear = Kit.Ghost("清空常用", () =>
        {
            if (_draft.Launcher.Apps.Count == 0) return;
            var dialog = new ConfirmDialog("清空常用", "确定清空常用区里的所有磁贴？", "清空");
            if (dialog.ShowDialog() != true) return;
            _draft.Launcher.Apps.Clear();
            ShowPage("launcher", animate: true);
        });

        return new StackPanel
        {
            Children =
            {
                SectionTitle("常用", clear),
                Widgets.Card(
                    Widgets.Row("列数", null, columns),
                    Widgets.Row("可见行数", null, rows, divider: false)),
            },
        };
    }

    // ---------------------------------------------------------------- 服务

    private FrameworkElement BuildServices()
    {
        var list = new StackPanel();

        if (_draft.Services.Count == 0)
        {
            list.Children.Add(new TextBlock { Text = "没有服务", Foreground = Theme.Dim, Margin = new Thickness(0, 12, 0, 12) });
        }

        for (int i = 0; i < _draft.Services.Count; i++)
        {
            int index = i;
            var item = _draft.Services[i];

            var name = new TextBlock
            {
                Text = item.Name,
                FontFamily = Theme.Ui,
                FontSize = 12.5,
                Foreground = Theme.Text,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var command = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(item.StartCommand) ? "未配置启动命令" : item.StartCommand,
                FontFamily = Theme.Mono,
                FontSize = 10,
                Foreground = Theme.Faint,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0),
            };
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(name);
            texts.Children.Add(command);

            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            var edit = Kit.Ghost("编辑", () =>
            {
                var editor = new ServiceEditor(_draft.Services[index]);
                if (editor.ShowDialog() != true) return;
                _draft.Services[index] = editor.Result;
                ShowPage("services", animate: false);
            });
            edit.Margin = new Thickness(0, 0, 4, 0);
            var remove = Kit.Ghost("删除", () =>
            {
                var confirm = new ConfirmDialog("删除服务", "把「" + item.Name + "」从服务列表移除？\n\n不会结束正在运行的进程。", "删除");
                if (confirm.ShowDialog() != true) return;
                _draft.Services.RemoveAt(index);
                ShowPage("services", animate: false);
            });
            actions.Children.Add(edit);
            actions.Children.Add(remove);

            var grid = new Grid { MinHeight = 56 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(texts);
            Grid.SetColumn(actions, 1);
            actions.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(actions);

            var host = new Grid();
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            host.Children.Add(grid);
            if (index < _draft.Services.Count - 1)
            {
                var hair = new Border { Height = 1, Background = Theme.Hair };
                Grid.SetRow(hair, 1);
                host.Children.Add(hair);
            }
            list.Children.Add(host);
        }

        var add = Kit.Button("新增服务", true, () =>
        {
            var editor = new ServiceEditor(new ServiceItem());
            if (editor.ShowDialog() != true) return;
            _draft.Services.Add(editor.Result);
            ShowPage("services", animate: false);
        });

        return new StackPanel
        {
            Children =
            {
                SectionTitle("服务", add),
                Widgets.Card(list),
            },
        };
    }

    // ---------------------------------------------------------------- 额度

    private FrameworkElement BuildUsage()
    {
        var enabled = new Widgets.Switch(_draft.Usage.Enabled);
        var usage = _draft.Usage;
        var modeHost = new Border();
        var modeRow = Widgets.Row("默认视图", "", modeHost, divider: false);
        ComboBox mode = null;
        var (openCodeHost, openCodeKey) = Kit.Secret(_draft.Usage.OpenCodeKey);
        var (deepSeekHost, deepSeekKey) = Kit.Secret(_draft.Usage.DeepSeekKey);

        // 千帆余量：点按钮 → 弹浏览器 → 登录后自动抓，不需要用户复制粘贴
        var qfStatus = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(_draft.Usage.QianfanCurl) ? "未配置" : "已配置",
            FontFamily = Theme.Ui,
            FontSize = 10.5,
            Foreground = Theme.Faint,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 300,
        };

        Border qfButton = null;
        qfButton = Kit.Button("登录并抓取", false, async () =>
        {
            qfButton.IsEnabled = false;
            qfStatus.Text = "正在打开浏览器…";
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(11));
                QianfanCapture.Result result = await Task.Run(() => QianfanCapture.CaptureAsync(
                    600,
                    message => Dispatcher.BeginInvoke(new Action(() => qfStatus.Text = message)),
                    cts.Token));

                if (result.Ok)
                {
                    _draft.Usage.QianfanCurl = result.Curl;
                    if (!usage.Visible("qianfan")) return;
                    _draft.Usage.Mode = "qianfan";
                    _draft.Usage.Enabled = true;
                    enabled.IsOn = true;
                    if (mode != null) mode.SelectedValue = "qianfan";
                    qfStatus.Text = "已获取 · " + result.Summary;
                }
                else
                {
                    qfStatus.Text = "抓取失败：" + result.Error;
                }
            }
            catch (Exception ex)
            {
                Log.Ex(ex);
                qfStatus.Text = "抓取失败：" + ex.Message;
            }
            finally
            {
                qfButton.IsEnabled = true;
            }
        });

        var qfHost = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        qfHost.Children.Add(qfButton);
        qfHost.Children.Add(qfStatus);
        qfStatus.Margin = new Thickness(10, 0, 0, 0);

        var agStatus = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(AntigravityUsage.ResolveCliPath()) ? "未检测到 agy" : "已就绪",
            FontFamily = Theme.Ui,
            FontSize = 10.5,
            Foreground = Theme.Faint,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 260,
        };
        Border agTest = null;
        agTest = Kit.Button("测试读取", false, async () =>
        {
            agTest.IsEnabled = false;
            agStatus.Text = "正在查询…";
            try
            {
                var snap = await Task.Run(() => AntigravityUsage.FetchAsync());
                if (snap.Ok)
                {
                    AntigravityUsage.SaveCache(snap);
                    agStatus.Text = "已用 " + string.Join("\n", snap.Groups.Select(g => g.Summary));
                }
                else
                {
                    agStatus.Text = snap.Error;
                }
            }
            catch (Exception ex)
            {
                agStatus.Text = ex.Message;
            }
            finally
            {
                agTest.IsEnabled = true;
            }
        });
        var agHost = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        agHost.Children.Add(agTest);
        agHost.Children.Add(agStatus);
        agStatus.Margin = new Thickness(10, 0, 0, 0);

        enabled.Changed += v => _draft.Usage.Enabled = v;

        openCodeKey.PasswordChanged += (_, _) => _draft.Usage.OpenCodeKey = openCodeKey.Password.Trim();
        deepSeekKey.PasswordChanged += (_, _) => _draft.Usage.DeepSeekKey = deepSeekKey.Password.Trim();

        var go = Widgets.Row("OpenCode Go 密钥", null, openCodeHost, divider: false);
        var ds = Widgets.Row("DeepSeek 密钥", null, deepSeekHost, divider: false);
        var qf = Widgets.Row("千帆余量", "", qfHost, divider: false);
        var ag = Widgets.Row("Antigravity CLI", null, agHost, divider: false);
        openCodeHost.ToolTip = "默认使用 OPENCODE_GO_API_KEY";
        deepSeekHost.ToolTip = "默认使用 DEEPSEEK_API_KEY";
        agHost.ToolTip = "自动调用本机 agy usage --json，无需配置密钥";
        var credentials = Widgets.Card(go, ds, qf, ag);
        var switches = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        void UpdateSources()
        {
            var options = usage.All.Where(x => usage.Visible(x.Id)).ToArray();
            usage.Mode = usage.Resolve(usage.Mode);
            modeRow.Visibility = options.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            mode = new ComboBox { Width = 220, DisplayMemberPath = "Name", SelectedValuePath = "Id",
                ItemsSource = options.Select(x => new { x.Id, x.Name }).ToList(), SelectedValue = usage.Mode,
                Padding = new Thickness(8, 5, 8, 5) };
            mode.SelectionChanged += (sender, _) =>
            {
                if (((ComboBox)sender).SelectedValue is string next) usage.Mode = next;
            };
            modeHost.Child = mode;
            go.Visibility = usage.Visible("go") ? Visibility.Visible : Visibility.Collapsed;
            ds.Visibility = usage.Visible("deepseek") ? Visibility.Visible : Visibility.Collapsed;
            qf.Visibility = usage.Visible("qianfan") ? Visibility.Visible : Visibility.Collapsed;
            ag.Visibility = usage.Visible("antigravity") ? Visibility.Visible : Visibility.Collapsed;
            credentials.Visibility = go.Visibility == Visibility.Visible || ds.Visibility == Visibility.Visible
                || qf.Visibility == Visibility.Visible || ag.Visibility == Visibility.Visible
                ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var (id, name) in UsageCfg.Sources)
        {
            var toggle = new Widgets.Switch(usage.Visible(id));
            toggle.Changed += on =>
            {
                if (id == "antigravity") usage.AntigravityEnabled = on;
                else if (on) usage.HiddenSources.Remove(id);
                else usage.HiddenSources.Add(id);
                UpdateSources();
            };
            var row = Widgets.Row(name, "", toggle, divider: false);
            row.Margin = switches.Children.Count % 2 == 0
                ? new Thickness(0, 0, 20, 0) : new Thickness(20, 0, 0, 0);
            switches.Children.Add(row);
        }
        void Edit(CustomSource source)
        {
            var editor = new SourceEditor(source) { Owner = this };
            if (editor.ShowDialog() != true) return;
            if (source == null)
            {
                usage.Custom.Add(editor.Result);
                usage.Mode = editor.Result.Id;
            }
            else usage.Custom[usage.Custom.IndexOf(source)] = editor.Result;
            ShowPage("usage", false);
        }

        var customRows = new StackPanel();
        foreach (var source in usage.Custom)
        {
            var toggle = new Widgets.Switch(usage.Visible(source.Id));
            toggle.Changed += on =>
            {
                if (on) usage.HiddenSources.Remove(source.Id);
                else usage.HiddenSources.Add(source.Id);
                UpdateSources();
            };
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            actions.Children.Add(Kit.Button("编辑", false, () => Edit(source)));
            var delete = Kit.Button("删除", false, () =>
            {
                if (new ConfirmDialog("删除接口", source.Name, "删除") { Owner = this }.ShowDialog() != true) return;
                usage.Custom.Remove(source);
                usage.HiddenSources.Remove(source.Id);
                ShowPage("usage", false);
            });
            delete.Margin = new Thickness(8, 0, 16, 0);
            actions.Children.Add(delete);
            toggle.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(toggle);
            customRows.Children.Add(Widgets.Row(source.Name, null, actions, false));
        }
        UpdateSources();
        return new StackPanel
        {
            Children =
            {
                SectionTitle("额度"),
                Widgets.Card(Widgets.Row("显示额度区", "", enabled), switches, modeRow),
                credentials,
                SectionTitle("自定义接口", Kit.Button("+ 新增", false, () => Edit(null))),
                customRows
            }
        };
    }

    // ---------------------------------------------------------------- 关于

    private FrameworkElement BuildAbout()
    {
        string version = typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

        var autostart = new Widgets.Switch(Tray.IsAutostart());
        autostart.Changed += v => Tray.SetAutostart(v);

        return new StackPanel
        {
            Children =
            {
                SectionTitle("关于"),
                Widgets.Card(
                    Widgets.Row($"DeskPanel v{version}", _main.UpdateStatusText, Kit.Ghost(_main.HasUpdate ? "下载更新" : "检查更新", async () =>
                    {
                        if (_main.HasUpdate)
                        {
                            _main.OfferUpdateForLatest();
                            return;
                        }
                        await _main.CheckUpdateNow();
                        ShowPage("about", animate: false);
                    })),
                    Widgets.Row("自动检测更新", null, AutoUpdateSwitch()),
                    Widgets.Row("检测间隔", null, AutoUpdateHours(), divider: false)),
                Widgets.Card(
                    Widgets.Row("开机自启", null, autostart),
                    Widgets.Row("配置文件", null, Link("打开", () => OpenPath(Config.FilePath))),
                    Widgets.Row("配置目录", null, Link("浏览", () => OpenPath(Config.Dir))),
                    Widgets.Row("日志", null, Link("打开", () => OpenPath(Path.Combine(Config.Dir, "app.log"))), divider: false)),
            },
        };
    }

    private static FrameworkElement Link(string text, Action onClick) => Kit.Ghost(text, onClick);

    private Widgets.Switch AutoUpdateSwitch()
    {
        var toggle = new Widgets.Switch(_draft.Update != null && _draft.Update.Enabled);
        toggle.Changed += v =>
        {
            _draft.Update ??= new UpdateCfg();
            _draft.Update.Enabled = v;
        };
        return toggle;
    }

    private Widgets.Stepper AutoUpdateHours()
    {
        int hours = _draft.Update?.CheckHours ?? 6;
        var stepper = new Widgets.Stepper(hours, 1, 24, 1, " h");
        stepper.Changed += v =>
        {
            _draft.Update ??= new UpdateCfg();
            _draft.Update.CheckHours = v;
        };
        return stepper;
    }

    private static void OpenPath(string path)
    {
        try
        {
            if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(path)) new Config().Save();
                Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true });
                return;
            }
            if (File.Exists(path) || Directory.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    // ---------------------------------------------------------------- 小工具

    private static FrameworkElement SectionTitle(string title, FrameworkElement action = null)
    {
        var header = new Grid { MinHeight = 34, Margin = new Thickness(0, 0, 0, 12) };
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = Theme.Display,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Theme.Text,
            VerticalAlignment = VerticalAlignment.Center,
        });
        header.PaperLayout(_ => ((TextBlock)header.Children[0]).FontSize = Theme.IsClaude ? 21 : 18);
        if (action != null)
        {
            action.HorizontalAlignment = HorizontalAlignment.Right;
            action.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(action);
        }
        return header;
    }

    // ---------------------------------------------------------------- 保存

    private void Save()
    {
        try
        {
            if (!_main.ApplySettings(_draft))   // 里面会先写盘，再同步到运行中的面板
            {
                if (_footerHint != null)
                {
                    _footerHint.Text = "保存失败：" + _main.LastSettingsError;
                    _footerHint.Foreground = Theme.Danger;
                    _footerHint.ToolTip = _main.LastSettingsError;
                }
                return;
            }
            _saved = true;
            Close();
        }
        catch (Exception ex)
        {
            Log.Ex(ex);
            if (_footerHint != null)
            {
                _footerHint.Text = "保存失败：" + ex.Message;
                _footerHint.Foreground = Theme.Danger;
                _footerHint.ToolTip = ex.Message;
            }
        }
    }
}
