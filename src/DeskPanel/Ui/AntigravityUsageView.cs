using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeskPanel.Metrics;

namespace DeskPanel.Ui;

/// <summary>
/// Antigravity 额度视图：左右两张分组卡（Gemini 与 Claude / GPT），每张卡内呈 5h 与每周两个窗口。
/// 语义与视觉语法与 DeskPanel 的 Codex 额度卡一致：
/// - 卡片容器跟随 Theme.CardBg / Theme.Hair 与对应圆角；
/// - 上条为当前已用额度（&lt;60% 主题强调色，60–85% 琥珀，&gt;85% 红）；
/// - 下条为本周期已过时间（Theme.Purple），周窗口剩余时间从重置时刻倒推按 24 小时分段。
/// </summary>
internal sealed class AntigravityUsageView : Grid
{
    public const double PreferredHeight = 104.0;

    private readonly ColumnDefinition _gapCol;
    private readonly ColumnDefinition _rightCol;
    private readonly AntigravityGroupCard _left;
    private readonly AntigravityGroupCard _right;

    public event Action RefreshRequested;

    public AntigravityUsageView()
    {
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;

        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _gapCol = new ColumnDefinition { Width = new GridLength(8) };
        _rightCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
        ColumnDefinitions.Add(_gapCol);
        ColumnDefinitions.Add(_rightCol);

        _left = new AntigravityGroupCard(isPrimaryGroup: true);
        _right = new AntigravityGroupCard(isPrimaryGroup: false);

        SetColumn(_left, 0);
        SetColumn(_right, 2);
        Children.Add(_left);
        Children.Add(_right);

        _left.SetPlaceholder("Gemini");
        _right.SetPlaceholder("Claude / GPT");

        MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            RefreshRequested?.Invoke();
        };
    }

    public void Apply(AntigravityUsage.Snapshot snap)
    {
        if (snap == null || snap.Groups == null || snap.Groups.Count == 0)
        {
            ShowTwoColumns(true);
            _left.SetPlaceholder("Gemini", snap?.Error);
            _right.SetPlaceholder("Claude / GPT", snap?.Error);
            return;
        }

        if (snap.Groups.Count == 1)
        {
            ShowTwoColumns(false);
            _left.SetGroup(snap.Groups[0]);
            return;
        }

        ShowTwoColumns(true);
        _left.SetGroup(snap.Groups[0]);
        _right.SetGroup(snap.Groups[1]);
    }

    public void RedrawTimeBars()
    {
        _left.RefreshTime();
        _right.RefreshTime();
    }

    private void ShowTwoColumns(bool two)
    {
        _gapCol.Width = two ? new GridLength(8) : new GridLength(0);
        _rightCol.Width = two ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        _right.Visibility = two ? Visibility.Visible : Visibility.Collapsed;
    }
}

/// <summary>单张模型分组卡（例如 Gemini 或 Claude / GPT），内含 5h 与周两行余量。</summary>
internal sealed class AntigravityGroupCard : FrameworkElement
{
    private readonly bool _isPrimaryGroup;
    private AntigravityUsage.Group _group;
    private string _placeholderTitle = "";
    private bool _hovered;

    public AntigravityGroupCard(bool isPrimaryGroup)
    {
        _isPrimaryGroup = isPrimaryGroup;
        SnapsToDevicePixels = true;
        ToolTipService.SetInitialShowDelay(this, 300);
        ToolTipService.SetShowDuration(this, 20000);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        InvalidateVisual();
    }

    public void SetPlaceholder(string title, string error = null)
    {
        _group = null;
        _placeholderTitle = title;
        ToolTip = string.IsNullOrWhiteSpace(error)
            ? $"{title}\n暂无数据，点一下拉取 Antigravity 额度"
            : $"{title}\n{error}\n点一下重试";
        InvalidateVisual();
    }

    public void SetGroup(AntigravityUsage.Group group)
    {
        if (group == null)
        {
            SetPlaceholder(_isPrimaryGroup ? "Gemini" : "Claude / GPT");
            return;
        }
        _group = group;
        RefreshTime();
    }

