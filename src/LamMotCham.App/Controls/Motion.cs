using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LamMotCham.App.Controls;

/// <summary>
/// Hiệu ứng chuyển động dùng chung (1.2.1). Chỉ đổi cách hiển thị, không đổi dữ liệu.
/// Tôn trọng tùy chọn "Hiệu ứng động" của Windows: tắt trong Windows thì mọi thứ đổi ngay, không chạy hoạt ảnh.
/// </summary>
public static class Motion
{
    private static readonly IEasingFunction Ease = Freeze(new CubicEase { EasingMode = EasingMode.EaseOut });

    /// <summary>Có chạy hoạt ảnh không: theo cài đặt Windows và card đồ họa (không có tăng tốc phần cứng thì bỏ).</summary>
    public static bool Enabled => SystemParameters.ClientAreaAnimation && (RenderCapability.Tier >> 16) > 0;

    // ── Thanh chạy mượt: thay Value="{Binding …}" bằng c:Motion.Value="{Binding …}" ──

    public static readonly DependencyProperty ValueProperty = DependencyProperty.RegisterAttached(
        "Value", typeof(double), typeof(Motion), new PropertyMetadata(0.0, OnValueChanged));

    public static double GetValue(DependencyObject d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return (double)d.GetValue(ValueProperty);
    }

    public static void SetValue(DependencyObject d, double value)
    {
        ArgumentNullException.ThrowIfNull(d);
        d.SetValue(ValueProperty, value);
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not RangeBase bar)
        {
            return;
        }

        var to = e.NewValue is double v && !double.IsNaN(v) ? Math.Clamp(v, bar.Minimum, bar.Maximum) : bar.Minimum;
        if (!bar.IsLoaded || !Enabled)
        {
            bar.BeginAnimation(RangeBase.ValueProperty, null);
            bar.Value = to;
            return;
        }

