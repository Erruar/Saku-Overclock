using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Saku_Overclock.Helpers;

namespace Saku_Overclock.Styles;

public sealed partial class PillPeakProgressBar : UserControl
{
    private const double DisabledMaximum = -1d;
    private const int SampleCapacity = 60;
    private static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(300);

    private readonly Queue<double> _samples = new(SampleCapacity);

    private DispatcherQueueTimer? _sampleTimer;
    private double _progressRatio;

    public PillPeakProgressBar()
    {
        InitializeComponent();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        UpdateVisuals();
    }

    #region Dependency properties

    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(
            nameof(Header),
            typeof(string),
            typeof(PillPeakProgressBar),
            new PropertyMetadata(string.Empty, OnHeaderChanged));

    /// <summary>Основная подпись над значением.</summary>
    public string? Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(
            nameof(Value),
            typeof(double),
            typeof(PillPeakProgressBar),
            new PropertyMetadata(0d, OnValueChanged));

    /// <summary>Текущее значение в исходных единицах, например амперах.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public static readonly DependencyProperty UnitProperty =
        DependencyProperty.Register(
            nameof(Unit),
            typeof(string),
            typeof(PillPeakProgressBar),
            new PropertyMetadata("A", OnTextPropertyChanged));

    /// <summary>Единица исходного значения и пика. По умолчанию — A.</summary>
    public string? Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(
            nameof(Maximum),
            typeof(double),
            typeof(PillPeakProgressBar),
            new PropertyMetadata(double.NaN, OnMaximumChanged));

    /// <summary>Предел тока, относительно которого рассчитывается процент.</summary>
    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public static readonly DependencyProperty DisabledTextProperty =
        DependencyProperty.Register(
            nameof(DisabledText),
            typeof(string),
            typeof(PillPeakProgressBar),
            new PropertyMetadata("infoDisabledPrefix/Text".GetLocalized(), OnTextPropertyChanged));

    /// <summary>Текст вместо максимума, когда Maximum равен -1.</summary>
    public string? DisabledText
    {
        get => (string)GetValue(DisabledTextProperty);
        set => SetValue(DisabledTextProperty, value);
    }

    public static readonly DependencyProperty ValueLabelProperty =
        DependencyProperty.Register(
            nameof(ValueLabel),
            typeof(string),
            typeof(PillPeakProgressBar),
            new PropertyMetadata(string.Empty, OnValueLabelChanged));

    /// <summary>Необязательная подпись после процента.</summary>
    public string? ValueLabel
    {
        get => (string)GetValue(ValueLabelProperty);
        set => SetValue(ValueLabelProperty, value);
    }

    public static readonly DependencyProperty MaximumPrefixProperty =
        DependencyProperty.Register(
            nameof(MaximumPrefix),
            typeof(string),
            typeof(PillPeakProgressBar),
            new PropertyMetadata("infoMaximumPrefix/Text".GetLocalized(), OnTextPropertyChanged));

    /// <summary>Подпись перед пределом, например «из».</summary>
    public string MaximumPrefix
    {
        get => (string)GetValue(MaximumPrefixProperty);
        set => SetValue(MaximumPrefixProperty, value);
    }

    public static readonly DependencyProperty PeakPrefixProperty =
        DependencyProperty.Register(
            nameof(PeakPrefix),
            typeof(string),
            typeof(PillPeakProgressBar),
            new PropertyMetadata("infoPeakPrefix/Text".GetLocalized(), OnTextPropertyChanged));

    /// <summary>Подпись перед скользящим пиковым значением, например «пик» или «peak».</summary>
    public string PeakPrefix
    {
        get => (string)GetValue(PeakPrefixProperty);
        set => SetValue(PeakPrefixProperty, value);
    }

    #endregion

    #region Dependency property callbacks

