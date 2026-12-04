using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace VideoCompressorApp;

public partial class RangeSlider : UserControl
{
    private bool _isUpdating = false;

    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(RangeSlider),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsArrange, OnPropertyChanged));

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(RangeSlider),
            new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsArrange, OnPropertyChanged));

    public static readonly DependencyProperty SelectionStartProperty =
        DependencyProperty.Register(nameof(SelectionStart), typeof(double), typeof(RangeSlider),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnPropertyChanged));

    public static readonly DependencyProperty SelectionEndProperty =
        DependencyProperty.Register(nameof(SelectionEnd), typeof(double), typeof(RangeSlider),
            new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnPropertyChanged));

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(double), typeof(RangeSlider),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnPropertyChanged));

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double SelectionStart
    {
        get => (double)GetValue(SelectionStartProperty);
        set => SetValue(SelectionStartProperty, value);
    }

    public double SelectionEnd
    {
        get => (double)GetValue(SelectionEndProperty);
        set => SetValue(SelectionEndProperty, value);
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public event EventHandler? PlayheadDragStarted;
    public event EventHandler? PlayheadDragCompleted;
    public event EventHandler<double>? PlayheadSeeked;

    public RangeSlider()
    {
        InitializeComponent();
    }

    private static void OnPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RangeSlider slider)
        {
            slider.UpdateControls();
        }
    }

    private void UserControl_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateControls();
    }

    private void UserControl_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateControls();
    }

    public void UpdateControls()
    {
        if (_isUpdating || !IsLoaded) return;
        _isUpdating = true;

        try
        {
            double width = SliderCanvas.ActualWidth;
            double range = Maximum - Minimum;

            if (width > 0 && range > 0)
            {
                // 左つまみ（Start）の幅: 14
                double startLeft = (SelectionStart - Minimum) / range * (width - 14);
                Canvas.SetLeft(StartThumb, startLeft);

                // 右つまみ（End）の幅: 14
                double endLeft = (SelectionEnd - Minimum) / range * (width - 14);
                Canvas.SetLeft(EndThumb, endLeft);

                // 再生位置ヘッドの幅: 10
                double playheadLeft = (Value - Minimum) / range * (width - 10);
                Canvas.SetLeft(PlayheadThumb, playheadLeft);

                // 選択範囲ハイライトの描画
                ActiveRange.Margin = new Thickness(startLeft + 7, 0, 0, 0);
                ActiveRange.Width = Math.Max(0, endLeft - startLeft);
            }
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private void StartThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        double width = SliderCanvas.ActualWidth;
        double range = Maximum - Minimum;
        if (width <= 14 || range <= 0) return;

        double currentLeft = Canvas.GetLeft(StartThumb);
        double newLeft = Math.Max(0, Math.Min(currentLeft + e.HorizontalChange, Canvas.GetLeft(EndThumb) - 14));
        
        Canvas.SetLeft(StartThumb, newLeft);
        
        double newValue = Minimum + (newLeft / (width - 14)) * range;
        
        _isUpdating = true;
        SelectionStart = newValue;
        
        // 再生ヘッドが選択範囲外に出た場合は開始位置に揃える
        if (Value < SelectionStart)
        {
            Value = SelectionStart;
            PlayheadSeeked?.Invoke(this, Value);
        }
        
        _isUpdating = false;
        UpdateControls();
    }

    private void EndThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        double width = SliderCanvas.ActualWidth;
        double range = Maximum - Minimum;
        if (width <= 14 || range <= 0) return;

        double currentLeft = Canvas.GetLeft(EndThumb);
        double newLeft = Math.Max(Canvas.GetLeft(StartThumb) + 14, Math.Min(currentLeft + e.HorizontalChange, width - 14));
        
        Canvas.SetLeft(EndThumb, newLeft);
        
        double newValue = Minimum + (newLeft / (width - 14)) * range;
        
        _isUpdating = true;
        SelectionEnd = newValue;

        // 再生ヘッドが選択範囲外に出た場合は終了位置に揃える
        if (Value > SelectionEnd)
        {
            Value = SelectionEnd;
            PlayheadSeeked?.Invoke(this, Value);
        }

        _isUpdating = false;
        UpdateControls();
    }

    private void PlayheadThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        double width = SliderCanvas.ActualWidth;
        double range = Maximum - Minimum;
        if (width <= 10 || range <= 0) return;

        double currentLeft = Canvas.GetLeft(PlayheadThumb);
        double newLeft = Math.Max(0, Math.Min(currentLeft + e.HorizontalChange, width - 10));
        
        Canvas.SetLeft(PlayheadThumb, newLeft);
        
        double newValue = Minimum + (newLeft / (width - 10)) * range;
        
        _isUpdating = true;
        Value = newValue;
        _isUpdating = false;
        
        UpdateControls();
        
        PlayheadSeeked?.Invoke(this, Value);
    }

    private void PlayheadThumb_DragStarted(object sender, DragStartedEventArgs e)
    {
        PlayheadDragStarted?.Invoke(this, EventArgs.Empty);
    }

    private void PlayheadThumb_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        PlayheadDragCompleted?.Invoke(this, EventArgs.Empty);
    }
}