        bar.BeginAnimation(RangeBase.ValueProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(360)) { EasingFunction = Ease });
    }

    // ── Xuất hiện mượt cho phần tử trong danh sách: mờ → rõ, trượt lên 8 px, lần lượt từng thẻ ──

    public static readonly DependencyProperty EntranceProperty = DependencyProperty.RegisterAttached(
        "Entrance", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnEntranceChanged));

    public static bool GetEntrance(DependencyObject d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return (bool)d.GetValue(EntranceProperty);
    }

    public static void SetEntrance(DependencyObject d, bool value)
    {
        ArgumentNullException.ThrowIfNull(d);
        d.SetValue(EntranceProperty, value);
    }

    private static void OnEntranceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement fe)
        {
            fe.Loaded -= PlayEntrance;
            if (e.NewValue is true)
            {
                fe.Loaded += PlayEntrance;
            }
        }
    }

    private static void PlayEntrance(object sender, RoutedEventArgs e)
    {
        var fe = (FrameworkElement)sender;
        if (!Enabled)
        {
            return;
        }

        // Lệch nhau 22 ms theo thứ tự trong danh sách (tối đa 10 bước) để thấy các thẻ lần lượt hiện ra.
        var index = 0;
        if (VisualTreeHelper.GetParent(fe) is DependencyObject container && ItemsControl.ItemsControlFromItemContainer(container) is { } list)
        {
            index = Math.Max(0, list.ItemContainerGenerator.IndexFromContainer(container));
        }

        var delay = TimeSpan.FromMilliseconds(Math.Min(index, 10) * 22);
        var total = delay + TimeSpan.FromMilliseconds(220);

        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(delay)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(total), Ease));
        fade.FillBehavior = FillBehavior.Stop;

        var move = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(8, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(8, KeyTime.FromTimeSpan(delay)));
        move.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(total), Ease));

        if (fe.RenderTransform is not TranslateTransform shift || shift.IsFrozen)
        {
            shift = new TranslateTransform();
            fe.RenderTransform = shift;
        }

        fe.BeginAnimation(UIElement.OpacityProperty, fade);
        shift.BeginAnimation(TranslateTransform.YProperty, move);
    }

    // ── Ô chọn trượt trên thanh bên: một khối nền xanh di chuyển tới mục vừa chọn ──
    // Đặt trên ItemsControl chứa các RadioButton: c:Motion.Highlight="{Binding ElementName=NavPill}".

    public static readonly DependencyProperty HighlightProperty = DependencyProperty.RegisterAttached(
        "Highlight", typeof(FrameworkElement), typeof(Motion), new PropertyMetadata(null, OnHighlightChanged));

    public static FrameworkElement? GetHighlight(DependencyObject d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return (FrameworkElement?)d.GetValue(HighlightProperty);
    }

    public static void SetHighlight(DependencyObject d, FrameworkElement? value)
    {
        ArgumentNullException.ThrowIfNull(d);
        d.SetValue(HighlightProperty, value);
    }

    private static readonly DependencyProperty PlacedProperty = DependencyProperty.RegisterAttached(
        "Placed", typeof(bool), typeof(Motion), new PropertyMetadata(false));

    private static void OnHighlightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl list)
        {
            return;
        }

        list.RemoveHandler(ToggleButton.CheckedEvent, (RoutedEventHandler)OnItemChecked);
        list.Loaded -= OnListLayout;
        list.SizeChanged -= OnListSized;
        if (e.NewValue is FrameworkElement)
        {
            list.AddHandler(ToggleButton.CheckedEvent, (RoutedEventHandler)OnItemChecked);
            list.Loaded += OnListLayout;
            list.SizeChanged += OnListSized;
        }
    }

    private static void OnItemChecked(object sender, RoutedEventArgs e) => Schedule((ItemsControl)sender, animate: true);

    private static void OnListLayout(object sender, RoutedEventArgs e) => Schedule((ItemsControl)sender, animate: false);

    private static void OnListSized(object sender, SizeChangedEventArgs e) => Schedule((ItemsControl)sender, animate: false);

    private static void Schedule(ItemsControl list, bool animate) =>
        _ = list.Dispatcher.InvokeAsync(() => Place(list, animate), DispatcherPriority.Loaded);

    /// <summary>Đặt ngay khối chọn vào mục đang chọn, không hoạt ảnh (dùng khi vẽ giao diện ngoài màn hình, ví dụ ảnh chụp kiểm thử).</summary>
    public static void PlaceNow(ItemsControl list)
    {
        ArgumentNullException.ThrowIfNull(list);
        Place(list, animate: false, offscreen: true);
    }

    private static void Place(ItemsControl list, bool animate, bool offscreen = false)
    {
        if (GetHighlight(list) is not { } pill || pill.Parent is not UIElement host || (!offscreen && !list.IsVisible))
        {
            return;
        }

        var selected = FindChecked(list);
        if (selected is null || (!offscreen && !selected.IsVisible))
        {
            pill.Opacity = 0;
            return;
        }

        var top = selected.TransformToAncestor(host).Transform(new Point(0, 0)).Y;
        if (pill.RenderTransform is not TranslateTransform shift || shift.IsFrozen)
        {
            shift = new TranslateTransform();
            pill.RenderTransform = shift;
        }

        pill.Height = selected.ActualHeight;
        var first = !(bool)pill.GetValue(PlacedProperty);
        if (first || !animate || !Enabled)
        {
            shift.BeginAnimation(TranslateTransform.YProperty, null);
            shift.Y = top;
        }
        else
        {
            shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(top, TimeSpan.FromMilliseconds(260)) { EasingFunction = Ease });
        }

        pill.SetValue(PlacedProperty, true);
        pill.Opacity = 1;
    }

    private static ToggleButton? FindChecked(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ToggleButton { IsChecked: true } toggle)
            {
                return toggle;
            }

            if (FindChecked(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static T Freeze<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
