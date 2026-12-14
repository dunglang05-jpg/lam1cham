using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace LamMotCham.App.Converters;

/// <summary>
/// Khóa icon (giống bản thiết kế) → icon vector nét mảnh kiểu macOS (Lucide, xem IconGlyphs.cs).
/// Vector nên sắc nét ở mọi DPI; ảnh được Freeze và dùng chung (cache) nên không tốn RAM khi cuộn.
/// Tham số "white" (khi khóa lấy từ Binding) → glyph trắng, dùng trên ô màu ở thanh bên.
/// </summary>
public sealed class IconConverter : IValueConverter
{
    private const string Fallback = "check";
    private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    public static ImageSource? Get(string? key) => Get(key, white: false);

    /// <summary>
    /// 1.3.0 (QĐ-014): icon màu Fluent Emoji (Microsoft, MIT — Assets/Icons/FluentEmoji-LICENSE.txt) cho nội dung trang.
    /// Icon trắng (thanh bên, trên nút màu) vẫn là nét mảnh.
    /// </summary>
    private static readonly HashSet<string> ColorIcons = new(StringComparer.OrdinalIgnoreCase) { "alert","archive","badge","battery","bolt","broom","camera","chat","clipboard","clock","disk","doc","download","eye","folder","gear","globe","history","home","info","keyboard","laptop","list","listcheck","lock","mic","monitor","pie","plug","puzzle","report","shield","sparkle","speaker","store","trash","user","video","wifi","xcircle" };

    public static ImageSource Get(string? key, bool white)
    {
        if (!white && key is not null && ColorIcons.Contains(key))
        {
            lock (Gate)
            {
                if (!Cache.TryGetValue(key + "|c", out var color))
                {
                    var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                    bitmap.BeginInit();
                    bitmap.UriSource = new Uri("pack://application:,,,/LamMotCham;component/Assets/Icons/" + key.ToLowerInvariant() + ".png", UriKind.Absolute);
                    bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    color = bitmap;
                    Cache[key + "|c"] = color;
                }

                return color;
            }
        }

        var glyph = Resolve(ref key);
        var cacheKey = white ? key + "|w" : key!;
        lock (Gate)
        {
            if (Cache.TryGetValue(cacheKey, out var cached))
            {
                return cached;
            }

            var color = white ? Colors.White : (Color)ColorConverter.ConvertFromString(glyph.Color);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            var pen = new Pen(brush, 2)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };
            pen.Freeze();
            var geometry = Geometry.Parse(glyph.Data);
            geometry.Freeze();

            // Khung trong suốt 24×24 giữ đúng lưới gốc (icon không bị phóng theo đường bao).
            var frame = new RectangleGeometry(new Rect(0, 0, 24, 24));
            frame.Freeze();
            var group = new DrawingGroup();
            group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, frame));
            group.Children.Add(new GeometryDrawing(null, pen, geometry));
            group.Freeze();

            var image = new DrawingImage(group);
            image.Freeze();
            Cache[cacheKey] = image;
            return image;
        }
    }

    /// <summary>Màu đặc trưng của icon (nền ô vuông bo tròn ở thanh bên, giống Cài đặt hệ thống macOS).</summary>
    public static Color GetColor(string? key) => (Color)ColorConverter.ConvertFromString(Resolve(ref key).Color);

    private static IconGlyphs.Glyph Resolve(ref string? key)
    {
        if (string.IsNullOrEmpty(key) || !IconGlyphs.All.TryGetValue(key, out var glyph))
        {
            key = Fallback;
            glyph = IconGlyphs.All[Fallback];
        }

        return glyph;
    }

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string key)
        {
            return Get(key, white: parameter is string p && p == "white");
        }

        return Get(parameter as string, white: false);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Bo tròn hai đầu đúng tỉ lệ cho thanh tiến trình: bán kính = một nửa cạnh ngắn (ActualWidth, ActualHeight).
/// Bán kính quá lớn (vd. 99 trên thanh cao 8 px) làm WPF vẽ hai đầu nhọn như hạt đậu.
/// </summary>
public sealed class PillRadiusConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(values);
        var w = values.Length > 0 && values[0] is double a && !double.IsNaN(a) ? a : 0;
        var h = values.Length > 1 && values[1] is double b && !double.IsNaN(b) ? b : 0;
        return new CornerRadius(Math.Max(0, Math.Min(w, h) / 2));
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Khóa icon → nền màu của ô icon (squircle) trên thanh bên.</summary>
public sealed class IconColorConverter : IValueConverter
{
    private static readonly Dictionary<string, Brush> Cache = new(StringComparer.OrdinalIgnoreCase);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value as string ?? parameter as string ?? string.Empty;
        lock (Cache)
        {
            if (!Cache.TryGetValue(key, out var brush))
            {
                var c = IconConverter.GetColor(key);
                var top = Color.FromRgb((byte)Math.Min(255, c.R + 28), (byte)Math.Min(255, c.G + 28), (byte)Math.Min(255, c.B + 28));
                var gradient = new LinearGradientBrush(top, c, 90);
                gradient.Freeze();
                brush = gradient;
                Cache[key] = brush;
            }

            return brush;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Nền nhạt cho ô biểu tượng (1.3.0): màu của biểu tượng pha 86% trắng.</summary>
public sealed class IconTintConverter : IValueConverter
{
    private static readonly Dictionary<string, Brush> Cache = new(StringComparer.OrdinalIgnoreCase);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value as string ?? parameter as string ?? string.Empty;
        lock (Cache)
        {
            if (!Cache.TryGetValue(key, out var brush))
            {
                var c = IconConverter.GetColor(key);
                static byte Mix(byte v) => (byte)(v + ((255 - v) * 0.86));
                brush = new SolidColorBrush(Color.FromRgb(Mix(c.R), Mix(c.G), Mix(c.B)));
                brush.Freeze();
                Cache[key] = brush;
            }

            return brush;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true → Visible. Tham số "invert" để đảo.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is true;
        if (parameter is string s && s == "invert")
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Chuỗi rỗng, null, hoặc danh sách rỗng → Collapsed. Tham số "invert" để đảo.</summary>
public sealed class EmptyToCollapsedConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var empty = value switch
        {
            null => true,
            string s => string.IsNullOrWhiteSpace(s),
            ICollection c => c.Count == 0,
            IEnumerable e => !e.GetEnumerator().MoveNext(),
            int i => i == 0,
            _ => false,
        };
        if (parameter is string p && p == "invert")
        {
            empty = !empty;
        }

        return empty ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true → <see cref="TrueBrush"/>, ngược lại → <see cref="FalseBrush"/>.</summary>
public sealed class BoolToBrushConverter : IValueConverter
{
    public Brush TrueBrush { get; set; } = Brushes.Transparent;

    public Brush FalseBrush { get; set; } = Brushes.Transparent;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? TrueBrush : FalseBrush;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true → <see cref="TrueText"/>, ngược lại → <see cref="FalseText"/>.</summary>
public sealed class BoolToTextConverter : IValueConverter
{
    public string TrueText { get; set; } = "";

    public string FalseText { get; set; } = "";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? TrueText : FalseText;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Màu dạng "#RRGGBB" (từ Web Admin) → Brush; sai định dạng thì dùng màu xanh mặc định.</summary>
public sealed class HexToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Fallback = Freeze(new SolidColorBrush(Color.FromRgb(0x3B, 0x5B, 0xDB)));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string hex && hex.Length == 7 && hex[0] == '#' &&
            uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            return Freeze(new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)));
        }

        return Fallback;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
