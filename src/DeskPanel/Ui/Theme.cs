using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DeskPanel.Ui;

/// <summary>可换皮肤里会变的圆角语义。尺寸由当前皮肤决定，不要直接写死 Border.CornerRadius。</summary>
internal enum CornerRole
{
    None = 0,
    Button,
    Ghost,
    IconButton,
    MiniButton,
    Field,
    Card,
    Dialog,
    Menu,
    MenuItem,
    Segment,
    SegmentItem,
    Chip,
    Pill,
    Tile,
    Nav,
}

/// <summary>
/// DeskPanel 的皮肤内核。所有颜色都是同一个可变 SolidColorBrush 实例：
/// 换肤时原地改 Color，已经建好的控件、画刷、画笔会一起刷新，不必重建窗口。
/// 字体、圆角、缓动和弹簧参数由 SkinSpec 提供；字体和已标记的圆角由 RefreshTree 回写。
///
/// 目前有四套皮肤：
/// - ink    墨夜：原来的深色半透明、薄荷点缀、利落短动效；
/// - glass  亚克力：可调透明度与系统模糊；
/// - dusk   暮色：象牙底与衬线字；
/// - claude 纸页：Anthropic Claude 的编辑纸感——暖纸底、衬线字、陶土色、更软更慢的动效。
/// </summary>
internal static class Theme
{
    public const string Ink = "ink";
    public const string Glass = "glass";
    public const string Claude = "claude";
    public const string Dusk = "dusk";
    // 优先使用本机已安装的衬线字体，四个排版角色各持有独立实例。
    public const string ClaudeFont = "Anthropic Serif, Tiempos Text, Georgia, Noto Serif SC, Source Han Serif SC, SimSun, Segoe UI Symbol";
    public static bool IsPaper => OpaquePaper(CurrentId);
    public const string DuskFont = "Noto Serif SC, Georgia, SimSun, Segoe UI Symbol";
    public static bool IsDusk => CurrentId == Dusk;
    public static bool OpaquePaper(string id) => id is Claude or Dusk;

    // 布局随控件存活，切换和取消预览都复用原控件，不订阅全局事件。
    private static readonly DependencyProperty PaperLayoutProperty =
        DependencyProperty.RegisterAttached("PaperLayout", typeof(Action<bool>), typeof(Theme));

    public static void PaperLayout(this FrameworkElement element, Action<bool> apply)
    {
        element.SetValue(PaperLayoutProperty, apply);
        apply(IsPaper);
    }

    public static void AsPanelHeading(this TextBlock title) => title.PaperLayout(on =>
    {
        title.FontSize = IsClaude ? 16 : on ? 15 : 12.5;
        title.Foreground = on ? Text : Dim;
    });

    private sealed class SkinSpec
    {
        public string Id = Ink;
        public bool Paper;
        public Color Text, Dim, Faint;
        public Color Accent, AccentInk, Purple, Warn, Danger;
        public Color Track, Hair, HairStrong, Hover, Press;
        public Color Surface, DialogBg, Field, DotOff;
        public Color CardBg, ControlBg, ControlActive;
        public Color AccentSoft, AccentLine, FocusRing;
        public Color PrimaryBg, PrimaryFg, PrimaryHoverBg, OnAccent;
        public Color Selection, TextSelection;
        public Color SwitchOnBg, SwitchOnBorder, SwitchKnobOn, SwitchKnobOff;
        public Color Drive, MenuBg, MenuBorder, SidebarBg, ScrollThumb;
        public Color OverlayBg, OverlayFg, BadgeBorder, DropBorder;
        public Color LetterInk, NavActiveBg, NavActiveFg;
        public Color ShadowColor;
        public FontFamily Ui, Num, Mono, Display;
        public FontWeight ValueWeight;
        public IEasingFunction Ease;
        public double MotionScale, BarOmega, BarZeta, TileOmega, TileZeta;
        public Dictionary<CornerRole, CornerRadius> Radii = new();
    }

    private static SkinSpec _spec = InkSpec();
    private static bool _initialized;

    // ── 暖纸纹：只在 claude 生效，铺在内容下面，避免影响正文可读性 ──
    private static readonly Lazy<Brush> PaperGrainCache = new(BuildPaperGrain);
    private static readonly Lazy<Brush> PaperSheenCache = new(BuildPaperSheen);
    private static Brush _paperGrain = Brushes.Transparent;
    private static Brush _paperSheen = Brushes.Transparent;

    // ── 文字 ──
    public static SolidColorBrush Text { get; } = new();
    public static SolidColorBrush Dim { get; } = new();
    public static SolidColorBrush Faint { get; } = new();