    public void RefreshTime()
    {
        if (_group == null) return;
        ToolTip = BuildTooltip(_group);
        InvalidateVisual();
    }

    private static string BuildTooltip(AntigravityUsage.Group group)
    {
        if (group == null) return null;
        var sb = new StringBuilder();
        sb.Append(string.IsNullOrWhiteSpace(group.Name) ? group.ShortName : group.Name);
        if (group.Short != null)
            sb.Append('\n').Append(FormatBucketTooltip("5 小时", group.Short));
        if (group.Weekly != null)
            sb.Append('\n').Append(FormatBucketTooltip("每周", group.Weekly));
        if (!string.IsNullOrWhiteSpace(group.Description))
            sb.Append('\n').Append(group.Description);
        sb.Append("\n点一下重新拉取");
        return sb.ToString();
    }

    private static string FormatBucketTooltip(string name, AntigravityUsage.Bucket b)
    {
        if (!b.IsCurrent) return $"{name}：--";
        if (b.ResetsAt == default) return $"{name}：已用 {b.UsedPercent}%（剩余 {b.RemainingPercent}%）";

        var local = b.ResetsAt.ToLocalTime();
        var left = local - DateTime.Now;
        if (left <= TimeSpan.Zero) return $"{name}：--";

        string remain = left.TotalDays >= 1
            ? $"{(int)left.TotalDays} 天 {left.Hours} 小时"
            : left.TotalHours >= 1
                ? $"{(int)left.TotalHours} 小时 {left.Minutes} 分"
                : $"{Math.Max(1, left.Minutes)} 分";
        string at = local.Date == DateTime.Now.Date ? local.ToString("HH:mm") : local.ToString("MM-dd HH:mm");
        return $"{name}：已用 {b.UsedPercent}%（剩余 {b.RemainingPercent}%）· {remain}后重置 ({at})";
    }

    private static string ShortCountdown(DateTime resetsAt)
    {
        if (resetsAt == default) return "";
        var left = resetsAt.ToLocalTime() - DateTime.Now;
        if (left <= TimeSpan.Zero) return "已重置";
        if (left.TotalDays >= 1) return $"{(int)left.TotalDays}d{left.Hours}h";
        if (left.TotalHours >= 1) return $"{(int)left.TotalHours}h{left.Minutes}m";
        return $"{Math.Max(1, left.Minutes)}m";
    }

    /// <summary>本周期已走过的时间占比（0–1），与 Codex 的 RefreshProgress 一致。</summary>
    private static double ElapsedTimeFraction(DateTime resetsAt, TimeSpan window)
    {
        if (resetsAt == default || window <= TimeSpan.Zero) return 0;
        var left = resetsAt.ToLocalTime() - DateTime.Now;
        double remaining = Math.Clamp(left.TotalSeconds, 0.0, window.TotalSeconds);
        return Math.Clamp((window.TotalSeconds - remaining) / window.TotalSeconds, 0.0, 1.0);
    }

    private static Brush BarBrushFor(AntigravityUsage.Bucket b)
    {
        if (b == null || !b.IsCurrent) return Theme.Faint;
        if (b.UsedPercent > 85) return Theme.Danger;
        if (b.UsedPercent >= 60) return Theme.Warn;
        return Theme.Accent;
    }

    private static Brush ValueBrushFor(AntigravityUsage.Bucket b)
    {
        if (b == null || !b.IsCurrent) return Theme.Faint;
        if (b.UsedPercent > 85) return Theme.Danger;
        if (b.UsedPercent >= 60) return Theme.Warn;
        return Theme.Text;
    }

