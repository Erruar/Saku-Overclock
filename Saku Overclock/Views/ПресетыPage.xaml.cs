using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Foundation.Metadata;
using Windows.UI.Text;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Saku_Overclock.Contracts.Services;
using Saku_Overclock.Helpers;
using Saku_Overclock.Shared;
using Saku_Overclock.Shared.Contracts;
using Saku_Overclock.Shared.Ipc;
using Saku_Overclock.Shared.Models;
using Saku_Overclock.Shared.Models.PresetSettings;
using Saku_Overclock.Styles;
using Saku_Overclock.ViewModels;
using static Saku_Overclock.Styles.BandCrowdToggle;
using InfoBarSeverity = Microsoft.UI.Xaml.Controls.InfoBarSeverity;
using Task = System.Threading.Tasks.Task;

namespace Saku_Overclock.Views;

public sealed partial class ПресетыPage
{
    private static readonly IAppSettingsService AppSettings = App.GetService<IAppSettingsService>();
    private static readonly IPresetManagerService PresetManager = App.GetService<IPresetManagerService>();
    private static readonly IApplyerGateService Applyer = App.GetService<IApplyerGateService>();
    private static readonly IBackgroundDataReceiver DataUpdater = App.GetService<IBackgroundDataReceiver>();
    private static readonly IOcFinderGateService OcFinder = App.GetService<IOcFinderGateService>();
    private static readonly ICpuGateService Cpu = App.GetService<ICpuGateService>();
    private static readonly ILogger<ПресетыPage> Logger = App.GetService<ILogger<ПресетыPage>>();
    private bool _isLoaded; // Загружена ли корректно страница для применения изменений 
    private bool NotReady => !_isLoaded || _presetChanging || AppSettings.Preset < 0;
    private bool _isApplying;

    private bool
        _presetChanging = true; // Ожидание окончательной смены пресета на другой. Активируется при смене пресета 

    private int _presetIndex; // Выбранный пресет

    private static readonly IAppNotificationService
        NotificationsService = App.GetService<IAppNotificationService>(); // Уведомления приложения

    private string _doubleClickApplyToken = string.Empty;

    public ПресетыPage()
    {
        InitializeComponent();

        DataUpdater.DataUpdated += OnDataUpdated;

        Unloaded += ПресетыPage_Unloaded;
        Loaded += ПресетыPage_Loaded;
    }

    private void ПресетыPage_Unloaded(object sender, RoutedEventArgs e)
    {
        DataUpdater.DataUpdated -= OnDataUpdated;
        Applyer.OnStringSettingsApplied -= OnPresetApplied;
        Applyer.PresetChanged -= PresetChanged;

        Unloaded -= ПресетыPage_Unloaded;
        Loaded -= ПресетыPage_Loaded;
    }

    private async void ПресетыPage_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _presetIndex = AppSettings.Preset;
            _presetChanging = false;
            Applyer.OnStringSettingsApplied += OnPresetApplied;
            Applyer.PresetChanged += PresetChanged;
            SelectedPresetName.Text = "No presets found";
            SelectedPresetDescription.Text = "Create a new ones";

            LoadPresets();
            await CheckPlatformConditions();
            SetCallbacks();

