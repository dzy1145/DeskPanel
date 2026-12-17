using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskPanel.Ui;

internal static class IconHelper
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;

    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoW(string path, uint fileAttributes, ref SHFILEINFO info,
        uint infoSize, uint flags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string file, int index, IntPtr[] large, IntPtr[] small, uint nIcons);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    public static ImageSource Load(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return null;

            // 1) .lnk 先解到真实目标，再去取目标自己的图标
            string probe = path;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string resolved = ShortcutResolver.ResolveLnk(path);
                if (!string.IsNullOrWhiteSpace(resolved)) probe = resolved;
            }

            // 1.5) .url 快捷方式里可能带 IconFile=...ico。直接读 ICO 的最大帧，比拼 HICON 更清晰（不会只有 32px），
            //      也避免把 .url 本身交给 ExtractIconEx 时拿到模糊/带方底的旧资源。
            if (probe.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
            {
                var fromUrl = FromInternetShortcut(probe);
                if (fromUrl != null) return fromUrl;
            }

            // 2) exe / dll 内置图标（ExtractIconEx）。这一步比 shell 图标可靠：
            //    某些程序（QQ）走 SHGetFileInfo 会退化成「未知文件」白纸。
            if (File.Exists(probe) && !Directory.Exists(probe))
            {
                var fromResource = FromExtractIcon(probe);
                if (fromResource != null) return fromResource;
            }

            // 3) 退回 shell 图标（文件夹、网址、.bat 这类靠它）
            return FromShell(path);
        }
        catch { return null; }
    }

    private static ImageSource FromInternetShortcut(string path)
    {
        try
        {
            string iconFile = "";
            int iconIndex = 0;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                    iconFile = Environment.ExpandEnvironmentVariables(line["IconFile=".Length..].Trim());
                else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(line["IconIndex=".Length..].Trim(), out iconIndex);
            }
            if (string.IsNullOrWhiteSpace(iconFile)) return null;
            if (!Path.IsPathRooted(iconFile))
                iconFile = Path.Combine(Path.GetDirectoryName(path) ?? "", iconFile);
            if (!File.Exists(iconFile)) return null;

            string ext = Path.GetExtension(iconFile).ToLowerInvariant();
            if (ext is ".ico" or ".png")
            {
                using var stream = File.OpenRead(iconFile);
                BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                BitmapFrame best = null;
                foreach (BitmapFrame frame in decoder.Frames)
                {
                    if (best == null || frame.PixelWidth * frame.PixelHeight > best.PixelWidth * best.PixelHeight)
                        best = frame;
                }
                if (best != null)
                {
                    best.Freeze();
                    return CleanOpaqueDarkSquare(best);
                }
            }
            else if (ext is ".exe" or ".dll")
            {
                return FromExtractIcon(iconFile, iconIndex);
            }
            return null;
        }
        catch { return null; }
    }

    private static ImageSource FromExtractIcon(string file, int index = 0)
    {
        try
        {
            var large = new IntPtr[1];
            var small = new IntPtr[1];
            uint got = ExtractIconExW(file, index, large, small, 1);
            if (got == 0 || large[0] == IntPtr.Zero)
            {
                if (small[0] != IntPtr.Zero) DestroyIcon(small[0]);
                return null;
            }

            var src = Imaging.CreateBitmapSourceFromHIcon(large[0], Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            DestroyIcon(large[0]);
            if (small[0] != IntPtr.Zero) DestroyIcon(small[0]);
            return CleanOpaqueDarkSquare(src);
        }
        catch { return null; }
    }

    private static ImageSource FromShell(string path)
    {
        uint flags = SHGFI_ICON | SHGFI_LARGEICON;
        uint attr;

        if (Directory.Exists(path))
        {
            attr = FILE_ATTRIBUTE_DIRECTORY;
        }
        else if (File.Exists(path))
        {
            attr = FILE_ATTRIBUTE_NORMAL;
        }
        else
        {
            attr = FILE_ATTRIBUTE_NORMAL;
            flags |= SHGFI_USEFILEATTRIBUTES;
        }

        var info = new SHFILEINFO();
        IntPtr res = SHGetFileInfoW(path, attr, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
        if (res == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;

        var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
        src.Freeze();
        DestroyIcon(info.hIcon);
        return CleanOpaqueDarkSquare(src);
    }

    /// <summary>
    /// 不少老图标是「不透明深色方底 + 圆形徽记」（Aimlabs 的 .ico 就是 64×64 深灰方底）。
    /// 在暖纸 / 深色皮肤上直接按原图显示，方底四角会变成一圈廉价黑边。
    /// 这里只针对「四角不透明且深色、边缘主要是底色、四条边中点都被内容碰到」的方形图标，
    /// 用 4×4 超采样的圆形遮罩裁掉外圈方底，保留里面的徽记（圆点、圆环、字母 A 的镂空等）。
    /// 带透明通道的图标、彩色圆角方块图标（微信 / QQ / 网易云）不会命中，原样返回。
    /// </summary>
    private static ImageSource CleanOpaqueDarkSquare(BitmapSource source)
    {
        try
        {
            if (source == null) return source;
            int w = source.PixelWidth, h = source.PixelHeight;
            if (w < 16 || h < 16) return source;

            BitmapSource bgra = source;
            if (source.Format != PixelFormats.Bgra32)
            {
                var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                converted.Freeze();
                bgra = converted;
            }

            int stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);

            // 必须完全不透明；本来就有 alpha 的图标是干净透明图，不要二次加工。
            for (int i = 3; i < px.Length; i += 4)
                if (px[i] != 255) return source;

            static (int b, int g, int r) Rgb(byte[] p, int o) => (p[o], p[o + 1], p[o + 2]);
            static double Lum((int b, int g, int r) c) => 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;

            var corners = new[]
            {
                Rgb(px, 0), Rgb(px, (w - 1) * 4), Rgb(px, (h - 1) * stride), Rgb(px, (h - 1) * stride + (w - 1) * 4),
            };
            foreach (var c in corners)
                if (Lum(c) > 82) return source;

            int bb = 0, bg = 0, br = 0;
            foreach (var c in corners) { bb += c.b; bg += c.g; br += c.r; }
            bb /= 4; bg /= 4; br /= 4;
            foreach (var c in corners)
                if (Math.Max(Math.Abs(c.b - bb), Math.Max(Math.Abs(c.g - bg), Math.Abs(c.r - br))) > 40) return source;

            static bool Near(int b, int g, int r, int bb, int bg, int br, int tol = 30)
                => Math.Max(Math.Abs(b - bb), Math.Max(Math.Abs(g - bg), Math.Abs(r - br))) <= tol;

            int nearBorder = 0, borderTotal = 0;
            for (int x = 0; x < w; x++)
            {
                for (int yy = 0; yy < 2; yy++)
                {
                    int y = yy == 0 ? 0 : h - 1;
                    int o = y * stride + x * 4;
                    if (Near(px[o], px[o + 1], px[o + 2], bb, bg, br)) nearBorder++;
                    borderTotal++;
                }
            }
            for (int y = 1; y < h - 1; y++)
            {
                for (int xx = 0; xx < 2; xx++)
                {
                    int x = xx == 0 ? 0 : w - 1;
                    int o = y * stride + x * 4;
                    if (Near(px[o], px[o + 1], px[o + 2], bb, bg, br)) nearBorder++;
                    borderTotal++;
                }
            }
            double borderBg = (double)nearBorder / borderTotal;
            if (borderBg < 0.45 || borderBg > 0.985) return source;

            // 四条边中点必须不是底色：说明内容确实是一个几乎撑满方框的圆形徽记，而不是深色正方形截图。
            int[] mids = { (0 * stride + (w / 2) * 4), ((h - 1) * stride + (w / 2) * 4), ((h / 2) * stride), ((h / 2) * stride + (w - 1) * 4) };
            foreach (int o in mids)
                if (Near(px[o], px[o + 1], px[o + 2], bb, bg, br, 38)) return source;

            int bright = 0;
            for (int i = 0; i < px.Length; i += 4 * 7)
                if (Lum(Rgb(px, i)) > 95) bright++;
            if (bright * 1.0 / (px.Length / 28) < 0.15) return source;

            // 外圈方底约 2px（64px 图标）；半径取 0.46875 倍短边，把角上的深色方底连根裁掉并保留抗锯齿。
            double cx = w / 2.0, cy = h / 2.0;
            double radius = Math.Min(w, h) * 0.46875;
            double r2 = radius * radius;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < 4; sy++)
                    {
                        for (int sx = 0; sx < 4; sx++)
                        {
                            double dx = x + (sx + 0.5) / 4.0 - cx;
                            double dy = y + (sy + 0.5) / 4.0 - cy;
                            if (dx * dx + dy * dy <= r2) hits++;
                        }
                    }
                    if (hits == 16) continue;
                    int o = y * stride + x * 4;
                    px[o + 3] = (byte)(px[o + 3] * hits / 16);
                }
            }

            var result = BitmapSource.Create(w, h, source.DpiX, source.DpiY, PixelFormats.Bgra32, null, px, stride);
            result.Freeze();
            return result;
        }
        catch
        {
            return source;
        }
    }
}
