using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Saku_Overclock.Styles;

public sealed partial class PillValueButton : UserControl
{
    public PillValueButton()
    {
        InitializeComponent();
        UpdateHeader();
        UpdateValue();
    }

    #region Dependency properties

    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(
            nameof(Header),
            typeof(string),
            typeof(PillValueButton),
            new PropertyMetadata(null, OnHeaderChanged));

    /// <summary>Необязательная подпись над значением.</summary>
    public string? Header
    {
        get => (string?)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public static readonly DependencyProperty UnitProperty =
        DependencyProperty.Register(
            nameof(Unit),
            typeof(string),
            typeof(PillValueButton),
            new PropertyMetadata(null, OnUnitChanged));

    /// <summary>
    /// Единица измерения (например, %, В, Вт) или отображаемая подпись
    /// при IsSignOnly=true (например, «Авто» или «Выкл»).
    /// </summary>
    public string? Unit
    {
        get => (string?)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(
            nameof(Value),
            typeof(double),
            typeof(PillValueButton),
            new PropertyMetadata(0d, OnValueChanged));

    /// <summary>Числовое значение. NaN отображается как длинное тире.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public static readonly DependencyProperty IsSignOnlyProperty =
        DependencyProperty.Register(
            nameof(IsSignOnly),
            typeof(bool),
            typeof(PillValueButton),
            new PropertyMetadata(false, OnIsSignOnlyChanged));

    /// <summary>
    /// Если true, вместо Value отображается только Unit.
    /// Изменения Value в этом режиме не перерисовывают значение;
    /// изменения Unit по-прежнему отображаются сразу.
    /// </summary>
    public bool IsSignOnly
    {
        get => (bool)GetValue(IsSignOnlyProperty);
        set => SetValue(IsSignOnlyProperty, value);
    }

    #endregion

    private static void OnHeaderChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is PillValueButton control)
            control.UpdateHeader();
    }

    private static void OnUnitChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is PillValueButton control)
            control.UpdateValue();
    }

    private static void OnValueChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is not PillValueButton control)
            return;

        // В режиме IsSignOnly числовое значение намеренно не обновляем.
        if (!control.IsSignOnly)
            control.UpdateValue();
    }

    private static void OnIsSignOnlyChanged(
        DependencyObject dependencyObject,
        DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is PillValueButton control)
            control.UpdateValue();
    }

    private void UpdateHeader()
    {
        if (HeaderTextBlock is null)
            return;

        HeaderTextBlock.Text = Header ?? string.Empty;
        HeaderTextBlock.Visibility = string.IsNullOrWhiteSpace(Header)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void UpdateValue()
    {
        if (ValueTextBlock is null)
            return;

        // Текстовый режим: Unit становится основным значением.
        if (IsSignOnly)
        {
            ValueTextBlock.Text = Unit ?? string.Empty;
            return;
        }

        if (double.IsNaN(Value))
        {
            ValueTextBlock.Text = "—";
            return;
        }

        var formattedValue = FormatNumber(Value);
        var unit = Unit;

        if (string.IsNullOrWhiteSpace(unit))
        {
            ValueTextBlock.Text = formattedValue;
            return;
        }

        // Для %, °C и подобных обозначений пробел не нужен.
        // Для В, Вт, A, GB и прочих единиц используем стандартный пробел.
        var separator = StartsWithoutSpace(unit) ? string.Empty : " ";
        ValueTextBlock.Text = formattedValue + separator + unit;
    }

    private static bool StartsWithoutSpace(string unit)
    {
        var firstCharacter = unit[0];
        return firstCharacter is '%' or '°' or '℃' or 'V' or 'В' or 'A';
    }

    private string FormatNumber(double value)
    {
        if (double.IsPositiveInfinity(value))
            return "+∞";

        if (double.IsNegativeInfinity(value))
            return "-∞";

        if (!string.IsNullOrWhiteSpace(Unit) && StartsWithoutSpace(Unit))
            return value.ToString("#0.##", CultureInfo.CurrentCulture);
        
        return value.ToString("#0.#", CultureInfo.CurrentCulture);
    }
}