    private Brush HeaderDotBrush()
    {
        if (_group == null) return Theme.DotOff;
        int maxUsed = 0;
        bool hasAny = false;
        if (_group.Short is { IsCurrent: true } s) { maxUsed = Math.Max(maxUsed, s.UsedPercent); hasAny = true; }
        if (_group.Weekly is { IsCurrent: true } w) { maxUsed = Math.Max(maxUsed, w.UsedPercent); hasAny = true; }
        if (!hasAny) return Theme.DotOff;
        if (maxUsed > 85) return Theme.Danger;
        if (maxUsed >= 60) return Theme.Warn;
        return _isPrimaryGroup ? Theme.Accent : Theme.Purple;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 20 || h <= 40) return;

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double radius = Theme.IsDusk ? 14 : Theme.IsClaude ? 12 : 10;

        // 卡片底色与描边：Claude 与深色皮肤带细描边，暮色保持柔和无边框卡片
        var cardRect = Theme.IsDusk ? new Rect(0, 0, w, h) : new Rect(0.5, 0.5, w - 1, h - 1);
        Pen borderPen = Theme.IsDusk ? null : new Pen(_hovered ? Theme.HairStrong : Theme.Hair, 1);
        dc.DrawRoundedRectangle(Theme.CardBg, borderPen, cardRect, radius, radius);
        if (_hovered)
            dc.DrawRoundedRectangle(Theme.Hover, null, cardRect, radius, radius);

        double padX = w < 105 ? 8 : 11;
        double contentW = w - padX * 2;
        if (contentW <= 12) return;