    // ── 状态色 ──
    public static SolidColorBrush Accent { get; } = new();
    public static SolidColorBrush AccentInk { get; } = new();
    public static SolidColorBrush Purple { get; } = new();
    public static SolidColorBrush Warn { get; } = new();
    public static SolidColorBrush Danger { get; } = new();

    // ── 面 / 线 ──
    public static SolidColorBrush Track { get; } = new();
    public static SolidColorBrush Hair { get; } = new();
    public static SolidColorBrush HairStrong { get; } = new();
    public static SolidColorBrush Hover { get; } = new();
    public static SolidColorBrush Press { get; } = new();
    public static SolidColorBrush Surface { get; } = new();
    public static SolidColorBrush DialogBg { get; } = new();
    public static SolidColorBrush Field { get; } = new();
    public static SolidColorBrush DotOff { get; } = new();

    // ── 语义 token：以前散落在各处的 Theme.Frozen(白/薄荷/黑…) 全收在这里 ──
    public static SolidColorBrush CardBg { get; } = new();
    public static SolidColorBrush ControlBg { get; } = new();
    public static SolidColorBrush ControlActive { get; } = new();
    public static SolidColorBrush AccentSoft { get; } = new();
    public static SolidColorBrush AccentLine { get; } = new();
    public static SolidColorBrush FocusRing { get; } = new();
    public static SolidColorBrush PrimaryBg { get; } = new();
    public static SolidColorBrush PrimaryFg { get; } = new();
    public static SolidColorBrush PrimaryHoverBg { get; } = new();
    public static SolidColorBrush OnAccent { get; } = new();
    public static SolidColorBrush Selection { get; } = new();
    public static SolidColorBrush TextSelection { get; } = new();
    public static SolidColorBrush SwitchOnBg { get; } = new();
    public static SolidColorBrush SwitchOnBorder { get; } = new();
    public static SolidColorBrush SwitchKnobOn { get; } = new();
    public static SolidColorBrush SwitchKnobOff { get; } = new();
    public static SolidColorBrush Drive { get; } = new();
    public static SolidColorBrush MenuBg { get; } = new();
    public static SolidColorBrush MenuBorder { get; } = new();
    public static SolidColorBrush SidebarBg { get; } = new();
    public static SolidColorBrush ScrollThumb { get; } = new();
    public static SolidColorBrush OverlayBg { get; } = new();
    public static SolidColorBrush OverlayFg { get; } = new();
    public static SolidColorBrush BadgeBorder { get; } = new();
    public static SolidColorBrush DropBorder { get; } = new();
    public static SolidColorBrush LetterInk { get; } = new();
    public static SolidColorBrush NavActiveBg { get; } = new();
    public static SolidColorBrush NavActiveFg { get; } = new();

    // ── 字体 ──
    // Ui / Display / Num / Mono 分别对应界面文字、标题、数字及路径等文本。
    // Claude 将四个角色都设为同一套衬线字，保留独立实例供深色主题切换。
    // 字族实例必须彼此独立（即使源相同）：RefreshTree 用引用相等来区分角色，共用一个实例会把数值错刷成界面字体。
    public static FontFamily Ui { get; private set; } = new("Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI");
    public static FontFamily Num { get; private set; } = new("Segoe UI Variable Display, Bahnschrift, Segoe UI");
    public static FontFamily Mono { get; private set; } = new("Cascadia Mono, Consolas");
    public static FontFamily Display { get; private set; } = new("Segoe UI Variable Display, Bahnschrift, Segoe UI");
    public static FontWeight ValueWeight { get; private set; } = FontWeights.SemiBold;

    // ── 动效：时长倍率、缓动曲线、两组弹簧 ──
    public static double MotionScale { get; private set; } = 1.0;
    public static IEasingFunction Ease { get; private set; } = MakeEase(false);
    public static double BarOmega { get; private set; } = 17.0;
    public static double BarZeta { get; private set; } = 0.58;
    public static double TileOmega { get; private set; } = 22.0;
    public static double TileZeta { get; private set; } = 0.52;
    public static Color ShadowColor { get; private set; } = Colors.Black;
    public static Brush PaperGrain => _paperGrain;
    public static Brush PaperSheen => _paperSheen;

    public static event Action Changed;

    static Theme()
    {
        Apply(Ink);
        _initialized = true;
    }

    public static string CurrentId => _spec.Id;
    public static bool IsClaude => _spec.Id == Claude;
    public static bool HasPaper => _spec.Paper;

    public static bool IsSupported(string id) => id is Ink or Glass or Claude or Dusk;

    public static string Normalize(string id)
    {
        string key = (id ?? "").Trim().ToLowerInvariant();
        return key switch
        {
            Glass => Glass,
            Dusk => Dusk,
            Claude => Claude,
            _ => Ink,
        };
    }

