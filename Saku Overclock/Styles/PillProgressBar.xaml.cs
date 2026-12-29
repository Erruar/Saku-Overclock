using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Saku_Overclock.Helpers;

namespace Saku_Overclock.Styles;

public sealed partial class PillProgressBar : UserControl
{
    private const int DisabledMaximum = -1;

    // Максимальное конечное значение, когда Maximum не задан (NaN).
    // Не сбрасывается при уменьшении Value: шкала адаптируется к пиковому значению.
    private double _observedMaximum;

    // Последнее рассчитанное значение заливки. Используется при изменении размеров контрола.
    private double _progressRatio;

    public PillProgressBar()
    {
        InitializeComponent();
        UpdateVisuals();
    }

    #region Dependency properties

    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(
            nameof(Header),
            typeof(string),
            typeof(PillProgressBar),
            new PropertyMetadata(string.Empty, OnVisualPropertyChanged));

    /// <summary>Основная подпись над значением, например «Реальная мощность».</summary>
    public string? Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(
            nameof(Value),
            typeof(double),
            typeof(PillProgressBar),
            new PropertyMetadata(0d, OnVisualPropertyChanged));

    /// <summary>Текущее отображаемое значение.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public static readonly DependencyProperty UnitProperty =
        DependencyProperty.Register(
            nameof(Unit),
            typeof(string),
            typeof(PillProgressBar),
            new PropertyMetadata("infoPowerUnit/Text".GetLocalized(), OnVisualPropertyChanged));

    /// <summary>Единица измерения, например «Вт», «°C» или «ГБ».</summary>
    public string? Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(
            nameof(Maximum),
            typeof(double),
            typeof(PillProgressBar),
            new PropertyMetadata(double.NaN, OnMaximumChanged));

    /// <summary>
    /// Максимум шкалы.
    /// NaN (значение по умолчанию) — автоматически запоминать наибольшее конечное Value.
    /// -1 — состояние отключения/ошибки.
    /// Любое другое значение — явный максимум.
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
            typeof(PillProgressBar),
            new PropertyMetadata("infoDisabledPrefix/Text".GetLocalized(), OnVisualPropertyChanged));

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
            typeof(PillProgressBar),
            new PropertyMetadata(string.Empty, OnVisualPropertyChanged));

    /// <summary>Необязательная подпись после текущего значения и единицы измерения.</summary>
    public string? ValueLabel
    {
        get => (string)GetValue(ValueLabelProperty);
        set => SetValue(ValueLabelProperty, value);
    }

    public static readonly DependencyProperty MaximumPrefixProperty =
        DependencyProperty.Register(
            nameof(MaximumPrefix),
            typeof(string),
            typeof(PillProgressBar),
            new PropertyMetadata("infoMaximumPrefix/Text".GetLocalized(), OnVisualPropertyChanged));

    /// <summary>Подпись перед максимумом, например «из».</summary>
    public string MaximumPrefix
    {
        get => (string)GetValue(MaximumPrefixProperty);
        set => SetValue(MaximumPrefixProperty, value);
    }

    #endregion

    private static void OnVisualPropertyChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is PillProgressBar control)
            control.UpdateVisuals();
    }

    private static void OnMaximumChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is not PillProgressBar control)
            return;

        // При переключении режима максимума начинаем автоопределение заново.
        control._observedMaximum = 0d;
        control.UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        // DependencyProperty может обновиться до полной инициализации XAML.
        if (HeaderTextBlock is null)
            return;

        HeaderTextBlock.Text = Header ?? string.Empty;
        if ((int)Maximum == DisabledMaximum)
        {
            UnitTextBlockRun.Text = "—";
            ValueTextBlock.Text = string.Empty;
        }
        else
        {
            ValueTextBlock.Text = FormatNumber(Value);
            UnitTextBlockRun.Text = Unit ?? string.Empty;
        }
        
        UnitTextBlock.Visibility = string.IsNullOrEmpty(Unit)
            ? Visibility.Collapsed
            : Visibility.Visible;

        ValueLabelTextBlock.Text = ValueLabel ?? string.Empty;
        ValueLabelTextBlock.Visibility = string.IsNullOrWhiteSpace(ValueLabel)
            ? Visibility.Collapsed
            : Visibility.Visible;

        UpdateMaximumText();

        _progressRatio = CalculateProgressRatio();
        UpdateProgressWidth();
    }

    private void UpdateMaximumText()
    {
        if ((int)Maximum == DisabledMaximum)
        {
            // При отключении используем тот же текстовый блок, что и для максимума.
            MaximumTextBlock.Text = DisabledText ?? string.Empty;
            MaximumTextBlock.Visibility = string.IsNullOrWhiteSpace(DisabledText)
                ? Visibility.Collapsed
                : Visibility.Visible;
            return;
        }

        if (double.IsNaN(Maximum))
        {
            // В автоматическом режиме максимум визуально не показывается.
            MaximumTextBlock.Text = string.Empty;
            MaximumTextBlock.Visibility = Visibility.Collapsed;
            return;
        }

        var prefix = string.IsNullOrWhiteSpace(MaximumPrefix)
            ? string.Empty
            : MaximumPrefix.Trim() + " ";

        var unit = string.IsNullOrWhiteSpace(Unit)
            ? string.Empty
            : " " + Unit;

        MaximumTextBlock.Text = prefix + FormatNumber(Maximum) + unit;
        MaximumTextBlock.Visibility = Visibility.Visible;
    }

    private double CalculateProgressRatio()
    {
        // Бесконечности обрабатываем отдельно от обычной арифметики,
        // чтобы не получить NaN при делении Infinity на Infinity.
        // Для них действует безусловное правило: +Infinity — полная шкала, -Infinity — пустая.
        if (double.IsPositiveInfinity(Value))
            return 1d;

        if (double.IsNegativeInfinity(Value) || double.IsNaN(Value))
            return 0d;

        // -1 означает отключённое состояние: не показываем активную заливку.
        if ((int)Maximum == DisabledMaximum)
            return 0d;

        if (double.IsNaN(Maximum))
        {
            // Автоматический максимум — наибольшее конечное Value за время жизни контрола.
            if (double.IsFinite(Value) && Value > _observedMaximum)
                _observedMaximum = Value;

            if (_observedMaximum <= 0d)
                return 0d;

            return ClampRatio(Value / _observedMaximum);
        }

        // Некорректный отрицательный максимум (кроме специального -1) не даёт заливку.
        if (Maximum < 0d || double.IsNegativeInfinity(Maximum))
            return 0d;

        // При нулевом максимуме положительное значение заполняет шкалу полностью.
        if (Maximum == 0d)
            return Value > 0d ? 1d : 0d;

        // При Maximum = +Infinity конечное значение занимает 0% шкалы.
        if (double.IsPositiveInfinity(Maximum))
            return 0d;

        return ClampRatio(Value / Maximum);
    }

    private static double ClampRatio(double ratio)
    {
        if (double.IsNaN(ratio) || ratio <= 0d)
            return 0d;

        if (ratio >= 1d)
            return 1d;

        return ratio;
    }

    private void UpdateProgressWidth()
    {
        if (ProgressFill is null || TrackGrid is null)
            return;

        var inset = (Thickness)Resources["PillProgressBarFillInset"];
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
        // Заливка пересчитывается при любом изменении доступной ширины.
        UpdateProgressWidth();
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
