using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using VirtualKey = Windows.System.VirtualKey;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Saku_Overclock.Helpers;
using VisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace Saku_Overclock.Styles;

public sealed partial class PresetSelector : UserControl
{
    private const double ItemWidth = 127; // Кнопка 115 + отступы 6 + 6

    public static readonly DependencyProperty SelectedItemProperty =
        DependencyProperty.Register(nameof(SelectedItem), typeof(PresetItem), typeof(PresetSelector), new PropertyMetadata(null));

    public static readonly DependencyProperty IsReorderEnabledProperty =
        DependencyProperty.Register(nameof(IsReorderEnabled), typeof(bool), typeof(PresetSelector), new PropertyMetadata(true));

    public static readonly DependencyProperty IsContextMenuEnabledProperty =
        DependencyProperty.Register(nameof(IsContextMenuEnabled), typeof(bool), typeof(PresetSelector), new PropertyMetadata(true));

    public PresetItem? SelectedItem
    {
        get => (PresetItem?)GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    /// <summary>
    ///     Можно ли менять элементы местами перетаскиванием
    /// </summary>
    public bool IsReorderEnabled
    {
        get => (bool)GetValue(IsReorderEnabledProperty);
        set => SetValue(IsReorderEnabledProperty, value);
    }

    /// <summary>
    ///     Показывать ли контекстное меню "Редактировать / Удалить"
    /// </summary>
    public bool IsContextMenuEnabled
    {
        get => (bool)GetValue(IsContextMenuEnabledProperty);
        set => SetValue(IsContextMenuEnabledProperty, value);
    }

    public int SelectedIndex
    {
        get
        {
            for (var index = 0; index < Items.Count; index++)
                if (Items[index].IsSelected)
                    return index;

            return -1;
        }
    }

    public event EventHandler<PresetSelectorChangedEventArgs>? SelectionChanged;
    public event EventHandler<PresetSelectorReorderedEventArgs>? ItemsReordered;
    public event EventHandler<PresetSelectorChangedEventArgs>? EditRequested;
    public event EventHandler<PresetSelectorChangedEventArgs>? DeleteRequested;

    public ObservableCollection<PresetItem> Items { get; } = [];

    private ScrollViewer? _scrollViewer;
    private MenuFlyout? _contextMenu;
    private int _dragStartIndex = -1;
    private PresetItem? _draggedItem;
    private double _scrollTarget;
    private long _lastScrollTick;

    public PresetSelector()
    {
        InitializeComponent();
        Loaded += PresetSelector_Loaded;
        SizeChanged += PresetSelector_SizeChanged;
        PointerEntered += PresetSelector_PointerEntered;
        PointerExited += PresetSelector_PointerExited;

        // ListView сам обрабатывает эти события, поэтому перехватываем их раньше него или вместе с ним
        ItemsList.PreviewKeyDown += ItemsList_PreviewKeyDown;
        ItemsList.AddHandler(DragOverEvent, new DragEventHandler(ItemsList_DragOver), true);
    }

    private void PresetSelector_Loaded(object sender, RoutedEventArgs e) => BringSelectedIntoView();

    private void PresetSelector_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Ширина видимой области кратна ширине элемента, чтобы сбоку не торчал обрезок следующего
        var visibleCount = Math.Max(1, (int)((e.NewSize.Width + 2) / ItemWidth));
        var rest = Math.Max(0, e.NewSize.Width - visibleCount * ItemWidth);
        ItemsList.Margin = new Thickness(0, 0, rest, 0);
    }

    public void Select(PresetItem item)
    {
        foreach (var preset in Items)
            preset.IsSelected = preset == item;

        SelectedItem = item;
    }

