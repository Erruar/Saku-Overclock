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

    // В абсолютном режиме масштаб хранит максимальный модуль значения
    // за всё время жизни экземпляра контрола. Он не сбрасывается при Unloaded.
    private double _allTimeMaximumMagnitude;
    private bool _hasAllTimeMaximum;

    public PillPeakProgressBar()
    {
        InitializeComponent();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ObserveAllTimeMaximum(Value);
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

    /// <summary>Текущее исходное значение, например ток или мощность.</summary>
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

    /// <summary>Единица для максимума и пика в процентном режиме. По умолчанию — A.</summary>
    public string? Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public static readonly DependencyProperty ValueUnitProperty =
        DependencyProperty.Register(
            nameof(ValueUnit),
            typeof(string),
            typeof(PillPeakProgressBar),
            new PropertyMetadata("%", OnValueUnitChanged));

    /// <summary>
    /// Единица основного значения. По умолчанию — %. В абсолютном режиме
    /// эта же единица используется для отображения пика и адаптивного максимума.
    /// </summary>
    public string? ValueUnit
    {
        get => (string)GetValue(ValueUnitProperty);
        set => SetValue(ValueUnitProperty, value);
    }

    public static readonly DependencyProperty ShowPercentageProperty =
        DependencyProperty.Register(
            nameof(ShowPercentage),
            typeof(bool),
            typeof(PillPeakProgressBar),
            new PropertyMetadata(true, OnDisplayModeChanged));

    /// <summary>
    /// True — основное значение и заливка отображаются относительно Maximum в процентах.
    /// False — отображается исходное значение, заливка использует адаптивный максимум модуля Value.
    /// </summary>
    public bool ShowPercentage
    {
        get => (bool)GetValue(ShowPercentageProperty);
        set => SetValue(ShowPercentageProperty, value);
    }

    public static readonly DependencyProperty ShowMaximumProperty =
        DependencyProperty.Register(
            nameof(ShowMaximum),
            typeof(bool),
            typeof(PillPeakProgressBar),
            new PropertyMetadata(true, OnShowMaximumChanged));

    /// <summary>
    /// Показывать ли часть подписи с максимумом. Пик продолжает отображаться независимо от этого свойства.
    /// </summary>
    public bool ShowMaximum
    {
        get => (bool)GetValue(ShowMaximumProperty);
        set => SetValue(ShowMaximumProperty, value);
    }

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(
            nameof(Maximum),
            typeof(double),
            typeof(PillPeakProgressBar),
            new PropertyMetadata(double.NaN, OnMaximumChanged));

    /// <summary>
    /// Явный предел для процентного режима. Значение -1 отключает контрол.
    /// В абсолютном режиме для масштаба используется адаптивный максимум.
    /// </summary>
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

    /// <summary>Необязательная подпись после основного значения.</summary>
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

    /// <summary>Подпись перед пиковым значением, например «пик» или «peak».</summary>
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
        if (dependencyObject is not PillPeakProgressBar control)
            return;

        control.ObserveAllTimeMaximum(control.Value);
        control.UpdateValueAndProgress();

        // В абсолютном режиме адаптивный максимум может измениться прямо сейчас.
        if (!control.ShowPercentage && control.ShowMaximum)
            control.UpdateMaximumText();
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

    private static void OnValueUnitChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is not PillPeakProgressBar control)
            return;

        control.UpdateValueAndProgress();
        control.UpdateMaximumText();
    }

    private static void OnDisplayModeChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is not PillPeakProgressBar control)
            return;

        control.UpdateValueAndProgress();
        control.UpdateMaximumText();
    }

    private static void OnShowMaximumChanged(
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
            UnitTextBlock.Margin = new Thickness(0, -1, 0, 1);
        }
        else if (ShowPercentage)
        {
            ValueTextBlock.Text = FormatPercentage(Value, Maximum);
            UnitTextBlockRun.Text = ValueUnit ?? string.Empty;
            UnitTextBlock.Margin = new Thickness(0, -1, 0, 1);
        }
        else
        {
            ValueTextBlock.Text = FormatSignedValue(Value);
            UnitTextBlockRun.Text = ValueUnit ?? string.Empty;
            UnitTextBlock.Margin = (Thickness)Resources["PillPeakProgressBarValueUnitMargin"];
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

        string maximumText = string.Empty;
        string unitSuffix;
        double peak;
        string peakText;

        if (ShowPercentage)
        {
            unitSuffix = FormatUnitSuffix(Unit);

            // Сохраняем прежнее поведение процентного режима:
            // без корректного явного Maximum подпись максимума не отображается.
            if (ShowMaximum && (double.IsNaN(Maximum) || Maximum < 0d))
            {
                MaximumTextBlock.Text = string.Empty;
                MaximumTextBlock.Visibility = Visibility.Collapsed;
                return;
            }

            if (ShowMaximum)
            {
                maximumText = FormatPrefix(MaximumPrefix) + FormatNumber(Maximum) + unitSuffix;
            }

            peak = GetPeakValue(useMagnitude: false);
            peakText = FormatPrefix(PeakPrefix) + FormatNumber(peak) + unitSuffix;
        }
        else
        {
            unitSuffix = FormatUnitSuffix(ValueUnit);

            if (ShowMaximum && _hasAllTimeMaximum)
            {
                maximumText = FormatPrefix(MaximumPrefix)
                    + FormatNumber(_allTimeMaximumMagnitude)
                    + unitSuffix;
            }

            // Для абсолютных значений выбираем максимальный модуль,
            // но сохраняем знак исходного измерения (+/-).
            peak = GetPeakValue(useMagnitude: true);
            peakText = FormatPrefix(PeakPrefix) + FormatSignedValue(peak) + unitSuffix;
        }

        if (!string.IsNullOrEmpty(maximumText) && !string.IsNullOrEmpty(peakText))
            MaximumTextBlock.Text = maximumText + " · " + peakText;
        else if (!string.IsNullOrEmpty(maximumText))
            MaximumTextBlock.Text = maximumText;
        else
            MaximumTextBlock.Text = peakText;

        MaximumTextBlock.Visibility = string.IsNullOrWhiteSpace(MaximumTextBlock.Text)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private double CalculateProgressRatio()
    {
        if (IsDisabled)
            return 0d;

        if (ShowPercentage)
        {
            if (double.IsNaN(Maximum) || Maximum < 0d)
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

        if (double.IsNaN(Value))
            return 0d;

        if (double.IsInfinity(Value))
            return 1d;

        if (!_hasAllTimeMaximum || _allTimeMaximumMagnitude <= 0d)
            return 0d;

        // В абсолютном режиме направление не влияет на длину заливки.
        return ClampRatio(Math.Abs(Value) / _allTimeMaximumMagnitude);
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

    private double GetPeakValue(bool useMagnitude)
    {
        var hasValue = false;
        var peak = double.NaN;
        var peakMagnitude = double.NegativeInfinity;

        foreach (var sample in _samples)
        {
            if (double.IsNaN(sample))
                continue;

            if (!useMagnitude)
            {
                // Сохраняем прежний алгоритм для VRM: наибольшее signed-значение.
                if (!hasValue || sample > peak)
                {
                    peak = sample;
                    hasValue = true;
                }

                continue;
            }

            var magnitude = Math.Abs(sample);
            if (!hasValue || magnitude > peakMagnitude)
            {
                peak = sample;
                peakMagnitude = magnitude;
                hasValue = true;
            }
        }

        return hasValue ? peak : double.NaN;
    }

    private void ObserveAllTimeMaximum(double value)
    {
        // Не даём бесконечности навсегда обнулить масштаб последующих конечных значений.
        if (!double.IsFinite(value))
            return;

        var magnitude = Math.Abs(value);
        if (!_hasAllTimeMaximum || magnitude > _allTimeMaximumMagnitude)
        {
            _allTimeMaximumMagnitude = magnitude;
            _hasAllTimeMaximum = true;
        }
    }

    private void AddSample(double value)
    {
        _samples.Enqueue(value);

        while (_samples.Count > SampleCapacity)
            _samples.Dequeue();
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        // Окно из 60 измерений начинается заново при каждом появлении контрола.
        // Адаптивный максимум за всё время при этом сохраняется.
        _samples.Clear();
        ObserveAllTimeMaximum(Value);
        AddSample(Value);
        UpdateMaximumText();
        UpdateValueAndProgress();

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
        // Таймер добавляет измерение каждые 300 мс, в том числе если Value не изменился
        // и DependencyProperty callback поэтому не был вызван.
        ObserveAllTimeMaximum(Value);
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

    private static string FormatSignedValue(double value)
    {
        if (double.IsPositiveInfinity(value))
            return "+∞";

        if (double.IsNegativeInfinity(value))
            return "-∞";

        if (double.IsNaN(value))
            return "—";

        var magnitude = Math.Abs(value).ToString("#0.#", CultureInfo.CurrentCulture);

        if (value > 0d)
            return "+" + magnitude;

        if (value < 0d)
            return "-" + magnitude;

        return magnitude;
    }

    private static string FormatPrefix(string? prefix)
    {
        return string.IsNullOrWhiteSpace(prefix)
            ? string.Empty
            : prefix.Trim() + " ";
    }

    private static string FormatUnitSuffix(string? unit)
    {
        return string.IsNullOrWhiteSpace(unit)
            ? string.Empty
            : " " + unit.Trim();
    }
}