    // ─────────────────────────────────────────────────────────── 换肤入口

    internal static int DefaultTransparency(string id) => id == Glass ? 34 : id == Ink ? 9 : 0;
    internal static bool BlurEnabled(Config cfg) => cfg.Style().Blur ?? cfg.Theme == Glass;
    private static string _font;

    private static Color ColorOr(string hex, Color fallback) =>
        hex?.Length == 7 && hex[0] == '#' && uint.TryParse(hex.AsSpan(1),
            System.Globalization.NumberStyles.HexNumber, null, out uint rgb)
            ? Hex(0xFF000000 | rgb) : fallback;

    public static void Apply(string themeId, SkinOptions style = null)
    {
        string id = Normalize(themeId);
        bool changed = !_initialized || id != _spec.Id || _font != style?.Font;
        _font = style?.Font;

        FontFamily oldUi = Ui, oldNum = Num, oldMono = Mono, oldDisplay = Display;
        SkinSpec next = id switch
        {
            Glass => GlassSpec(),
            Dusk => DuskSpec(),
            Claude => ClaudeSpec(),
            _ => InkSpec(),
        };
        if (style != null)
        {
            var surface = ColorOr(style.Background, next.Surface);
            surface.A = (byte)Math.Round(255 * (100 - Math.Clamp(style.Transparency ?? DefaultTransparency(id), 0, 100)) / 100.0);
            next.Surface = surface;
            if (!string.IsNullOrEmpty(style.Foreground) || !string.IsNullOrEmpty(style.Background))
            {
                static bool Light(Color c) => 299 * c.R + 587 * c.G + 114 * c.B > 148000;
                var foreground = ColorOr(style.Foreground, Light(surface) ? Hex(0xFF202020) : Hex(0xFFF8F8FA));
                // 自定义文字反转明暗时，表单不能再沿用同色底，否则连恢复按钮都会看不清。
                if (Light(foreground) == Light(next.DialogBg))
                {
                    var shell = Light(foreground) ? InkSpec() : ClaudeSpec();
                    next.DialogBg = shell.DialogBg;
                    next.SidebarBg = shell.SidebarBg;
                    next.CardBg = shell.CardBg;
                    next.Field = shell.Field;
                    next.ControlBg = shell.ControlBg;
                    next.ControlActive = shell.ControlActive;
                    next.NavActiveFg = shell.NavActiveFg;
                    next.NavActiveBg = shell.NavActiveBg;
                    next.MenuBg = shell.MenuBg;
                    next.Track = shell.Track;
                    next.Hover = shell.Hover;
                    next.Hair = shell.Hair;
                    next.HairStrong = shell.HairStrong;
                }
                next.Text = next.Dim = next.Faint = foreground;
            }
            if (!string.IsNullOrEmpty(style.Accent))
            {
                next.Accent = next.AccentInk = next.SwitchOnBg = next.SwitchOnBorder = ColorOr(style.Accent, next.Accent);
                next.AccentLine = next.FocusRing = next.Accent;
                next.SwitchKnobOn = next.Accent.R + next.Accent.G + next.Accent.B > 400 ? Colors.Black : Colors.White;
                next.AccentSoft = Color.FromArgb(42, next.Accent.R, next.Accent.G, next.Accent.B);
            }
            if (!string.IsNullOrWhiteSpace(_font) && _font.IndexOfAny(new[] { '#', '/', '\\', ':', ',' }) < 0)
            {
                string family = _font + ", Microsoft YaHei UI, Segoe UI Symbol";
                next.Ui = new(family);
                next.Num = new(family);
                next.Mono = new(family);
                next.Display = new(family);
            }
        }
        _spec = next;

        Paint(Text, next.Text);
        Paint(Dim, next.Dim);
        Paint(Faint, next.Faint);
        Paint(Accent, next.Accent);
        Paint(AccentInk, next.AccentInk);
        Paint(Purple, next.Purple);
        Paint(Warn, next.Warn);
        Paint(Danger, next.Danger);
        Paint(Track, next.Track);
        Paint(Hair, next.Hair);
        Paint(HairStrong, next.HairStrong);
        Paint(Hover, next.Hover);
        Paint(Press, next.Press);
        Paint(Surface, next.Surface);
        Paint(DialogBg, next.DialogBg);
        Paint(Field, next.Field);
        Paint(DotOff, next.DotOff);
        Paint(CardBg, next.CardBg);
        Paint(ControlBg, next.ControlBg);
        Paint(ControlActive, next.ControlActive);
        Paint(AccentSoft, next.AccentSoft);
        Paint(AccentLine, next.AccentLine);
        Paint(FocusRing, next.FocusRing);
        Paint(PrimaryBg, next.PrimaryBg);
        Paint(PrimaryFg, next.PrimaryFg);
        Paint(PrimaryHoverBg, next.PrimaryHoverBg);
        Paint(OnAccent, next.OnAccent);
        Paint(Selection, next.Selection);
        Paint(TextSelection, next.TextSelection);
        Paint(SwitchOnBg, next.SwitchOnBg);
        Paint(SwitchOnBorder, next.SwitchOnBorder);
        Paint(SwitchKnobOn, next.SwitchKnobOn);
        Paint(SwitchKnobOff, next.SwitchKnobOff);
        Paint(Drive, next.Drive);
        Paint(MenuBg, next.MenuBg);
        Paint(MenuBorder, next.MenuBorder);
        Paint(SidebarBg, next.SidebarBg);
        Paint(ScrollThumb, next.ScrollThumb);
        Paint(OverlayBg, next.OverlayBg);
        Paint(OverlayFg, next.OverlayFg);
        Paint(BadgeBorder, next.BadgeBorder);
        Paint(DropBorder, next.DropBorder);
        Paint(LetterInk, next.LetterInk);
        Paint(NavActiveBg, next.NavActiveBg);
        Paint(NavActiveFg, next.NavActiveFg);

        // 重复应用同一主题时控件仍持有原字族引用，必须保留它们供下次换肤映射。
        if (changed)
        {
            Ui = next.Ui;
            Num = next.Num;
            Mono = next.Mono;
            Display = next.Display;
        }
        ValueWeight = next.ValueWeight;
        Ease = next.Ease;
        MotionScale = next.MotionScale;
        BarOmega = next.BarOmega;
        BarZeta = next.BarZeta;
        TileOmega = next.TileOmega;
        TileZeta = next.TileZeta;
        ShadowColor = next.ShadowColor;
        _paperGrain = next.Paper ? PaperGrainCache.Value : Brushes.Transparent;
        _paperSheen = next.Paper ? PaperSheenCache.Value : Brushes.Transparent;

        UpdateAppResources();

        if (changed)
        {
            RefreshTree(oldUi, oldNum, oldMono, oldDisplay);
            Changed?.Invoke();
        }
    }

