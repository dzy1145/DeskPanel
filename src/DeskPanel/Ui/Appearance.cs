using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace DeskPanel.Ui;

internal sealed partial class SettingsWindow
{
    // 系统取色器，COLORREF 使用 BGR。
    [StructLayout(LayoutKind.Sequential)]
    private struct ColorChoice
    {
        public int Size;
        public IntPtr Owner, Instance;
        public int Color;
        public IntPtr Palette;
        public int Flags;
        public IntPtr Data, Hook, Template;
    }

    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW")]
    private static extern bool ChooseColor(ref ColorChoice choice);

    private Border ColorChip(string title, SolidColorBrush brush, Action<string> assign)
    {
        var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1), BorderBrush = Theme.HairStrong, Margin = new Thickness(0,0,7,0) };
        void UpdateDot()
        {
            var c = brush.Color;
            dot.Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        }
        UpdateDot();
        var button = Kit.Button(title, false, () =>
        {
            var c = brush.Color;
            var choice = new ColorChoice { Size = Marshal.SizeOf<ColorChoice>(), Owner = new WindowInteropHelper(this).Handle,
                Color = c.R | (c.G << 8) | (c.B << 16), Flags = 3, Palette = Marshal.AllocHGlobal(64) };
            try
            {
                Marshal.Copy(new int[16], 0, choice.Palette, 16);
                if (!ChooseColor(ref choice)) return;
                int rgb = choice.Color;
                assign($"#{rgb & 255:X2}{rgb >> 8 & 255:X2}{rgb >> 16 & 255:X2}");
                _main.PreviewAppearance(_draft);
                ShowPage("appearance", false);
            }
            finally { Marshal.FreeHGlobal(choice.Palette); }
        });
        var label = button.Child;
        button.Child = null;
        button.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, label } };
        button.Margin = new Thickness(6,0,0,0);
        return button;
    }

    private static readonly Lazy<string[]> FontNames = new(() =>
    {
        var culture = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
        return Fonts.SystemFontFamilies.Select(f => f.FamilyNames.TryGetValue(culture, out var name) ? name : f.Source)
            .Where(n => !string.IsNullOrWhiteSpace(n) && !n.StartsWith('@') && n.IndexOfAny(new[] { '#', '/', '\\', ':', ',' }) < 0)
            .Distinct().OrderBy(n => n).Prepend("跟随皮肤").ToArray();
    });

    private Border BuildStyleCard()
    {
        var style = _draft.Style();
        var width = new Widgets.Stepper(_draft.Width, 220, 600, 10).Draggable();
        width.Changed += value => { _draft.Width = value; _main.PreviewWidth(value); };
        var opacity = new Slider { Minimum = 0, Maximum = 100, TickFrequency = 1, IsSnapToTickEnabled = true,
            Width = 168, IsMoveToPointEnabled = true,
            Value = style.Transparency ?? Theme.DefaultTransparency(_draft.Theme), VerticalAlignment = VerticalAlignment.Center };
        var percent = new TextBlock { FontFamily = Theme.Num, Foreground = Theme.Text, FontSize = 13,
            Width = 52, TextAlignment = TextAlignment.Right, Text = $"{opacity.Value:0}%", VerticalAlignment = VerticalAlignment.Center };
        opacity.ValueChanged += (_, _) =>
        {
            style.Transparency = (int)opacity.Value;
            percent.Text = $"{opacity.Value:0}%";
            _main.PreviewTransparency(_draft);
        };
        var blur = new Widgets.Switch(Theme.BlurEnabled(_draft));
        blur.Changed += v => { style.Blur = v; _main.PreviewTransparency(_draft); };
        var fonts = new ComboBox { Width = 220, MaxDropDownHeight = 310, Padding = new Thickness(8,5,8,5),
            ItemsSource = FontNames.Value, SelectedIndex = Math.Max(0, Array.IndexOf(FontNames.Value, style.Font)), IsTextSearchEnabled = true };
        fonts.SelectionChanged += (_, _) =>
        {
            style.Font = fonts.SelectedIndex > 0 ? fonts.SelectedItem as string : null;
            _main.PreviewAppearance(_draft);
        };
        var colors = new StackPanel { Orientation = Orientation.Horizontal };
        colors.Children.Add(ColorChip("背景", Theme.Surface, v => style.Background = v));
        colors.Children.Add(ColorChip("文字", Theme.Text, v => style.Foreground = v));
        colors.Children.Add(ColorChip("强调", Theme.Accent, v => style.Accent = v));
        return Widgets.Card(
            Widgets.Row("面板宽度", null, width),
            Widgets.Row("背景透明度", null, new StackPanel { Orientation = Orientation.Horizontal, Children = { opacity, percent } }),
            Widgets.Row("亚克力模糊", null, blur),
            Widgets.Row("配色", null, colors),
            Widgets.Row("字体", null, fonts, false));
    }
}
