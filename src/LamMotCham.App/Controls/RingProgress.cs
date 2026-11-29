using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LamMotCham.App.Controls;

/// <summary>
/// Vòng tiến độ (thiết kế canvas: .ring) — vẽ vòng nền và cung theo phần trăm, chữ ở giữa.
/// Dùng chung (Tổng quan, Dọn dẹp, Bàn giao). Chỉ hiển thị số liệu do ViewModel cung cấp.
/// Kiểu vòng Activity của macOS: rãnh cùng màu nhạt, đầu tròn; khi giá trị đổi thì cung chạy mượt tới giá trị mới.
/// </summary>
public sealed class RingProgress : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingProgress), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnValueChanged));

    /// <summary>Giá trị đang vẽ (chạy dần tới Value). Chỉ để hiển thị, không ảnh hưởng số liệu.</summary>
    private static readonly DependencyProperty ShownProperty = DependencyProperty.Register(
        "Shown", typeof(double), typeof(RingProgress), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(RingProgress), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RingBrushProperty = DependencyProperty.Register(
        nameof(RingBrush), typeof(Brush), typeof(RingProgress),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x34, 0xC7, 0x59)), FrameworkPropertyMetadataOptions.AffectsRender, OnRingBrushChanged));

    private static readonly Brush InkBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1F)));
    private static readonly IEasingFunction Ease = Freeze(new CubicEase { EasingMode = EasingMode.EaseOut });
    private Brush? _trackBrush;
    private Typeface? _face;

    public RingProgress()
    {
        Width = 66;
        Height = 66;
    }

    /// <summary>0–100.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public Brush RingBrush
    {
        get => (Brush)GetValue(RingBrushProperty);
        set => SetValue(RingBrushProperty, value);
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ring = (RingProgress)d;
        var to = Math.Clamp(e.NewValue is double v && !double.IsNaN(v) ? v : 0, 0, 100);
        if (!ring.IsLoaded)
        {
            ring.BeginAnimation(ShownProperty, null);
            ring.SetValue(ShownProperty, to);
            return;
        }

        ring.BeginAnimation(ShownProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(520)) { EasingFunction = Ease });
    }

    private static void OnRingBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((RingProgress)d)._trackBrush = null;

    private Brush Track()
    {
        if (_trackBrush is null)
        {
            var track = RingBrush.CloneCurrentValue();
            track.Opacity = 0.16;
            _trackBrush = Freeze(track);
        }

        return _trackBrush;
    }

    private Typeface Face()
    {
        if (_face is null)
        {
            var family = TryFindResource("UiFont") as FontFamily ?? new FontFamily("Segoe UI");
            _face = new Typeface(family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        }

        return _face;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        const double thickness = 8;
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= thickness * 2)
        {
            return;
        }

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = (size - thickness) / 2;
        drawingContext.DrawEllipse(null, new Pen(Track(), thickness), center, radius, radius);

        var value = Math.Clamp(double.IsNaN((double)GetValue(ShownProperty)) ? 0 : (double)GetValue(ShownProperty), 0, 100);
        if (value >= 99.95)
        {
            drawingContext.DrawEllipse(null, new Pen(RingBrush, thickness), center, radius, radius);
        }
        else if (value > 0)
        {
            var angle = value / 100 * 2 * Math.PI;
            var start = new Point(center.X, center.Y - radius);
            var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
            var figure = new PathFigure { StartPoint = start, IsClosed = false };
            figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, value > 50, SweepDirection.Clockwise, true));
            var geometry = new PathGeometry([figure]);
            drawingContext.DrawGeometry(null, new Pen(RingBrush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geometry);
        }

        if (!string.IsNullOrEmpty(Text))
        {
            var text = new FormattedText(Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face(), size * 0.24, InkBrush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawingContext.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
        }
    }

    private static T Freeze<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