    private static void Paint(SolidColorBrush brush, Color color) => brush.Color = color;

    private static Color Hex(uint argb) => Color.FromArgb(
        (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    /// <summary>不改皮肤的小块颜色（比如 favicon 字母底色）仍可用冻结刷。</summary>
    public static SolidColorBrush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    public static CornerRadius Radius(CornerRole role)
        => _spec.Radii.TryGetValue(role, out CornerRadius value) ? value : new CornerRadius(0);

    /// <summary>给 Border 标上语义圆角。换肤时会回写新的 CornerRadius。</summary>
    public static Border WithRadius(this Border host, CornerRole role)
    {
        host.SetValue(CornerRoleProperty, role);
        host.CornerRadius = Radius(role);
        return host;
    }

    public static readonly DependencyProperty CornerRoleProperty = DependencyProperty.RegisterAttached(
        "CornerRole", typeof(CornerRole), typeof(Theme), new PropertyMetadata(CornerRole.None));

    public static CornerRole GetCornerRole(DependencyObject obj) => (CornerRole)obj.GetValue(CornerRoleProperty);

    /// <summary>标记「大号数值」文本：Claude 用常规字重，墨夜保留半粗；换肤时 RefreshTree 会回写 FontWeight。</summary>
    public static readonly DependencyProperty MetricValueProperty = DependencyProperty.RegisterAttached(
        "MetricValue", typeof(bool), typeof(Theme), new PropertyMetadata(false));

    public static TextBlock AsMetricValue(this TextBlock host)
    {
        host.SetValue(MetricValueProperty, true);
        host.FontWeight = ValueWeight;
        return host;
    }

    // ─────────────────────────────────────────────────────────── 动效 token

    public static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(Math.Max(1, Math.Round(ms * MotionScale)));

    public static DoubleAnimation Anim(double to, double ms = 150)
        => new(to, Ms(ms)) { EasingFunction = Ease };

    private static IEasingFunction MakeEase(bool soft)
    {
        if (soft)
        {
            var quartic = new QuarticEase { EasingMode = EasingMode.EaseOut };
            quartic.Freeze();
            return quartic;
        }
        var cubic = new CubicEase { EasingMode = EasingMode.EaseOut };
        cubic.Freeze();
        return cubic;
    }

    // ─────────────────────────────────────────────────────────── 三套皮肤

    private static Dictionary<CornerRole, CornerRadius> Radii(
        double button, double ghost, double icon, double mini, double field, double card,
        double dialog, double menu, double menuItem, double segment, double segmentItem,
        double chip, double pill, double tile, double nav)
    {
        return new Dictionary<CornerRole, CornerRadius>
        {
            [CornerRole.Button] = new(button),
            [CornerRole.Ghost] = new(ghost),
            [CornerRole.IconButton] = new(icon),
            [CornerRole.MiniButton] = new(mini),
            [CornerRole.Field] = new(field),
            [CornerRole.Card] = new(card),
            [CornerRole.Dialog] = new(dialog),
            [CornerRole.Menu] = new(menu),
            [CornerRole.MenuItem] = new(menuItem),
            [CornerRole.Segment] = new(segment),
            [CornerRole.SegmentItem] = new(segmentItem),
            [CornerRole.Chip] = new(chip),
            [CornerRole.Pill] = new(pill),
            [CornerRole.Tile] = new(tile),
            [CornerRole.Nav] = new(nav),
        };
    }

    private static Dictionary<CornerRole, CornerRadius> InkRadii() => Radii(
        button: 9, ghost: 8, icon: 6, mini: 7, field: 9, card: 12,
        dialog: 16, menu: 8, menuItem: 5, segment: 9, segmentItem: 7,
        chip: 8, pill: 999, tile: 12, nav: 9);

    // Claude 的圆角要克制：按钮 / 输入框是略圆的矩形，只有开关、圆点这类语义本身是圆的才保持全圆。
    // 千万不要把 999 当成“高级感”：分段控件、按钮、输入框全变大椭圆，是廉价原型感。
    private static Dictionary<CornerRole, CornerRadius> DuskRadii() => Radii(
        button: 10, ghost: 8, icon: 8, mini: 8, field: 11, card: 16,
        dialog: 20, menu: 12, menuItem: 7, segment: 10, segmentItem: 7,
        chip: 8, pill: 7, tile: 14, nav: 10);

    private static SkinSpec InkSpec()
    {
        FontFamily ui = new("Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI");
        return new SkinSpec
        {
            Id = Ink,
            Paper = false,
            Text = Hex(0xFFF5F5F7), Dim = Hex(0xFF9A9AA2), Faint = Hex(0xFF5E5E66),
            Accent = Hex(0xFF7AF0D8), AccentInk = Hex(0xFF7AF0D8), Purple = Hex(0xFF9BA2FF), Warn = Hex(0xFFFFC24D), Danger = Hex(0xFFFF6B6B),
            Track = Hex(0x1FFFFFFF), Hair = Hex(0x14FFFFFF), HairStrong = Hex(0x24FFFFFF),
            Hover = Hex(0x0FFFFFFF), Press = Hex(0x1AFFFFFF),
            Surface = Hex(0xE80B0B0D), DialogBg = Hex(0xFF111114), Field = Hex(0x0AFFFFFF), DotOff = Hex(0xFF3A3A40),
            CardBg = Hex(0x08FFFFFF), ControlBg = Hex(0x0AFFFFFF), ControlActive = Hex(0x1FFFFFFF),
            AccentSoft = Hex(0x337AF0D8), AccentLine = Hex(0x557AF0D8), FocusRing = Hex(0x667AF0D8),
            PrimaryBg = Hex(0xFFF5F5F7), PrimaryFg = Hex(0xFF0A0A0C), PrimaryHoverBg = Hex(0xFFFFFFFF),
            OnAccent = Hex(0xFF0A0A0C), Selection = Hex(0x667AF0D8), TextSelection = Hex(0x667AF0D8),
            SwitchOnBg = Hex(0x337AF0D8), SwitchOnBorder = Hex(0x557AF0D8),
            SwitchKnobOn = Hex(0xFF7AF0D8), SwitchKnobOff = Hex(0xFF6E6E76),
            Drive = Hex(0xFFB8C4D6), MenuBg = Hex(0xF716171C), MenuBorder = Hex(0x2EFFFFFF),
            SidebarBg = Hex(0x00000000), ScrollThumb = Hex(0x2EFFFFFF),
            OverlayBg = Hex(0xE62A2D33), OverlayFg = Hex(0xFFF5F5F7), BadgeBorder = Hex(0x40FFFFFF),
            DropBorder = Hex(0x33FFFFFF), LetterInk = Hex(0xFF0B0C10),
            NavActiveBg = Hex(0x1AFFFFFF), NavActiveFg = Hex(0xFFF5F5F7),
            ShadowColor = Colors.Black,
            Ui = ui,
            Num = new("Segoe UI Variable Display, Bahnschrift, Segoe UI"),
            Mono = new("Cascadia Mono, Consolas"),
            Display = new("Segoe UI Variable Display, Bahnschrift, Segoe UI"),
            ValueWeight = FontWeights.SemiBold,
            Ease = MakeEase(false),
            MotionScale = 1.0, BarOmega = 17.0, BarZeta = 0.58, TileOmega = 22.0, TileZeta = 0.52,
            Radii = InkRadii(),
        };
    }

    private static SkinSpec GlassSpec()
    {
        SkinSpec spec = InkSpec();
        spec.Id = Glass;
        spec.Surface = Hex(0xA825334B);
        spec.Accent = spec.SwitchOnBg = spec.SwitchOnBorder = Hex(0xFF95D9FF);
        spec.Purple = Hex(0xFFCBB8FF);
        return spec;
    }

    private static SkinSpec DuskSpec()
    {
        var spec = PaperBase();
        spec.Id = Dusk;
        spec.Ui = new(DuskFont);
        spec.Num = new(DuskFont);
        spec.Display = new(DuskFont);
        spec.Mono = new(DuskFont);
        spec.Surface = spec.DialogBg = Hex(0xFFF3EFE6);
        spec.CardBg = spec.NavActiveBg = Hex(0xFFE8E3D6);
        spec.Text = Hex(0xFF26251F);
        spec.Dim = Hex(0xFF514C42);
        spec.Faint = Hex(0xFF726E63);
        spec.Accent = spec.SwitchOnBg = spec.SwitchOnBorder = Hex(0xFFC65E37);
        spec.Purple = Hex(0xFF517668);
        spec.Drive = Hex(0xFF7C8985);
        spec.Hair = Hex(0xFFDAD4C8);
        spec.Track = Hex(0xFFDED9CD);
        return spec;
    }

    private static SkinSpec ClaudeSpec()
    {
        var spec = PaperBase();
        spec.Ui = new(ClaudeFont);
        spec.Display = new(ClaudeFont);
        spec.Mono = new(ClaudeFont);
        spec.Num = new(ClaudeFont);
        spec.ValueWeight = FontWeights.Normal;
        spec.Surface = spec.DialogBg = Hex(0xFFFAF9F5);
        spec.SidebarBg = spec.ControlBg = Hex(0xFFF0EEE6);
        spec.CardBg = spec.Field = spec.ControlActive = spec.MenuBg = Hex(0xFFFFFEFB);
        spec.Text = spec.PrimaryBg = spec.NavActiveFg = Hex(0xFF262624);
        spec.Dim = Hex(0xFF4D4C48);
        spec.Faint = Hex(0xFF696861);
        spec.Hair = Hex(0xFFE5E3DB);
        spec.MenuBorder = spec.HairStrong = Hex(0xFFD3D1C7);
        spec.NavActiveBg = spec.Track = Hex(0xFFE6E4DD);
        spec.Accent = spec.SwitchOnBg = spec.SwitchOnBorder = Hex(0xFFD97757);
        spec.AccentInk = Hex(0xFF9F442B);
        spec.AccentSoft = Hex(0xFFF9EBE4);
        spec.Purple = spec.Drive = Hex(0xFF8D887F);
        spec.SwitchKnobOff = Hex(0xFF827E75);
        spec.Radii = Radii(
            button: 8, ghost: 7, icon: 7, mini: 6, field: 9, card: 12,
            dialog: 16, menu: 12, menuItem: 6, segment: 9, segmentItem: 7,
            chip: 6, pill: 7, tile: 10, nav: 8);
        return spec;
    }

    private static SkinSpec PaperBase()
    {
        // 暮色与 Claude 各自设置字体和颜色，保留共同的缓动与基础状态。
        return new SkinSpec
        {
            Id = Claude,
            // 参考 Rezmore 的 Anthropic 六色图文：主背景 / 浅卡片 / 强调黑 / 标志橙 / 鼠尾草 / 深鼠尾草。
            // Paper=false：参考是 flat 版式，纸感靠 #EFEAE0 与留白，不叠纤维噪声或受光渐变。
            Paper = false,
            Text = Hex(0xFF1A1A1A), Dim = Hex(0xFF514B42), Faint = Hex(0xFF675F52),
            Accent = Hex(0xFFCD6F47), AccentInk = Hex(0xFF9E4529), Purple = Hex(0xFF6B8A6F), Warn = Hex(0xFF975F12), Danger = Hex(0xFFA2473B),
            Track = Hex(0x1F1A1A1A), Hair = Hex(0x1F1A1A1A), HairStrong = Hex(0x331A1A1A),
            Hover = Hex(0x0F1A1A1A), Press = Hex(0x1A1A1A1A),
            Surface = Hex(0xFFEFEAE0), DialogBg = Hex(0xFFEFEAE0), Field = Hex(0xFFF7F3EA), DotOff = Hex(0xFFBDB5A6),
            CardBg = Hex(0xFFE5DFD2), ControlBg = Hex(0xFFDDD6C8), ControlActive = Hex(0xFFF5F0E7),
            AccentSoft = Hex(0x33CD6F47), AccentLine = Hex(0x80CD6F47), FocusRing = Hex(0x99CD6F47),
            // 主按钮用「强调黑 + 纸白字」，把标志橙留给关键词 / 进度 / 开关，避免满屏橙色。
            PrimaryBg = Hex(0xFF1A1A1A), PrimaryFg = Hex(0xFFFFF9F0), PrimaryHoverBg = Hex(0xFF302D29),
            OnAccent = Hex(0xFFFFFBF3), Selection = Hex(0x66CD6F47), TextSelection = Hex(0x66CD6F47),
            SwitchOnBg = Hex(0xFFCD6F47), SwitchOnBorder = Hex(0xFFCD6F47),
            SwitchKnobOn = Hex(0xFFFFFBF3), SwitchKnobOff = Hex(0xFFA39A8B),
            Drive = Hex(0xFF756D60), MenuBg = Hex(0xFFF5F0E7), MenuBorder = Hex(0xFFCFC7B8),
            SidebarBg = Hex(0xB8E5DFD2), ScrollThumb = Hex(0x553B352C),
            OverlayBg = Hex(0xFF1A1A1A), OverlayFg = Hex(0xFFFFFBF3), BadgeBorder = Hex(0x80FFF8EE),
            DropBorder = Hex(0xFFBDB4A3), LetterInk = Hex(0xFF1A1A1A),
            NavActiveBg = Hex(0xFFE5DFD2), NavActiveFg = Hex(0xFF9E4529),
            ShadowColor = Color.FromRgb(0x3A, 0x2D, 0x22),
            ValueWeight = FontWeights.SemiBold,
            Ease = MakeEase(true),
            MotionScale = 1.24, BarOmega = 14.5, BarZeta = 0.68, TileOmega = 18.5, TileZeta = 0.62,
            Radii = DuskRadii(),
        };
    }

    // ─────────────────────────────────────────────────────────── 应用资源 / 运行时回写

    private static void UpdateAppResources()
    {
        Application app = Application.Current;
        if (app == null) return;

        // 资源字典可能会冻结放进去的 Freezable，所以这里放副本；换肤时整体替换。
        // 不能把控件正在用的那批可变主题刷直接塞进来，否则下一次 Apply 改 Color 会抛只读异常。
        app.Resources["SkinScrollThumb"] = new SolidColorBrush(ScrollThumb.Color);
        app.Resources["SkinTooltipBg"] = new SolidColorBrush(MenuBg.Color);
        app.Resources["SkinTooltipBorder"] = new SolidColorBrush(MenuBorder.Color);
        app.Resources["SkinTooltipFg"] = new SolidColorBrush(Text.Color);
        app.Resources["SkinTooltipRadius"] = Radius(CornerRole.MenuItem);
        app.Resources["SkinFontUi"] = Ui;
        app.Resources["SkinAccent"] = new SolidColorBrush(Accent.Color);
        app.Resources["SkinTrack"] = new SolidColorBrush(Track.Color);
        app.Resources["SkinField"] = new SolidColorBrush(ControlBg.Color);
        app.Resources["SkinHover"] = new SolidColorBrush(Hover.Color);
        app.Resources["SkinSelected"] = new SolidColorBrush(AccentSoft.Color);
        app.Resources["SkinDim"] = new SolidColorBrush(Dim.Color);
        app.Resources["SkinBorder"] = new SolidColorBrush(HairStrong.Color);
    }

    /// <summary>把刚换的字体、圆角、custom draw 控件和纸纹回写到所有已存在的窗口。</summary>
    private static void RefreshTree(FontFamily oldUi, FontFamily oldNum, FontFamily oldMono, FontFamily oldDisplay)
    {
        Application app = Application.Current;
        if (app == null) return;

        foreach (Window window in app.Windows)
        {
            if (window == null) continue;
            var seen = new HashSet<DependencyObject>();
            var queue = new Queue<DependencyObject>();
            queue.Enqueue(window);
            while (queue.Count > 0)
            {
                DependencyObject dep = queue.Dequeue();
                if (!seen.Add(dep)) continue;

                switch (dep)
                {
                    case Border border:
                        CornerRole role = GetCornerRole(border);
                        if (role != CornerRole.None) border.CornerRadius = Radius(role);
                        break;
                }

                if (dep is TextBlock block)
                {
                    block.FontFamily = MapFont(block.FontFamily, oldUi, oldNum, oldMono, oldDisplay);
                    if ((bool)block.GetValue(MetricValueProperty)) block.FontWeight = ValueWeight;
                }
                else if (dep is Control control)
                {
                    control.FontFamily = MapFont(control.FontFamily, oldUi, oldNum, oldMono, oldDisplay);
                }
                else if (dep is TextElement textElement)
                {
                    textElement.FontFamily = MapFont(textElement.FontFamily, oldUi, oldNum, oldMono, oldDisplay);
                }

                if (dep.GetValue(PaperLayoutProperty) is Action<bool> layout) layout(IsPaper);
                if (dep is PaperTexture paper) paper.InvalidateVisual();
                if (dep is Bar bar) bar.InvalidateVisual();
                if (dep is UsageRing ring) ring.InvalidateVisual();
                if (dep is AntigravityGroupCard agCard) agCard.InvalidateVisual();

                if (dep is Visual || dep is System.Windows.Media.Media3D.Visual3D)
                {
                    int n = VisualTreeHelper.GetChildrenCount(dep);
                    for (int i = 0; i < n; i++) queue.Enqueue(VisualTreeHelper.GetChild(dep, i));
                }

                foreach (object child in LogicalTreeHelper.GetChildren(dep))
                {
                    if (child is DependencyObject d) queue.Enqueue(d);
                }
            }
        }
    }

    private static FontFamily MapFont(FontFamily current, FontFamily oldUi, FontFamily oldNum, FontFamily oldMono, FontFamily oldDisplay)
    {
        if (ReferenceEquals(current, oldUi)) return Ui;
        if (ReferenceEquals(current, oldNum)) return Num;
        if (ReferenceEquals(current, oldMono)) return Mono;
        if (ReferenceEquals(current, oldDisplay)) return Display;
        return current;
    }

    // ─────────────────────────────────────────────────────────── 暖纸纹理

    private static Brush BuildPaperSheen()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0xFF, 0xFA, 0xEF), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x08, 0xFF, 0xFA, 0xEF), 0.30));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x9C, 0x7A, 0x52), 0.67));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x16, 0x6D, 0x50, 0x33), 1.0));
        brush.Freeze();
        return brush;
    }

    private static Brush BuildPaperGrain()
    {
        var random = new Random(122615);
        var group = new DrawingGroup();
        using (DrawingContext dc = group.Open())
        {
            for (int i = 0; i < 560; i++)
            {
                double x = random.NextDouble() * 160;
                double y = random.NextDouble() * 160;
                double r = 0.28 + random.NextDouble() * 0.78;
                bool light = random.NextDouble() < 0.36;
                byte alpha = (byte)(8 + random.Next(0, 14));
                Color c = light
                    ? Color.FromArgb((byte)(alpha + 8), 0xFF, 0xFB, 0xED)
                    : Color.FromArgb(alpha, 0x6B, 0x55, 0x38);
                dc.DrawEllipse(new SolidColorBrush(c), null, new Point(x, y), r, r * 0.72);
            }

            for (int i = 0; i < 54; i++)
            {
                double x = random.NextDouble() * 160;
                double y = random.NextDouble() * 160;
                double len = 3 + random.NextDouble() * 13;
                double angle = (random.NextDouble() - 0.5) * 0.75;
                var p0 = new Point(x, y);
                var p2 = new Point(x + Math.Cos(angle) * len, y + Math.Sin(angle) * len);
                var p1 = new Point((p0.X + p2.X) / 2 + (random.NextDouble() - 0.5) * 3,
                                   (p0.Y + p2.Y) / 2 + (random.NextDouble() - 0.5) * 3);
                var geo = new StreamGeometry();
                using (StreamGeometryContext ctx = geo.Open())
                {
                    ctx.BeginFigure(p0, false, false);
                    ctx.QuadraticBezierTo(p1, p2, true, true);
                }
                byte alpha = (byte)(9 + random.Next(0, 13));
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, 0x74, 0x5C, 0x3D)), 0.55 + random.NextDouble() * 0.55)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                };
                dc.DrawGeometry(null, pen, geo);
            }
        }

        group.Freeze();
        var tile = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewbox = new Rect(0, 0, 160, 160),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 160, 160),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
        };
        tile.Freeze();
        return tile;
    }
}

/// <summary>纸纹层：只在暖纸皮肤绘制；纹理强度刻意压低，正文仍然清晰。</summary>
internal sealed class PaperTexture : FrameworkElement
{
    public PaperTexture()
    {
        IsHitTestVisible = false;
        Focusable = false;
        SnapsToDevicePixels = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!Theme.HasPaper || ActualWidth <= 0 || ActualHeight <= 0) return;
        var area = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.DrawRectangle(Theme.PaperGrain, null, area);
        dc.DrawRectangle(Theme.PaperSheen, null, area);
    }
}