    /// <summary>
    ///     Синхронизирует SelectedItem с флагами элементов и прокручивает список к выбранному
    /// </summary>
    public void BringSelectedIntoView()
    {
        SelectedItem = Items.FirstOrDefault(item => item.IsSelected);

        DispatcherQueue.TryEnqueue(() =>
        {
            if (SelectedItem != null && Items.Contains(SelectedItem))
                ItemsList.ScrollIntoView(SelectedItem);
        });
    }

    private void ItemsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not PresetItem item) return;

        Select(item);
        SelectionChanged?.Invoke(this, new PresetSelectorChangedEventArgs(item));
    }

    #region Drag and drop

    private void ItemsList_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        _contextMenu?.Hide();
        _draggedItem = e.Items.FirstOrDefault() as PresetItem;
        _dragStartIndex = _draggedItem != null ? Items.IndexOf(_draggedItem) : -1;
    }

    // Элемент прячется только здесь: в DragItemsStarting копия под курсором ещё не снята и вышла бы пустой
    private void ItemsList_DragOver(object sender, DragEventArgs e)
    {
        if (_draggedItem != null) _draggedItem.IsDragged = true;
    }

    private void ItemsList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        var oldIndex = _dragStartIndex;
        _dragStartIndex = -1;

        // Вызывается и при отмене перетаскивания, элемент нужно вернуть в любом случае
        if (_draggedItem != null) _draggedItem.IsDragged = false;
        _draggedItem = null;

        // ListView уже переставил элемент в Items, остаётся сообщить об этом
        if (oldIndex < 0 || args.Items.FirstOrDefault() is not PresetItem item) return;

        var newIndex = Items.IndexOf(item);
        if (newIndex >= 0 && newIndex != oldIndex)
            ItemsReordered?.Invoke(this, new PresetSelectorReorderedEventArgs(oldIndex, newIndex));
    }

    #endregion

    #region Context menu

    // Правый клик, долгое нажатие на сенсоре и клавиша меню приходят сюда
    private void ItemsList_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (!IsContextMenuEnabled) return;

        var element = args.OriginalSource as DependencyObject;
        while (element != null && element is not ListViewItem)
            element = VisualTreeHelper.GetParent(element);

        if (element is not ListViewItem container ||
            ItemsList.ItemFromContainer(container) is not PresetItem item) return;

        var edit = new MenuFlyoutItem
        {
            Text = "Param_Preset_Edit_Name/Content".GetLocalized(),
            Icon = new FontIcon { Glyph = "\uE70F" }
        };
        edit.Click += (_, _) => EditRequested?.Invoke(this, new PresetSelectorChangedEventArgs(item));

        var delete = new MenuFlyoutItem
        {
            Text = "Delete".GetLocalized(),
            Icon = new FontIcon { Glyph = "\uE74D" }
        };
        delete.Click += (_, _) => DeleteRequested?.Invoke(this, new PresetSelectorChangedEventArgs(item));

        _contextMenu = new MenuFlyout { Items = { edit, delete } };

        if (args.TryGetPosition(container, out var position))
            _contextMenu.ShowAt(container, new FlyoutShowOptions { Position = position });
        else
            _contextMenu.ShowAt(container);

        args.Handled = true;
    }

    // Долгое нажатие перешло в перетаскивание
    private void ItemsList_ContextCanceled(UIElement sender, RoutedEventArgs args) => _contextMenu?.Hide();

    #endregion

    #region Pointer

    private static void SetVisualState(object sender, string state)
    {
        if (sender is not Grid grid || grid.Children[0] is not ToggleButton button) return;

        var prefix = button.IsChecked == true ? "Checked" : string.Empty;
        var name = prefix + state;
        VisualStateManager.GoToState(button, name == "CheckedNormal" ? "Checked" : name, true);
    }

    private void Item_PointerEntered(object sender, PointerRoutedEventArgs e) => SetVisualState(sender, "PointerOver");

    private void Item_PointerExited(object sender, PointerRoutedEventArgs e) => SetVisualState(sender, "Normal");

    private void Item_PointerPressed(object sender, PointerRoutedEventArgs e) => SetVisualState(sender, "Pressed");

    #endregion

    #region Scrolling

    // Колесо мыши листает по горизонтали на один элемент за щелчок
    private void Item_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.IsHorizontalMouseWheel) return;

        e.Handled = ScrollByItems(-properties.MouseWheelDelta / 120.0);
    }

    // Стрелки листают так же, как колесо, а не переносят фокус по элементам
    private void ItemsList_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is not (VirtualKey.Left or VirtualKey.Right)) return;

        ScrollByItems(e.Key == VirtualKey.Left ? -1 : 1);
        e.Handled = true;
    }

    private bool ScrollByItems(double count)
    {
        var scrollViewer = GetScrollViewer();
        if (scrollViewer == null || scrollViewer.ScrollableWidth <= 0) return false;

        // Пока идёт анимация, считаем от прошлой цели, чтобы быстрые щелчки не терялись
        var now = Environment.TickCount64;
        var start = now - _lastScrollTick < 250 ? _scrollTarget : scrollViewer.HorizontalOffset;
        _lastScrollTick = now;

        _scrollTarget = Math.Clamp(start + count * ItemWidth, 0, scrollViewer.ScrollableWidth);
        scrollViewer.ChangeView(_scrollTarget, null, null);
        return true;
    }

    private ScrollViewer? GetScrollViewer() =>
        _scrollViewer ??= Helpers.VisualTreeHelper.FindVisualChildren<ScrollViewer>(ItemsList).FirstOrDefault();

    // Полоса прокрутки видна только пока курсор над списком
    private void PresetSelector_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        ScrollViewer.SetHorizontalScrollBarVisibility(ItemsList, ScrollBarVisibility.Auto);
        DispatcherQueue.TryEnqueue(RaiseScrollBar);
    }

    private void PresetSelector_PointerExited(object sender, PointerRoutedEventArgs e) =>
        ScrollViewer.SetHorizontalScrollBarVisibility(ItemsList, ScrollBarVisibility.Hidden);

    // Кнопки приподняты по Z ради тени, полоса должна быть выше них
    private void RaiseScrollBar()
    {
        var scrollViewer = GetScrollViewer();
        if (scrollViewer == null) return;

        foreach (var scrollBar in Helpers.VisualTreeHelper.FindVisualChildren<ScrollBar>(scrollViewer))
            scrollBar.Translation = new System.Numerics.Vector3(0, 0, 30);
    }

    #endregion
}