    private static void OnHeaderChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is PillPeakProgressBar control && control.HeaderTextBlock is not null)
            control.HeaderTextBlock.Text = control.Header ?? string.Empty;
    }

    private static void OnValueChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is PillPeakProgressBar control)
            control.UpdateValueAndProgress();
    }

    private static void OnMaximumChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is not PillPeakProgressBar control)
            return;

        control.UpdateValueAndProgress();
        control.UpdateMaximumText();
    }

    private static void OnTextPropertyChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is PillPeakProgressBar control)
            control.UpdateMaximumText();
    }

    private static void OnValueLabelChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is PillPeakProgressBar control)
            control.UpdateValueLabel();
    }

    #endregion

    private void UpdateVisuals()
    {
        if (HeaderTextBlock is null)
            return;

        HeaderTextBlock.Text = Header ?? string.Empty;
        UnitTextBlockRun.Text = "%";

        UpdateValueAndProgress();
        UpdateValueLabel();
        UpdateMaximumText();
    }

    private void UpdateValueAndProgress()
    {
        if (ValueTextBlock is null)
            return;

        if (IsDisabled)
        {
            ValueTextBlock.Text = string.Empty;
            UnitTextBlockRun.Text = "—";
        }
        else
        {
            ValueTextBlock.Text = FormatPercentage(Value, Maximum);
            UnitTextBlockRun.Text = "%";
        }

        _progressRatio = CalculateProgressRatio();
        UpdateProgressWidth();
    }

    private void UpdateValueLabel()
    {
        if (ValueLabelTextBlock is null)
            return;

        ValueLabelTextBlock.Text = ValueLabel ?? string.Empty;
        ValueLabelTextBlock.Visibility = string.IsNullOrWhiteSpace(ValueLabel)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void UpdateMaximumText()
    {
        if (MaximumTextBlock is null)
            return;

        if (IsDisabled)
        {
            MaximumTextBlock.Text = DisabledText ?? string.Empty;
            MaximumTextBlock.Visibility = string.IsNullOrWhiteSpace(DisabledText)
                ? Visibility.Collapsed
                : Visibility.Visible;
            return;
        }

        // Без заданного положительного максимума процент вычислить нельзя.
        if (double.IsNaN(Maximum) || Maximum < 0d)
        {
            MaximumTextBlock.Text = string.Empty;
            MaximumTextBlock.Visibility = Visibility.Collapsed;
            return;
        }

        var maximumPrefix = string.IsNullOrWhiteSpace(MaximumPrefix)
            ? string.Empty
            : MaximumPrefix.Trim() + " ";

        var unit = string.IsNullOrWhiteSpace(Unit)
            ? string.Empty
            : " " + Unit;

        var peakPrefix = string.IsNullOrWhiteSpace(PeakPrefix)
            ? string.Empty
            : PeakPrefix.Trim() + " ";

        var peak = GetPeakValue();
        var peakText = " · " + peakPrefix + FormatNumber(peak) + unit;

        MaximumTextBlock.Text = maximumPrefix + FormatNumber(Maximum) + unit + peakText;
        MaximumTextBlock.Visibility = Visibility.Visible;
    }

    private double CalculateProgressRatio()
    {
        if (IsDisabled || double.IsNaN(Maximum) || Maximum < 0d)
            return 0d;

        if (double.IsNaN(Value) || double.IsNegativeInfinity(Value))
            return 0d;

        if (double.IsPositiveInfinity(Value))
            return 1d;

        if (Maximum == 0d)
            return Value > 0d ? 1d : 0d;

        if (double.IsPositiveInfinity(Maximum))
            return 0d;

        return ClampRatio(Value / Maximum);
    }

    private static string FormatPercentage(double value, double maximum)
    {
        if (double.IsNaN(value) || double.IsNaN(maximum) || maximum < 0d)
            return "—";

        if (double.IsPositiveInfinity(value))
            return "+∞";

        if (double.IsNegativeInfinity(value))
            return "-∞";

        double percentage;

        if (maximum == 0d)
        {
            if (value == 0d)
                return "—";

            percentage = value > 0d
                ? double.PositiveInfinity
                : double.NegativeInfinity;
        }
        else
        {
            percentage = value / maximum * 100d;
        }

        if (double.IsPositiveInfinity(percentage))
            return "+∞";

        if (double.IsNegativeInfinity(percentage))
            return "-∞";

        if (double.IsNaN(percentage))
            return "—";

        return Math.Round(percentage, MidpointRounding.AwayFromZero)
            .ToString("0", CultureInfo.CurrentCulture);
    }

    private double GetPeakValue()
    {
        var hasValue = false;
        var peak = double.NegativeInfinity;

        foreach (var sample in _samples)
        {
            if (double.IsNaN(sample))
                continue;

            if (!hasValue || sample > peak)
            {
                peak = sample;
                hasValue = true;
            }
        }

        return hasValue ? peak : double.NaN;
    }

    private void AddSample(double value)
    {
        _samples.Enqueue(value);

        while (_samples.Count > SampleCapacity)
            _samples.Dequeue();
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        // Начинаем новое окно выборки при каждом появлении контрола.
        _samples.Clear();
        AddSample(Value);
        UpdateMaximumText();

        if (_sampleTimer is null)
        {
            var dispatcherQueue = DispatcherQueue.GetForCurrentThread();
            if (dispatcherQueue is null)
                return;

            _sampleTimer = dispatcherQueue.CreateTimer();
            _sampleTimer.Interval = SampleInterval;
            _sampleTimer.IsRepeating = true;
            _sampleTimer.Tick += OnSampleTimerTick;
        }

        _sampleTimer.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        _sampleTimer?.Stop();
    }

    private void OnSampleTimerTick(DispatcherQueueTimer sender, object args)
    {
        // Таймер нужен и для повторяющихся значений: DP callback не срабатывает,
        // если новое значение совпадает с предыдущим.
        AddSample(Value);
        UpdateMaximumText();
    }

    private void UpdateProgressWidth()
    {
        if (ProgressFill is null || TrackGrid is null)
            return;

        var inset = (Thickness)Resources["PillPeakProgressBarFillInset"];
        var availableWidth = TrackGrid.ActualWidth - inset.Left - inset.Right;

        if (!double.IsFinite(availableWidth) || availableWidth <= 0d)
        {
            ProgressFill.Width = 0d;
            return;
        }

        ProgressFill.Width = availableWidth * ClampRatio(_progressRatio);
    }

    private void OnTrackSizeChanged(object sender, SizeChangedEventArgs args)
    {
        UpdateProgressWidth();
    }

    private bool IsDisabled => Maximum == DisabledMaximum;

    private static double ClampRatio(double ratio)
    {
        if (double.IsNaN(ratio) || ratio <= 0d)
            return 0d;

        if (ratio >= 1d)
            return 1d;

        return ratio;
    }

    private static string FormatNumber(double value)
    {
        if (double.IsPositiveInfinity(value))
            return "+∞";

        if (double.IsNegativeInfinity(value))
            return "-∞";

        if (double.IsNaN(value))
            return "—";

        return value.ToString("#0.#", CultureInfo.CurrentCulture);
    }
}
