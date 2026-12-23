using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using LamMotCham.App.Converters;

namespace LamMotCham.App.Controls;

/// <summary>
/// Icon nét mảnh dùng trong nút: vẽ theo màu chữ của nút (trắng trên nút xanh, xám khi nút mờ),
/// thay vì màu riêng của icon — icon xanh lá/tím trên nền xanh dương gần như không nhìn thấy.
/// </summary>
public sealed class GlyphIcon : FrameworkElement
{
    /// <summary>Lưới gốc của bộ icon (Lucide).</summary>
    private const double Grid = 24;

    public static readonly DependencyProperty KeyProperty = DependencyProperty.Register(
        nameof(Key), typeof(string), typeof(GlyphIcon), new FrameworkPropertyMetadata("check", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(GlyphIcon),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public GlyphIcon()
    {
        Width = 16;
        Height = 16;
        VerticalAlignment = VerticalAlignment.Center;
    }

    /// <summary>Khóa icon trong IconGlyphs, ví dụ "download".</summary>
    public string Key
    {
        get => (string)GetValue(KeyProperty);
        set => SetValue(KeyProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0 || Key is not { } key || !IconGlyphs.All.TryGetValue(key, out var glyph))
        {
            return;
        }

        var pen = new Pen(Foreground, 2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        drawingContext.PushTransform(new ScaleTransform(size / Grid, size / Grid));
        drawingContext.DrawGeometry(null, pen, Geometry.Parse(glyph.Data));
        drawingContext.Pop();
    }
}