            _isLoaded = true;
        }
        catch (Exception ex)
        {
            Logger.LogError("Presets management page load failed {ex}", ex);
        }
    }

    private PresetCpuSettings CurrentCpuSettings => PresetManager.Presets[_presetIndex].CpuSettings;
    private PresetVrmSettings CurrentVrmSettings => PresetManager.Presets[_presetIndex].VrmSettings;

    private PresetFrequenciesSettings CurrentFrequenciesSettings =>
        PresetManager.Presets[_presetIndex].FrequenciesSettings;

    private PresetSubsystemsSettings CurrentSubsystemsSettings =>
        PresetManager.Presets[_presetIndex].SubsystemsSettings;

    private PresetCurveOptimizerOptions CurrentCurveOptimizerOptions =>
        PresetManager.Presets[_presetIndex].CurveOptimizerOptions;

    private PresetAdvancedCpuModesSettings CurrentCpuModesSettings =>
        PresetManager.Presets[_presetIndex].CpuModesSettings;

    private void SetCallbacks()
    {
        CpuTemp.ValueChanged += val => UpdatePresetSetting(() => CurrentCpuSettings.CpuMaximumTemperature = val);
        GpuTemp.ValueChanged += val =>
            UpdatePresetSetting(() => CurrentCpuSettings.IntegratedGpuMaximumTemperature = val);
        CpuPowerLimit.ValueChanged += val => UpdatePresetSetting(() => CurrentCpuSettings.CpuSustainedPowerLimit = val);
        CpuActualPower.ValueChanged += val => UpdatePresetSetting(() => CurrentCpuSettings.CpuActualPowerLimit = val);
        CpuAveragePower.ValueChanged += val => UpdatePresetSetting(() => CurrentCpuSettings.CpuAveragePowerLimit = val);
        GpuPowerLimit.ValueChanged +=
            val => UpdatePresetSetting(() => CurrentCpuSettings.IntegratedGpuPowerLimit = val);
        CpuTurboSlowTime.ValueChanged += val => UpdatePresetSetting(() => CurrentCpuSettings.CpuBoostTimeSlow = val);
        CpuTurboFastTime.ValueChanged += val => UpdatePresetSetting(() => CurrentCpuSettings.CpuBoostTimeFast = val);
        CpuFreqRestoreTime.ValueChanged +=
            val => UpdatePresetSetting(() => CurrentVrmSettings.VrmCpuFrequencyRestoreTime = val);
        FixedCpuFrequency.ValueChanged +=
            val => UpdatePresetSetting(() => CurrentFrequenciesSettings.CpuFrequency = val);
        if (IsRavenFamily())
            FixedGpuFrequency.ValueChanged += val =>
                UpdatePresetSetting(() => CurrentSubsystemsSettings.MinimumIntegratedGraphicsFrequency = val);
        else if (IsBristolFamily())
            FixedGpuFrequency.ValueChanged += val =>
                UpdatePresetSetting(() =>
                {
                    CurrentSubsystemsSettings.MinimumIntegratedGraphicsFrequency = val;
                    CurrentSubsystemsSettings.MaximumIntegratedGraphicsFrequency = val;
                });
        else
            FixedGpuFrequency.ValueChanged += val =>
                UpdatePresetSetting(() => CurrentFrequenciesSettings.IntegratedGraphicsFrequency = val);

        UndervoltingCpu.ValueChanged += val =>
            UpdatePresetSetting(() => CurrentCurveOptimizerOptions.CpuCurveOptimizerUndervoltingLevel = val);
        UndervoltingGpu.ValueChanged += val =>
            UpdatePresetSetting(() => CurrentCurveOptimizerOptions.IntegratedGpuCurveOptimizerUndervoltingLevel = val);
    }

    private void UpdatePresetSetting(Action assignmentAction)
    {
        if (NotReady) return;

        assignmentAction();

        PresetManager.UpdatePreset(_presetIndex);
    }

    #region JSON and Initialization

    #region Initialization

    private void LoadPresets()
    {
        // Очистить элементы PresetsControl
        PresetsControl.Items.Clear();

        // Пройтись по каждому пресету и добавить их в PresetsControl
        var isOneSelected = false;
        for (var i = 0; i < PresetManager.Presets.Length; i++)
        {
            var preset = PresetManager.Presets[i];
            var isChecked = AppSettings.Preset != -1 && AppSettings.Preset == i &&
                            PresetManager.Presets[AppSettings.Preset].PresetName == preset.PresetName &&
                            PresetManager.Presets[AppSettings.Preset].PresetDesc == preset.PresetDesc &&
                            PresetManager.Presets[AppSettings.Preset].PresetIcon == preset.PresetIcon;

            if (isChecked) isOneSelected = true;


            var presetName = preset.PresetName;
            var presetDesc = preset.PresetDesc;
            if (presetName.Contains("Preset_")) presetName = ГлавнаяPage.TryLocalize(presetName);

            if (presetDesc.Contains("Preset_")) presetDesc = ГлавнаяPage.TryLocalize(presetDesc);

            var toggleButton = new PresetItem
            {
                IsSelected = isChecked,
                IconGlyph = preset.PresetIcon == string.Empty ? "\uE718" : preset.PresetIcon,
                Text = presetName,
                Description = presetDesc != string.Empty ? presetDesc : presetName
            };
            PresetsControl.Items.Add(toggleButton);
        }

        if ((PresetManager.Presets.Length == 0 && AppSettings.Preset != -1) || !isOneSelected)
            AppSettings.Preset = -1;

        foreach (var item in PresetsControl.Items)
            if (item.IsSelected)
            {
                SelectedPresetName.Text = item.Text;

                // Обход отсутствия описания, при помощи записывания имени пресета в описание. Чтобы не отображать два раза одну и ту же строку, описание пресета скрывается (так как его нет)
                SelectedPresetDescription.Text = item.Description != item.Text ? item.Description : string.Empty;
                if (item.Description == item.Text)
                    SelectedPresetDescription.Visibility = Visibility.Collapsed;
                else
                    SelectedPresetDescription.Visibility = Visibility.Visible;
            }

        _presetIndex = AppSettings.Preset;
        PresetsControl.BringSelectedIntoView();
        InitializeCustomPresetSettings(AppSettings.Preset);
    }

    private void InitializeCustomPresetSettings(int index)
    {
        _presetChanging = true;
        if (index > PresetManager.Presets.Length || index < 0)
        {
            _presetChanging = false;
            return;
        }

        try
        {
            var preset = PresetManager.Presets[index];
            var cpu = preset.CpuSettings;
            var vrm = preset.VrmSettings;
            var sub = preset.SubsystemsSettings;
            var co = preset.CurveOptimizerOptions;

            // Температуры
            AdaptiveTemperature.State = preset switch
            {
                _ when cpu.AutomaticTemperatureManagement.IsEnabled => BandCrowdStates.Auto,
                _ when cpu.CpuMaximumTemperature.IsEnabled ||
                       cpu.IntegratedGpuMaximumTemperature.IsEnabled => BandCrowdStates.Manual,
                _ => BandCrowdStates.Off
            };
            CpuTemp.Value = cpu.CpuMaximumTemperature;
            GpuTemp.Value = cpu.IntegratedGpuMaximumTemperature;

            // Лимиты TDP
            CpuPowerLimit.Value = cpu.CpuSustainedPowerLimit;
            CpuActualPower.Value = cpu.CpuActualPowerLimit;
            CpuAveragePower.Value = cpu.CpuAveragePowerLimit;
            GpuPowerLimit.Value = cpu.IntegratedGpuPowerLimit;

            AutoTdp.State = preset switch
            {
                _ when cpu.AutomaticPowerManagement.IsEnabled => BandCrowdStates.Auto,
                _ when cpu.CpuSustainedPowerLimit.IsEnabled ||
                       cpu.CpuActualPowerLimit.IsEnabled ||
                       cpu.CpuAveragePowerLimit.IsEnabled => BandCrowdStates.Manual,
                _ => BandCrowdStates.Off
            };

            // Управление Turbo Boost
            BetterTurbo.State = preset switch
            {
                _ when cpu.AutomaticTurboManagement.IsEnabled => BandCrowdStates.Auto,
                _ when cpu.CpuBoostTimeSlow.IsEnabled ||
                       cpu.CpuBoostTimeFast.IsEnabled => BandCrowdStates.Manual,
                _ => BandCrowdStates.Off
            };

            CpuTurboSlowTime.Value = cpu.CpuBoostTimeSlow;
            CpuTurboFastTime.Value = cpu.CpuBoostTimeFast;
            CpuFreqRestoreTime.Value = vrm.VrmCpuFrequencyRestoreTime;

            // Fix 0.4 GHz 
            CpuFrequency04Fix.State = CurrentCpuModesSettings.CpuFrequency04Fix.IsEnabled
                ? BandCrowdStates.Manual
                : BandCrowdStates.Off;

            // Частота процессора
            FixedCpuFrequency.Value = preset.FrequenciesSettings.CpuFrequency;

            FixedCpuFrequencyToggle.State = preset.FrequenciesSettings.CpuFrequency.IsEnabled
                ? BandCrowdStates.Manual
                : BandCrowdStates.Off;

            // Частота встроенной графики 
            if (IsRavenFamily())
            {
                FixedGpuFrequency.Value = sub.MinimumIntegratedGraphicsFrequency;
            }
            else if (IsBristolFamily())
            {
                if ((int)sub.MinimumIntegratedGraphicsFrequency.Value > 7)
                    sub.MinimumIntegratedGraphicsFrequency.Value = 7;
                if ((int)sub.MaximumIntegratedGraphicsFrequency.Value > 7)
                    sub.MaximumIntegratedGraphicsFrequency.Value = 7;

                FixedGpuFrequency.Minimum = 0;
                FixedGpuFrequency.Maximum = 7;
                FixedGpuFrequency.SliderMaximum = 7;
                FixedGpuFrequency.Value = sub.MinimumIntegratedGraphicsFrequency;
            }
            else
            {
                FixedGpuFrequency.Value = preset.FrequenciesSettings.IntegratedGraphicsFrequency;
            }

            FixedIntegratedGpuFrequency.State = sub.MaximumIntegratedGraphicsFrequency.IsEnabled ||
                                                sub.MinimumIntegratedGraphicsFrequency.IsEnabled ||
                                                preset.FrequenciesSettings.IntegratedGraphicsFrequency.IsEnabled
                ? BandCrowdStates.Manual
                : BandCrowdStates.Off;

            // Андервольтинг
            UndervoltingToggle.State = co switch
            {
                _ when co.AutomaticCurveOptimizerManagement.IsEnabled => BandCrowdStates.Auto,
                _ when co.CpuCurveOptimizerUndervoltingLevel.IsEnabled => BandCrowdStates.Manual,
                _ => BandCrowdStates.Off
            };

            if (UndervoltingToggle.State == BandCrowdStates.Manual)
            {
                UndervoltingCpu.Value = co.CpuCurveOptimizerUndervoltingLevel;
                UndervoltingGpu.Value = co.IntegratedGpuCurveOptimizerUndervoltingLevel;
            }
        }
        catch
        {
            Logger.LogError("Preset contains error. Creating new preset");

            PresetManager.Presets = new Preset[1];
            PresetManager.Presets[0] = new Preset();
            PresetManager.UpdatePreset(0);
        }

        _presetChanging = false;
    }

    private async Task CheckPlatformConditions()
    {
        var coAvailable = await OcFinder.IsUndervoltingAvailableAsync();

        if (coAvailable)
        {
            CurveOptimizerCustomGrid.Visibility = Visibility.Visible;
        }
        else
        {
            UndervoltingToggle.State = BandCrowdStates.Off;
            CurveOptimizerCustomGrid.RemoveFromParent();
            UndervoltingCpu.RemoveFromParent();
            UndervoltingGpu.RemoveFromParent();
        }

        var codenameGeneration = Cpu.GetCodenameGeneration();
        switch (codenameGeneration)
        {
            case CodenameGeneration.Am4V1:
                GpuTemp.RemoveFromParent();
                CpuPowerLimit.RemoveFromParent();
                GpuPowerLimit.RemoveFromParent();
                CpuAveragePower.RemoveFromParent();
                CpuTurboSlowTime.RemoveFromParent();
                CpuTurboFastTime.RemoveFromParent();
                FixedCpuFrequencyGrid.RemoveFromParent();
                FixedCpuFrequency.RemoveFromParent();
                FixedGpuFrequencyGrid.RemoveFromParent();
                FixedGpuFrequency.RemoveFromParent();
                UndervoltingGpu.RemoveFromParent();
                break;
            case CodenameGeneration.Am4V2:
                GpuTemp.RemoveFromParent();
                CpuPowerLimit.RemoveFromParent();
                GpuPowerLimit.RemoveFromParent();
                CpuAveragePower.RemoveFromParent();
                CpuTurboSlowTime.RemoveFromParent();
                CpuTurboFastTime.RemoveFromParent();
                FixedGpuFrequencyGrid.RemoveFromParent();
                FixedGpuFrequency.RemoveFromParent();
                UndervoltingGpu.RemoveFromParent();
                break;
            case CodenameGeneration.Fp4:
                CpuPowerLimit.Text = "Param_CPU_c2_Bristol/Text".GetLocalized();
                CpuPowerLimit.Minimum = 0;
                CpuPowerLimit.SliderMaximum = 125;
                GpuTemp.RemoveFromParent();
                GpuPowerLimit.RemoveFromParent();
                CpuTurboFastTime.RemoveFromParent();
                CpuFrequency04FixText.Text = CpuFrequency04FixText.Text.Replace("0,4", "1,4");
                CpuFrequency04FixDesc.Text = CpuFrequency04FixDesc.Text.Replace("0,4", "1,4");
                FixedCpuFrequencyGrid.RemoveFromParent();
                FixedCpuFrequency.RemoveFromParent();
                FixedGpuFrequency.Text = "Param_ADV_a10_Bristol/Text".GetLocalized();
                break;
            case CodenameGeneration.Fp5:
                GpuTemp.RemoveFromParent();
                GpuPowerLimit.RemoveFromParent();
                FixedCpuFrequencyGrid.RemoveFromParent();
                FixedCpuFrequency.RemoveFromParent();
                break;
        }
    }

    private void OnDataUpdated(object? sender, SensorsInformation info)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            TdpLimitSensorText.Text = $"{info.CpuFastLimit:F0}W";
            TdpValueSensorText.Text = $"{info.CpuFastValue:F0}W";
            CpuFreqSensorText.Text = $"{info.CpuFrequency:F1}GHz";


            if (info.ApuTempValue == 0)
                GpuTempSensorStackPanel.Visibility = Visibility.Collapsed;
            else
                GpuTempSensorText.Text = Math.Round(info.ApuTempValue) + "C";

            CpuTempSensorText.Text = Math.Round(info.CpuTempValue) + "C";
        });
    }

    #endregion

    #endregion

    #region Event Handlers

    #region Additional Functions

    #region Function Helpers

    private static bool IsRavenFamily()
    {
        return Cpu.GetCodenameGeneration() == CodenameGeneration.Fp5;
    }

    private static bool IsBristolFamily()
    {
        return Cpu.GetCodenameGeneration() == CodenameGeneration.Fp4;
    }

    private void TryAdvancedButton_Click(object sender, RoutedEventArgs e)
    {
        var navigationService = App.GetService<INavigationService>();
        navigationService.NavigateTo(typeof(ПараметрыViewModel).FullName!);
    }

    #endregion

    #region Preset Management Dialogs

    private async void AddPresetButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await OpenAddPresetDialogAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError("Add preset failed {ex}", ex);
        }
    }

    private async Task OpenAddPresetDialogAsync()
    {
        var selectedGlyph = "\uE718"; // Значок по умолчанию

        // Кнопка выбора иконки
        var glyphIcon = new FontIcon { Glyph = selectedGlyph };
        var iconButton = new Button
        {
            Height = 60,
            Width = 60,
            CornerRadius = new CornerRadius(16),
            Shadow = (ThemeShadow)Resources["SharedShadow"],
            Translation = new Vector3(0, 0, 14),
            Content = glyphIcon
        };

        // Поля ввода
        var nameBox = new TextBox
        {
            PlaceholderText = "Param_Preset_New_Name_Add/PlaceholderText".GetLocalized(),
            CornerRadius = new CornerRadius(9),
            Text = "Param_UnsignedPreset".GetLocalized(),
            Width = 250,
            Shadow = (ThemeShadow)Resources["SharedShadow"],
            Translation = new Vector3(0, 0, 10)
        };

        var descBox = new TextBox
        {
            PlaceholderText = "Param_Preset_New_Desc_Add/PlaceholderText".GetLocalized(),
            CornerRadius = new CornerRadius(9),
            Width = 250,
            Margin = new Thickness(0, 6, 0, 0),
            Shadow = (ThemeShadow)Resources["SharedShadow"],
            Translation = new Vector3(0, 0, 10)
        };

        // Стек с текст-боксами и кнопкой
        var fieldsPanel = new StackPanel
        {
            Margin = new Thickness(15, 0, 0, 0)
        };
        fieldsPanel.Children.Add(nameBox);
        fieldsPanel.Children.Add(descBox);

        // Панель пустого пресета
        var emptyPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 15
        };
        emptyPanel.Children.Add(iconButton);
        emptyPanel.Children.Add(fieldsPanel);

        // Панель пресета из шаблона: выбор шаблона (умный режим выбран по умолчанию)
        var selector = new PresetSelector
        {
            Height = 115,
            IsReorderEnabled = false,
            IsContextMenuEnabled = false,
            Margin = new Thickness(-7, 0, -18, 0)
        };

        for (var i = 0; i < PresetTemplates.Length; i++)
            selector.Items.Add(new PresetItem
            {
                Text = PresetTemplates[i].NameKey.GetLocalized(),
                IconGlyph = PresetTemplates[i].Icon,
                IsSelected = i == 0
            });

        // Уровень оптимизации: Базовый, Стандартный, Сильный
        var levelCombo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            SelectedIndex = 1,
            CornerRadius = new CornerRadius(9),
            Shadow = (ThemeShadow)Resources["SharedShadow"],
            Translation = new Vector3(0, 0, 10)
        };
        levelCombo.Items.Add(new ComboBoxItem { Content = "Preset_OptimizationLevel_Base/Content".GetLocalized() });
        levelCombo.Items.Add(new ComboBoxItem { Content = "Preset_OptimizationLevel_Average/Content".GetLocalized() });
        levelCombo.Items.Add(new ComboBoxItem { Content = "Preset_OptimizationLevel_Strong/Content".GetLocalized() });

        var templatePanel = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed
        };
        templatePanel.Children.Add(selector);
        templatePanel.Children.Add(new TextBlock
        {
            Text = "Preset_OptimizationLevel/Text".GetLocalized(),
            Margin = new Thickness(0, 8, 0, 0),
        });
        templatePanel.Children.Add(levelCombo);

        // Переключатель режима: Пустой / Из шаблона (взаимоисключающий, всегда активен один)
        var emptyToggle = new ToggleButton
        {
            Content = "Preset_AddMenu_Empty/Text".GetLocalized(),
            CornerRadius = new CornerRadius(16),
            FontSize = 13,
            IsChecked = true,
            Shadow = (ThemeShadow)Resources["SharedShadow"],
            Translation = new Vector3(0, 0, 10)
        };

        var templateToggle = new ToggleButton
        {
            Content = "Preset_AddMenu_Template/Text".GetLocalized(),
            CornerRadius = new CornerRadius(16),
            FontSize = 13,
            Shadow = (ThemeShadow)Resources["SharedShadow"],
            Translation = new Vector3(0, 0, 10)
        };

        RoutedEventHandler emptyToggleHandler = (_, _) =>
        {
            if (emptyToggle.IsChecked != true)
            {
                emptyToggle.IsChecked = true;
                return;
            }

            templateToggle.IsChecked = false;
            emptyPanel.Visibility = Visibility.Visible;
            templatePanel.Visibility = Visibility.Collapsed;
        };

        RoutedEventHandler templateToggleHandler = (_, _) =>
        {
            if (templateToggle.IsChecked != true)
            {
                templateToggle.IsChecked = true;
                return;
            }

            emptyToggle.IsChecked = false;
            emptyPanel.Visibility = Visibility.Collapsed;
            templatePanel.Visibility = Visibility.Visible;
        };

        emptyToggle.Click += emptyToggleHandler;
        templateToggle.Click += templateToggleHandler;

        var modesPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6
        };
        modesPanel.Children.Add(emptyToggle);
        modesPanel.Children.Add(templateToggle);

        // Основная панель
        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(modesPanel);
        content.Children.Add(emptyPanel);
        content.Children.Add(templatePanel);

        // Создаём диалог
        var dialog = new ContentDialog
        {
            Title = "Param_Preset_New_Name/Content".GetLocalized(),
            XamlRoot = XamlRoot,
            CloseButtonText = "CancelThis/Text".GetLocalized(),
            PrimaryButtonText = "Param_Preset_New_Name/Content".GetLocalized(),
            Content = content,
            DefaultButton = ContentDialogButton.Primary
        };

        // Обработчик выбора иконки — обновляем иконку при выборе сразу
        ItemClickEventHandler itemClickHandler = (_, e) =>
        {
            var clickedGlyph = (FontIcon)e.ClickedItem;
            if (clickedGlyph != null)
            {
                selectedGlyph = clickedGlyph.Glyph;
                glyphIcon.Glyph = selectedGlyph;
            }
        };

        RoutedEventHandler clickHandler = (_, _) =>
        {
            // Подписываемся на выбор иконки
            SelectionGrid.ItemClick -= itemClickHandler; // Избегаем дублирования
            SelectionGrid.ItemClick += itemClickHandler;

            SymbolFlyout.ShowAt(iconButton);
        };

        iconButton.Click += clickHandler;

        var result = await dialog.ShowAsync();

        // --- Очистка после диалога ---
        iconButton.Click -= clickHandler;
        SelectionGrid.ItemClick -= itemClickHandler;
        emptyToggle.Click -= emptyToggleHandler;
        templateToggle.Click -= templateToggleHandler;

        if (result != ContentDialogResult.Primary) return;

        if (templateToggle.IsChecked == true)
        {
            var template = PresetTemplates[Math.Max(selector.SelectedIndex, 0)];
            var level = levelCombo.SelectedIndex switch
            {
                0 => OptimizationLevel.Basic,
                2 => OptimizationLevel.Deep,
                _ => OptimizationLevel.Standard
            };

            await AddPresetFromTemplateAsync(template, level);
        }
        else await AddPreset(nameBox.Text, descBox.Text, selectedGlyph);
    }

    private static readonly (PresetType Type, string NameKey, string DescKey, string Icon, bool Adaptive)[]
        PresetTemplates =
        [
            (PresetType.Balance, "Preset_SmartPreset", "Preset_SmartPresetDesc", "\uF4A5", true), // Умный режим
            (PresetType.Min, "Preset_Min", "Preset_Min_Desc/Text", "\uebc0", false), // Минимум
            (PresetType.Eco, "Preset_Eco", "Preset_Eco_Desc/Text", "\uec0a", false), // Эко
            (PresetType.Balance, "Preset_Balance", "Preset_Balance_Desc/Text", "\uec49", false), // Баланс
            (PresetType.Speed, "Preset_Speed", "Preset_Speed_Desc/Text", "\ue945", false), // Скорость
            (PresetType.Max, "Preset_Max", "Preset_Max_Desc/Text", "\uEC4A", false) // Максимум
        ];

    private async Task AddPresetFromTemplateAsync(
        (PresetType Type, string NameKey, string DescKey, string Icon, bool Adaptive) template,
        OptimizationLevel level)
    {
        try
        {
            if (PresetManager.Presets.Length != 0)
            {
                AppSettings.Preset += 1;
                _presetIndex += 1;
            }

            _presetChanging = true;
            await PresetManager.AddPremadePresetAsync(new AddPremadePresetRequest
            {
                Type = template.Type,
                Level = level,
                AdaptiveSmart = template.Adaptive,
                PresetName = template.NameKey,
                PresetDesc = template.DescKey,
                PresetIcon = template.Icon
            });

            _presetChanging = false;
            NotificationsService.ShowNotification("SaveSuccessTitle".GetLocalized(),
                "SaveSuccessDesc".GetLocalized() + " " + template.NameKey.GetLocalized(),
                InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Logger.LogError("Add preset from template failed {ex}", ex);
        }

        LoadPresets();
    }

    private async Task AddPreset(string presetName, string presetDesc, string glyph)
    {
        if (presetName != "")
        {
            try
            {
                if (PresetManager.Presets.Length != 0)
                {
                    AppSettings.Preset += 1;
                    _presetIndex += 1;
                }

                _presetChanging = true;
                await PresetManager.AddPresetAsync(new Preset
                {
                    PresetName = presetName,
                    PresetDesc = presetDesc,
                    PresetIcon = glyph
                });

                _presetChanging = false;
                NotificationsService.ShowNotification("SaveSuccessTitle".GetLocalized(),
                    "SaveSuccessDesc".GetLocalized() + " " + presetName,
                    InfoBarSeverity.Success);
            }
            catch
            {
                // Ignored
            }
        }
        else
        {
            NotificationsService.ShowNotification("Add_Target_Error/Title".GetLocalized(),
                "Add_Target_Error/Subtitle".GetLocalized(),
                InfoBarSeverity.Error);
        }

        LoadPresets();
    }

    private void SavePresetInfo(int index, string presetName, string presetDesc, string glyph)
    {
        try
        {
            if (presetName != "")
            {
                PresetManager.Presets[index].PresetName = presetName;
                PresetManager.Presets[index].PresetDesc = presetDesc;
                PresetManager.Presets[index].PresetIcon = glyph;
                PresetManager.UpdatePreset(index);
                _presetChanging = true;
                LoadPresets();
                _presetChanging = false;
                NotificationsService.ShowNotification("Edit_Target/Title".GetLocalized(),
                    "Edit_Target/Subtitle".GetLocalized() + " " + presetName,
                    InfoBarSeverity.Success);
            }
            else
            {
                NotificationsService.ShowNotification("Edit_Target_Error/Title".GetLocalized(),
                    "Edit_Target_Error/Subtitle".GetLocalized(),
                    InfoBarSeverity.Error);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("Edit preset failed {ex}", ex);
        }
    }

    private async Task DeletePresetAsync(int index)
    {
        try
        {
            var delDialog = new ContentDialog
            {
                Title = "Param_DelPreset_Text".GetLocalized(),
                Content = "Param_DelPreset_Desc".GetLocalized(),
                CloseButtonText = "CancelThis/Text".GetLocalized(),
                PrimaryButtonText = "Delete".GetLocalized(),
                DefaultButton = ContentDialogButton.Close
            };
            // Use this code to associate the dialog to the appropriate AppWindow by setting
            // the dialog's XamlRoot to the same XamlRoot as an element that is already present in the AppWindow.
            if (ApiInformation.IsApiContractPresent("Windows.Foundation.UniversalApiContract", 8))
                delDialog.XamlRoot = XamlRoot;

            var result = await delDialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                if (index < 0 || index >= PresetManager.Presets.Length) return;

                var selected = AppSettings.Preset;
                var countBefore = PresetManager.Presets.Length;

                _presetChanging = true;
                await PresetManager.RemovePresetAsync(index);
                _presetChanging = false;

                if (PresetManager.Presets.Length == countBefore) return;

                // Удалён выбранный - переходим на первый, иначе остаёмся на том же пресете
                if (selected == index) selected = PresetManager.Presets.Length > 0 ? 0 : -1;
                else if (selected > index) selected--;

                AppSettings.Preset = selected;
                _presetIndex = selected;
                _doubleClickApplyToken = string.Empty;

                NotificationsService.ShowNotification("DeleteSuccessTitle".GetLocalized(),
                    "DeleteSuccessDesc".GetLocalized(),
                    InfoBarSeverity.Success);

                LoadPresets();
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("Delete preset failed {ex}", ex);
        }
    }

    private async void EditPresetButton_Click_1(object sender, RoutedEventArgs e) =>
        await EditPresetAsync(_presetIndex);

    private async void PresetsControl_EditRequested(object? sender, PresetSelectorChangedEventArgs e) =>
        await EditPresetAsync(PresetsControl.Items.IndexOf(e.AddedItem));

    private async void PresetsControl_DeleteRequested(object? sender, PresetSelectorChangedEventArgs e) =>
        await DeletePresetAsync(PresetsControl.Items.IndexOf(e.AddedItem));

    private async void PresetsControl_ItemsReordered(object? sender, PresetSelectorReorderedEventArgs e)
    {
        try
        {
            // Выбранный пресет остаётся выбранным, меняется только его индекс
            var selected = PresetsControl.SelectedIndex;
            var selectedId = selected > -1 && AppSettings.Preset > -1
                ? PresetManager.Presets[AppSettings.Preset].PresetId
                : null;

            // Кэш переставляется сразу, до ответа сервиса
            var move = PresetManager.MovePresetAsync(e.OldIndex, e.NewIndex);

            if (selectedId != null)
            {
                AppSettings.Preset = selected;
                _presetIndex = selected;
            }

            _doubleClickApplyToken = string.Empty;

            if (await move) return;

            // Сервис не сохранил порядок - возвращаем как было
            Logger.LogError("Preset reorder was not saved by service");
            await PresetManager.LoadSettingsAsync();
            if (selectedId != null)
                AppSettings.Preset = Array.FindIndex(PresetManager.Presets, p => p.PresetId == selectedId);
            LoadPresets();
        }
        catch (Exception ex)
        {
            Logger.LogError("Preset reorder failed {ex}", ex);
        }
    }

    private async Task EditPresetAsync(int index)
    {
        try
        {
            if (index < 0 || index >= PresetManager.Presets.Length) return;

            var presetName = PresetManager.Presets[index].PresetName;
            var presetDesc = PresetManager.Presets[index].PresetDesc;
            if (presetName.Contains("Preset_")) presetName = ГлавнаяPage.TryLocalize(presetName);

            if (presetDesc.Contains("Preset_")) presetDesc = ГлавнаяPage.TryLocalize(presetDesc);

            await OpenEditPresetDialog_Click(index, presetName, presetDesc,
                PresetManager.Presets[index].PresetIcon);
        }
        catch (Exception ex)
        {
            Logger.LogError("Edit preset failed {ex}", ex);
        }
    }

    private async Task OpenEditPresetDialog_Click(int index, string presetName, string presetDesc, string presetIcon)
    {
        // Создаём элементы интерфейса
        var glyph = new FontIcon { Glyph = presetIcon };
        var iconButton = new Button
        {
            Height = 60,
            Width = 60,
            CornerRadius = new CornerRadius(16),
            Shadow = (ThemeShadow)Resources["SharedShadow"],
            Translation = new Vector3(0, 0, 14),
            Content = glyph
        };

        var nameBox = new TextBox
        {
            Text = presetName,
            MaxLength = 31,
            PlaceholderText = "Param_Preset_New_Name_Add/PlaceholderText".GetLocalized(),
            CornerRadius = new CornerRadius(9),
            Width = 280,
            Shadow = (ThemeShadow)Resources["SharedShadow"],
            Translation = new Vector3(0, 0, 10)
        };

        var descBox = new TextBox
        {
            Text = presetDesc,
            PlaceholderText = "Param_Preset_New_Desc_Add/PlaceholderText".GetLocalized(),
            CornerRadius = new CornerRadius(9),
            MaxLength = 120,
            Width = 280,
            Margin = new Thickness(0, 6, 0, 0),
            Shadow = (ThemeShadow)Resources["SharedShadow"],
            Translation = new Vector3(0, 0, 10)
        };

        var fieldsPanel = new StackPanel();
        fieldsPanel.Children.Add(nameBox);
        fieldsPanel.Children.Add(descBox);

        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 15
        };
        content.Children.Add(iconButton);
        content.Children.Add(fieldsPanel);

        var dialog = new ContentDialog
        {
            Title = "Param_Preset_Edit_Name/Content".GetLocalized(),
            XamlRoot = XamlRoot,
            PrimaryButtonText = "Param_Preset_Edit_Name/Content".GetLocalized(),
            SecondaryButtonText = "Param_Preset_Delete_Preset/Content".GetLocalized(),
            CloseButtonText = "CancelThis/Text".GetLocalized(),
            DefaultButton = ContentDialogButton.Close,
            Content = content
        };

        // --- Обработчики ---

        // Обработчик выбора иконки — обновляем сразу
        ItemClickEventHandler itemClickHandler = (_, e) =>
        {
            var selectedGlyph = (FontIcon)e.ClickedItem;
            if (selectedGlyph == null) return;

            presetIcon = selectedGlyph.Glyph;
            glyph.Glyph = presetIcon;
        };

        RoutedEventHandler clickHandler = (_, _) =>
        {
            // Подписываемся на выбор иконки
            SelectionGrid.ItemClick -= itemClickHandler; // Избегаем дублирования
            SelectionGrid.ItemClick += itemClickHandler;

            SymbolFlyout.ShowAt(iconButton);
        };

        iconButton.Click += clickHandler;

        // Показываем диалог
        var result = await dialog.ShowAsync();

        // --- Очистка после диалога ---
        iconButton.Click -= clickHandler;
        SelectionGrid.ItemClick -= itemClickHandler;

        // --- Логика результата ---
        if (result == ContentDialogResult.Primary)
            SavePresetInfo(index, nameBox.Text, descBox.Text, presetIcon);
        else if (result == ContentDialogResult.Secondary) await DeletePresetAsync(index);
    }

    private async void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await OpenExportDialogAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError("Export preset failed {ex}", ex);
        }
    }

    private async void ImportButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await OpenImportDialogAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError("Import preset failed {ex}", ex);
        }
    }

    private async Task OpenExportDialogAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "Preset_ExportTitle".GetLocalized(),
            XamlRoot = XamlRoot,
            CloseButtonText = "CancelThis/Text".GetLocalized(),
            PrimaryButtonText = "Preset_Export/Text".GetLocalized(),
            DefaultButton = ContentDialogButton.Primary
        };

        var listView = new ListView
        {
            MaxHeight = 300,
            Margin = new Thickness(0, 10, 0, 10)
        };

        for (var i = 0; i < PresetManager.Presets.Length; i++)
            try
            {
                var preset = PresetManager.Presets[i];
                var presetName = preset.PresetName;
                if (presetName.Contains("Preset_")) presetName = ГлавнаяPage.TryLocalize(presetName);
                var checkBox = new CheckBox
                {
                    Content = presetName,
                    Tag = i,
                    IsChecked = true
                };
                listView.Items.Add(checkBox);
            }
            catch (Exception ex)
            {
                Logger.LogError("Export preset dialog failed {ex} \nfor preset {i}", ex, i);
            }

        var stackPanel = new StackPanel { Spacing = 10 };
        stackPanel.Children.Add(listView);

        var buttonStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        var selectAllBtn = new Button { Content = "SelectAll/Text".GetLocalized() };
        selectAllBtn.Click += (_, _) =>
        {
            foreach (var t in listView.Items) ((CheckBox)t).IsChecked = true;
        };

        buttonStack.Children.Add(selectAllBtn);
        stackPanel.Children.Add(buttonStack);

        dialog.Content = stackPanel;

        var result = await dialog.ShowAsync();

        if (result == ContentDialogResult.Primary)
        {
            var selectedIndices = listView.Items.Cast<CheckBox>()
                .Where(cb => cb.IsChecked == true)
                .Select(cb => (int)cb.Tag)
                .ToArray();

            if (selectedIndices.Length == 0) return;

            var ofn = new OpenFileName
            {
                structSize = Marshal.SizeOf<OpenFileName>(),
                filter = "JSON files (*.json)\0*.json\0All files (*.*)\0*.*\0",
                file = new string(new char[256]),
                fileTitle = new string(new char[64]),
                title = "Preset_ExportTitle".GetLocalized(),
                defExt = "json"
            };
            ofn.maxFile = ofn.file.Length;
            ofn.maxFileTitle = ofn.fileTitle.Length;

            if (OpenFileDialog.GetOpenFileNameApi(ofn))
            {
                var fullPath = Path.GetFullPath(ofn.file.TrimEnd('\0'));
                var folder = Path.GetDirectoryName(fullPath);
                var fileName = Path.GetFileName(fullPath);

                try
                {
                    if (folder != null)
                    {
                        if (selectedIndices.Length == PresetManager.Presets.Length)
                            await PresetManager.ExportAllPresetsAsync(folder, fileName);
                        else
                            await PresetManager.ExportPresetsAsync(selectedIndices, folder, fileName);
                        NotificationsService.ShowNotification("Preset_ExportSuccess".GetLocalized(), string.Empty,
                            InfoBarSeverity.Success);
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError("Export preset dialog failed {ex}", ex);
                }
            }
        }
    }

    private async Task OpenImportDialogAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "Preset_ImportTitle".GetLocalized(),
            XamlRoot = XamlRoot,
            CloseButtonText = "CancelThis/Text".GetLocalized(),
            PrimaryButtonText = "Preset_Import/Text".GetLocalized(),
            DefaultButton = ContentDialogButton.Primary
        };

        var rootPanel = new StackPanel { Spacing = 12, Margin = new Thickness(0, 10, 0, 10) };

        var instruction = new TextBlock
        {
            Text = "Preset_ImportModeSelect".GetLocalized(),
            FontWeight = new FontWeight(600)
        };
        rootPanel.Children.Add(instruction);

        var modeSelector = new RadioButtons { HorizontalAlignment = HorizontalAlignment.Stretch };
        var rbAppend = new RadioButton { Content = "Preset_ImportModeAppend".GetLocalized(), IsChecked = true };
        var rbReplace = new RadioButton { Content = "Preset_ImportModeReplace".GetLocalized() };
        modeSelector.Items.Add(rbAppend);
        modeSelector.Items.Add(rbReplace);
        rootPanel.Children.Add(modeSelector);

        dialog.Content = rootPanel;

        var result = await dialog.ShowAsync();

        if (result == ContentDialogResult.Primary)
        {
            var ofn = new OpenFileName
            {
                structSize = Marshal.SizeOf<OpenFileName>(),
                filter = "JSON files (*.json)\0*.json\0All files (*.*)\0*.*\0",
                file = new string(new char[256]),
                fileTitle = new string(new char[64]),
                title = "Preset_ImportOpenFile".GetLocalized(),
                defExt = "json"
            };
            ofn.maxFile = ofn.file.Length;
            ofn.maxFileTitle = ofn.fileTitle.Length;

            if (OpenFileDialog.GetOpenFileNameApi(ofn))
            {
                var fullPath = Path.GetFullPath(ofn.file.TrimEnd('\0'));
                var folder = Path.GetDirectoryName(fullPath)!;
                var fileName = Path.GetFileName(fullPath);
                var append = rbAppend.IsChecked ?? true;

                try
                {
                    await PresetManager.ImportPresetsAsync(folder, fileName, append);
                    LoadPresets();
                    NotificationsService.ShowNotification("Preset_ImportSuccess".GetLocalized(), string.Empty,
                        InfoBarSeverity.Success);
                }
                catch (Exception ex)
                {
                    Logger.LogError("Import preset dialog failed {ex}", ex);
                }
            }
        }
    }

    #endregion

    #endregion

    #endregion

    #region Preset Settings Events

    private void PresetsControl_SelectionChanged(object sender, PresetSelectorChangedEventArgs? e)
    {
        try
        {
            var selectedItem = (sender as PresetSelector)?.SelectedItem;

            if (selectedItem == null) return;

            SelectedPresetName.Text = selectedItem.Text;

            // Обход отсутствия описания, при помощи записывания имени пресета в описание. Чтобы не отображать два раза одну и ту же строку, описание пресета скрывается (так как его нет)
            SelectedPresetDescription.Text = selectedItem.Description != selectedItem.Text
                ? selectedItem.Description
                : string.Empty;

            if (e != null)
            {
                if (_doubleClickApplyToken == SelectedPresetName.Text + SelectedPresetDescription.Text +
                    PresetsControl.SelectedIndex)
                    ApplyButton_Click(null, null);

                _doubleClickApplyToken = SelectedPresetName.Text + SelectedPresetDescription.Text +
                                         PresetsControl.SelectedIndex;
            }

            if (selectedItem.Description == selectedItem.Text)
            {
                SelectedPresetName.FontSize = 16;
                SelectedPresetDescription.Visibility = Visibility.Collapsed;
            }
            else
            {
                SelectedPresetName.FontSize = 14;
                SelectedPresetDescription.Visibility = Visibility.Visible;
            }


            PresetSettingsBeginnerView.Margin = new Thickness(0, 0, 0, 0);

            EditPresetButton.Visibility = Visibility.Visible;

            var selectedIndex = PresetsControl.SelectedIndex;
            if (selectedIndex > -1 && selectedIndex < PresetManager.Presets.Length)
                AppSettings.Preset = selectedIndex;

            _presetIndex = AppSettings.Preset;
            InitializeCustomPresetSettings(_presetIndex);
        }
        catch (Exception ex)
        {
            Logger.LogError("PresetsControl selection failed {ex}", ex);
        }
    }

    private void PresetChanged(Preset preset)
    {
        var targetIndex = Array.FindIndex(PresetManager.Presets, p => p.PresetId.Equals(preset.PresetId));
        if (targetIndex < 0) return;

        _presetChanging = true;
        AppSettings.Preset = targetIndex;

        _presetIndex = targetIndex;
        if (PresetsControl.Items.Count > targetIndex)
        {
            PresetsControl.Select(PresetsControl.Items[targetIndex]);
            PresetsControl.BringSelectedIntoView();
        }

        _presetChanging = false;
    }

    private async void OnPresetApplied(string result)
    {
        try
        {
            var timer = 1000;
            if (result != string.Empty) timer *= result.Split('\n').Length + 1;

            DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    ApplyTeach.Target = ApplyButton;
                    ApplyTeach.Title = result != string.Empty
                        ? "Apply_Warn".GetLocalized()
                        : "Apply_Success".GetLocalized();
                    ApplyTeach.Subtitle = result != string.Empty ? "Apply_Warn_Desc".GetLocalized() + result : "";
                    ApplyTeach.IconSource = new SymbolIconSource
                        { Symbol = result != string.Empty ? Symbol.ReportHacked : Symbol.Accept };
                    ApplyTeach.IsOpen = true;

                    var infoSet = result != string.Empty ? InfoBarSeverity.Warning : InfoBarSeverity.Success;
                    NotificationsService.ShowNotification(ApplyTeach.Title,
                        ApplyTeach.Subtitle + (result != string.Empty ? "DELETEUNAVAILABLE" : ""),
                        infoSet,
                        true);
                }
                catch (Exception ex)
                {
                    Logger.LogError("Failed to show preset apply tooltip {ex}", ex);
                }
            });

            await Task.Delay(result != string.Empty ? timer : 3000);

            DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    if (ApplyTeach != null) ApplyTeach.IsOpen = false;
                }
                catch (Exception ex)
                {
                    Logger.LogError("Failed to close preset applied tooltip {ex}", ex);
                }
            });
        }
        catch (Exception e)
        {
            Logger.LogError("Failed to show preset apply tooltip {ex}", e);
        }
    }

    private async void ApplyButton_Click(object? sender, RoutedEventArgs? e)
    {
        try
        {
            if (_isApplying) return;
            _isApplying = true;

            if (_presetIndex > -1 && _presetIndex < PresetManager.Presets.Length)
            {
                var requiredPreset = PresetManager.Presets[_presetIndex];
                AppSettings.Preset = _presetIndex;
                await Applyer.ApplyPreset(requiredPreset, true);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError("Failed to apply preset {ex}", ex);
        }
        finally
        {
            _isApplying = false;
        }
    }

    private void AdaptiveTemperature_OnClick(BandCrowdStates state)
    {
        if (NotReady) return;

        CurrentCpuSettings.AutomaticTemperatureManagement.IsEnabled = false;
        switch (state)
        {
            case BandCrowdStates.Off:
                CurrentCpuSettings.CpuMaximumTemperature.IsEnabled = false;
                CurrentCpuSettings.IntegratedGpuMaximumTemperature.IsEnabled = false;
                break;
            case BandCrowdStates.Auto:
                CurrentCpuSettings.AutomaticTemperatureManagement.IsEnabled = true;
                CurrentCpuSettings.CpuMaximumTemperature.IsEnabled =
                    false; // will be ignored and auto calculated in Oc Finder
                break;
            case BandCrowdStates.Manual:
                CurrentCpuSettings.CpuMaximumTemperature.IsEnabled = true;
                CpuTemp.Value = null;
                CpuTemp.Value = CurrentCpuSettings.CpuMaximumTemperature;
                break;
        }

        PresetManager.UpdatePreset(_presetIndex);
    }

    private void AutoTdp_OnClick(BandCrowdStates state)
    {
        if (NotReady) return;

        CurrentCpuSettings.AutomaticPowerManagement.IsEnabled = false;
        switch (state)
        {
            case BandCrowdStates.Off:
                CurrentCpuSettings.CpuActualPowerLimit.IsEnabled = false;
                CurrentCpuSettings.CpuAveragePowerLimit.IsEnabled = false;
                CurrentCpuSettings.CpuSustainedPowerLimit.IsEnabled = false;
                CurrentCpuSettings.IntegratedGpuPowerLimit.IsEnabled = false;
                break;
            case BandCrowdStates.Auto:
                CurrentCpuSettings.AutomaticPowerManagement.IsEnabled = true;
                break;
            case BandCrowdStates.Manual:
                CurrentCpuSettings.CpuSustainedPowerLimit.IsEnabled = true;
                CpuPowerLimit.Value = null;
                CpuPowerLimit.Value = CurrentCpuSettings.CpuSustainedPowerLimit;
                break;
        }

        PresetManager.UpdatePreset(_presetIndex);
    }

    private void BetterTurbo_OnClick(BandCrowdStates state)
    {
        if (NotReady) return;

        CurrentCpuSettings.AutomaticTurboManagement.IsEnabled = false;
        switch (state)
        {
            case BandCrowdStates.Off:
                CurrentCpuSettings.CpuBoostTimeSlow.IsEnabled = false;
                CurrentCpuSettings.CpuBoostTimeFast.IsEnabled = false;
                CurrentVrmSettings.VrmCpuFrequencyRestoreTime.IsEnabled = false;
                break;
            case BandCrowdStates.Auto:
                CurrentCpuSettings.AutomaticTurboManagement.IsEnabled = true;
                break;
            case BandCrowdStates.Manual:
                CurrentCpuSettings.CpuBoostTimeSlow.IsEnabled = true;
                CpuTurboSlowTime.Value = null;
                CpuTurboSlowTime.Value = CurrentCpuSettings.CpuBoostTimeSlow;
                break;
        }

        PresetManager.UpdatePreset(_presetIndex);
    }

    private void FixedCpuFrequencyToggle_OnClick(BandCrowdStates state)
    {
        if (NotReady) return;

        switch (state)
        {
            case BandCrowdStates.Off:
                CurrentFrequenciesSettings.CpuFrequency.IsEnabled = false;
                break;
            case BandCrowdStates.Manual:
                CurrentFrequenciesSettings.CpuFrequency.IsEnabled = true;
                FixedCpuFrequency.Value = null;
                FixedCpuFrequency.Value = CurrentFrequenciesSettings.CpuFrequency;
                break;
        }

        PresetManager.UpdatePreset(_presetIndex);
    }

    private void FixedIntegratedGpuFrequency_OnClick(BandCrowdStates state)
    {
        if (NotReady) return;

        switch (state)
        {
            case BandCrowdStates.Off:
                if (IsRavenFamily() || IsBristolFamily())
                    CurrentSubsystemsSettings.MinimumIntegratedGraphicsFrequency.IsEnabled = false;
                else
                    CurrentFrequenciesSettings.IntegratedGraphicsFrequency.IsEnabled = false;

                break;
            case BandCrowdStates.Manual:
                if (IsRavenFamily())
                {
                    CurrentSubsystemsSettings.MinimumIntegratedGraphicsFrequency.IsEnabled = true;
                    FixedGpuFrequency.Value = null;
                    FixedGpuFrequency.Value = CurrentSubsystemsSettings.MinimumIntegratedGraphicsFrequency;
                }
                else if (IsBristolFamily())
                {
                    CurrentSubsystemsSettings.MinimumIntegratedGraphicsFrequency.IsEnabled = true;
                    FixedGpuFrequency.Value = null;
                    if (CurrentSubsystemsSettings.MinimumIntegratedGraphicsFrequency.Value > 7)
                        CurrentSubsystemsSettings.MinimumIntegratedGraphicsFrequency.Value = 7;

                    FixedGpuFrequency.Value = CurrentSubsystemsSettings.MinimumIntegratedGraphicsFrequency;
                }
                else
                {
                    CurrentFrequenciesSettings.IntegratedGraphicsFrequency.IsEnabled = true;
                    FixedGpuFrequency.Value = null;
                    FixedGpuFrequency.Value = CurrentFrequenciesSettings.IntegratedGraphicsFrequency;
                }

                break;
        }

        PresetManager.UpdatePreset(_presetIndex);
    }

    private void UndervoltingToggle_OnClick(BandCrowdStates state)
    {
        if (NotReady) return;

        CurrentCurveOptimizerOptions.AutomaticCurveOptimizerManagement.IsEnabled = false;
        switch (state)
        {
            case BandCrowdStates.Off:
                CurrentCurveOptimizerOptions.CpuCurveOptimizerUndervoltingLevel.IsEnabled = false;
                CurrentCurveOptimizerOptions.IntegratedGpuCurveOptimizerUndervoltingLevel.IsEnabled = false;
                break;
            case BandCrowdStates.Auto:
                CurrentCurveOptimizerOptions.AutomaticCurveOptimizerManagement.IsEnabled = true;
                break;
            case BandCrowdStates.Manual:
                CurrentCurveOptimizerOptions.CpuCurveOptimizerUndervoltingLevel.IsEnabled = true;
                UndervoltingCpu.Value = null;
                UndervoltingCpu.Value = CurrentCurveOptimizerOptions.CpuCurveOptimizerUndervoltingLevel;
                break;
        }

        PresetManager.UpdatePreset(_presetIndex);
    }

    private void CpuFrequency04Fix_OnClick(BandCrowdStates state)
    {
        if (NotReady) return;

        CurrentCpuModesSettings.CpuFrequency04Fix.IsEnabled = state == BandCrowdStates.Manual;
        CurrentCpuModesSettings.CpuFrequency04Fix.Value = state == BandCrowdStates.Manual ? 1 : 0;
        PresetManager.UpdatePreset(_presetIndex);
    }

    #endregion
}