        FormattedText MakeText(string s, FontFamily family, double size, FontWeight weight, Brush brush, double maxWidth = 0)
        {
            var ft = new FormattedText(
                s,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal),
                size,
                brush,
                dpi);
            if (maxWidth > 0)
            {
                ft.MaxTextWidth = maxWidth;
                ft.MaxLineCount = 1;
                ft.Trimming = TextTrimming.CharacterEllipsis;
            }
            return ft;
        }

        // ---- 顶部组标题：小圆点 + 模型组名 ----
        double headerY = 8;
        string title = _group?.ShortName ?? _placeholderTitle;
        double dotR = 2.6;
        var titleFt = MakeText(
            title,
            Theme.Display,
            Theme.IsClaude ? 12.0 : 11.5,
            Theme.IsClaude ? FontWeights.Normal : FontWeights.SemiBold,
            Theme.Text,
            Math.Max(10, contentW - 12));

        double dotY = headerY + titleFt.Baseline * 0.62;
        dc.DrawEllipse(HeaderDotBrush(), null, new Point(padX + dotR, dotY), dotR, dotR);
        dc.DrawText(titleFt, new Point(padX + dotR * 2 + 5.5, headerY));

        // ---- 两行额度：5h 与 周 ----
        double rowAreaTop = headerY + titleFt.Height + (Theme.IsPaper ? 5 : 6);
        double rowAreaBottom = h - 8;
        double available = rowAreaBottom - rowAreaTop;
        double rowGap = Math.Clamp(available * 0.14, 6, 10);
        double rowHeight = Math.Max(22, (available - rowGap) / 2);

        DrawBucket(dc, _group?.Short, "5h", TimeSpan.FromHours(5),
            padX, rowAreaTop, contentW, rowHeight, segmentedWeekly: false, MakeText);
        DrawBucket(dc, _group?.Weekly, "周", TimeSpan.FromDays(7),
            padX, rowAreaTop + rowHeight + rowGap, contentW, rowHeight, segmentedWeekly: true, MakeText);
    }

    private static void DrawBucket(
        DrawingContext dc,
        AntigravityUsage.Bucket bucket,
        string fallbackLabel,
        TimeSpan window,
        double x,
        double y,
        double width,
        double height,
        bool segmentedWeekly,
        Func<string, FontFamily, double, FontWeight, Brush, double, FormattedText> makeText)
    {
        bool ok = bucket?.IsCurrent == true;
        string label = string.IsNullOrEmpty(bucket?.Label) ? fallbackLabel : bucket.Label;
        string pctText = bucket?.UsageText ?? "--";

        var labelFt = makeText(
            label,
            Theme.Ui,
            Theme.IsClaude ? 11.0 : 10.5,
            FontWeights.Medium,
            Theme.Dim,
            0);
        var pctFt = makeText(
            pctText,
            Theme.Num,
            Theme.IsClaude ? 12.0 : 11.5,
            Theme.ValueWeight,
            ValueBrushFor(bucket),
            0);

        double pctX = x + width - pctFt.Width;
        double labelY = y + pctFt.Baseline - labelFt.Baseline;
        dc.DrawText(labelFt, new Point(x, labelY));
        dc.DrawText(pctFt, new Point(pctX, y));

        // 倒计时紧贴标签右侧，与百分比共用排版基线；窄面板装不下时自动隐藏
        if (ok && bucket.ResetsAt != default)
        {
            string countdown = ShortCountdown(bucket.ResetsAt);
            if (!string.IsNullOrEmpty(countdown))
            {
                double cdX = x + labelFt.Width + 4.5;
                double maxCdW = pctX - cdX - 5;
                if (maxCdW >= 22)
                {
                    var cdFt = makeText(
                        countdown,
                        Theme.Num,
                        Theme.IsClaude ? 9.5 : 9.2,
                        FontWeights.Normal,
                        Theme.IsPaper ? Theme.Faint : Theme.Dim,
                        0);
                    if (cdFt.Width <= maxCdW)
                    {
                        double cdY = y + pctFt.Baseline - cdFt.Baseline;
                        if (!Theme.IsPaper) dc.PushOpacity(0.74);
                        dc.DrawText(cdFt, new Point(cdX, cdY));
                        if (!Theme.IsPaper) dc.Pop();
                    }
                }
            }
        }

        // 上条：已用额度条（与 Codex 一致：从左向右增长）
        double barH = Theme.IsClaude ? 4.5 : 4.0;
        double timeH = 2.5;
        double barY = Math.Min(y + pctFt.Baseline + 5.5, y + height - barH - timeH - 2.5);
        double barR = barH / 2;

        dc.DrawRoundedRectangle(Theme.Track, null, new Rect(x, barY, width, barH), barR, barR);
        if (ok && bucket.UsedFraction > 0.001)
        {
            double fillW = Math.Clamp(width * bucket.UsedFraction, barH, width);
            dc.DrawRoundedRectangle(BarBrushFor(bucket), null, new Rect(x, barY, fillW, barH), barR, barR);
        }

        // 下条：本周期已过时间（Theme.Purple 连续显示；周窗口剩余时间从重置时刻倒推按 24 小时分段，与 Codex 一致）
        double timeY = barY + barH + 2.5;
        double timeR = timeH / 2;
        double elapsed = ok ? ElapsedTimeFraction(bucket.ResetsAt, window) : 0;
        double elapsedW = elapsed > 0.001 ? Math.Clamp(width * elapsed, timeH, width) : 0;

        if (segmentedWeekly)
        {
            double day = width / 7.0;
            double segGap = width < 95 ? 1.5 : 2.0;
            double nowX = x + elapsedW;
            for (int i = 0; i < 7; i++)
            {
                double right = x + width - i * day;
                if (right <= nowX + 0.5) break;
                double start = right - day;
                double left = start > nowX ? start + segGap : (elapsedW > 0 ? nowX + 1.5 : x);
                double segW = right - left;
                if (segW >= 0.8)
                    dc.DrawRoundedRectangle(Theme.Track, null, new Rect(left, timeY, segW, timeH), timeR, timeR);
            }
            if (elapsedW > 0)
                dc.DrawRoundedRectangle(Theme.Purple, null, new Rect(x, timeY, elapsedW, timeH), timeR, timeR);
            return;
        }

        dc.DrawRoundedRectangle(Theme.Track, null, new Rect(x, timeY, width, timeH), timeR, timeR);
        if (elapsedW > 0)
            dc.DrawRoundedRectangle(Theme.Purple, null, new Rect(x, timeY, elapsedW, timeH), timeR, timeR);
    }
}