public class PresetSelectorChangedEventArgs(PresetItem addedItem) : EventArgs
{
    public PresetItem AddedItem { get; } = addedItem;
}

public class PresetSelectorReorderedEventArgs(int oldIndex, int newIndex) : EventArgs
{
    public int OldIndex { get; } = oldIndex;
    public int NewIndex { get; } = newIndex;
}

public class PresetItem : INotifyPropertyChanged
{
    private string _text = string.Empty;
    private string _description = string.Empty;
    private string _iconGlyph = "\uE783";
    private bool _isSelected;
    private bool _isDragged;

    public string Text
    {
        get => _text;
        set
        {
            SetProperty(ref _text, value);
            OnPropertyChanged(nameof(ToolTip));
        }
    }

    public string Description
    {
        get => _description;
        set
        {
            SetProperty(ref _description, value);
            OnPropertyChanged(nameof(ToolTip));
        }
    }

    public string ToolTip => Description == string.Empty || Description == Text
        ? Text
        : Text + "\n" + Description;

    public string IconGlyph
    {
        get => _iconGlyph;
        set => SetProperty(ref _iconGlyph, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    internal bool IsDragged
    {
        get => _isDragged;
        set
        {
            SetProperty(ref _isDragged, value);
            OnPropertyChanged(nameof(ContentOpacity));
        }
    }

    public double ContentOpacity => _isDragged ? 0 : 1;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Equals(storage, value)) return;
        storage = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}