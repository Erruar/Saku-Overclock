using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.EventLog;
using Microsoft.UI.Xaml;
using Saku_Overclock.Activation;
using Saku_Overclock.Contracts.Services;
using Saku_Overclock.Helpers;
using Saku_Overclock.Models;
using Saku_Overclock.Services;
using Saku_Overclock.Shared;
using Saku_Overclock.Shared.Contracts;
using Saku_Overclock.ViewModels;
using Saku_Overclock.Views;
using WinRT.Interop;
using UIElement = Microsoft.UI.Xaml.UIElement;

namespace Saku_Overclock;

// To learn more about WinUI 3, see https://docs.microsoft.com/windows/apps/winui/winui3/.
public partial class App
{
    // The .NET Generic Host provides dependency injection, configuration, logging, and other services.
    // https://docs.microsoft.com/dotnet/core/extensions/generic-host
    // https://docs.microsoft.com/dotnet/core/extensions/dependency-injection
    // https://docs.microsoft.com/dotnet/core/extensions/configuration
    // https://docs.microsoft.com/dotnet/core/extensions/logging
    private IHost? Host { get; }

    public static T GetService<T>()
        where T : class
    {
        try
        {
            if ((Current as App)!.Host!.Services.GetService(typeof(T)) is not T service)
                throw new ArgumentException(
                    $"{typeof(T)} needs to be registered in ConfigureServices within App.xaml.cs.");

            return service;
        }
        catch (Exception ex)
        {
            HandleCriticalError(new InvalidOperationException(
                $"Unable to get service {typeof(T).Name}", ex));
            Current.Exit();
            throw;
        }
    }

    public static IntPtr Hwnd => WindowNative.GetWindowHandle(MainWindow);

    public static WindowEx MainWindow { get; } = new MainWindow();

    public static UIElement? AppTitlebar { get; set; }
    
    private static ILogger<App>? _logger = NullLogger<App>.Instance;
    
    public App()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        InitializeComponent();

        CheckForSecondInstance();

        try
        {
            Host = Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder().UseContentRoot(AppContext.BaseDirectory)
                .ConfigureLogging(logging =>
                {
                    logging.ClearProviders();
                    logging.SetMinimumLevel(LogLevel.Information);
                    logging.AddEventLog(new EventLogSettings
                    {
                        SourceName = "Saku Overclock",
                        LogName = "Application"
                    });
                })
                .ConfigureServices((context, services) =>
                {
                    // Default Activation Handler
                    services.AddTransient<ActivationHandler<LaunchActivatedEventArgs>, DefaultActivationHandler>();
                    // Other Activation Handlers
                    services.AddTransient<IActivationHandler, AppNotificationActivationHandler>();
                    // Services
                    services.AddSingleton<IpcConnectionService>();
                    services.AddSingleton<IAppNotificationService, AppNotificationService>();
                    services.AddSingleton<ILocalThemeSettingsService, LocalThemeSettingsService>();
                    services.AddSingleton<CoreGatewayService>();
                    services.AddSingleton<ICpuGateService>(sp => sp.GetRequiredService<CoreGatewayService>());
                    services.AddSingleton<IPstateGateService>(sp => sp.GetRequiredService<CoreGatewayService>());
                    services.AddSingleton<IApplyerGateService>(sp => sp.GetRequiredService<CoreGatewayService>());
                    services.AddSingleton<IOcFinderGateService>(sp => sp.GetRequiredService<CoreGatewayService>());
                    services.AddSingleton<IBackgroundDataReceiver, BackgroundDataReceiver>();
                    services.AddSingleton<IRawSharedMemoryReaderService, RawSharedMemoryReaderService>();
                    services.AddSingleton<IFileService, LocalFileService>();
                    services.AddSingleton<IPackagedOverlayStarterService, PackagedOverlayStarterService>();
                    services.AddSingleton<IAppSettingsService, AppSettingsService>();
                    services.AddSingleton<IPresetManagerService, PresetManagerService>();
                    services.AddSingleton<IPowerMonSettingsService, PowerMonSettingsService>();
                    services.AddSingleton<INotifyIconsService, NotifyIconsService>();
                    services.AddSingleton<IUpdateCheckerService, UpdateCheckerService>();
                    services.AddSingleton<INotesWriterService, NotesWriterService>();
                    services.AddSingleton<ITrayMenuService, TrayMenuService>();
                    services.AddSingleton<IWindowStateManagerService, WindowStateManagerService>();
                    services.AddSingleton<IRtssSettingsService, RtssSettingsService>();
                    services.AddSingleton<IThemeSelectorService, ThemeSelectorService>();
                    services.AddTransient<INavigationViewService, NavigationViewService>();
                    services.AddSingleton<IActivationService, ActivationService>();
                    services.AddSingleton<IPageService, PageService>();
                    services.AddSingleton<INavigationService, NavigationService>();
                    // Views and ViewModels
                    services.AddTransient<SettingsViewModel>();
                    services.AddTransient<SettingsPage>();
                    services.AddTransient<ИнформацияViewModel>();
                    services.AddTransient<ИнформацияPage>();
                    services.AddTransient<ПараметрыViewModel>();
                    services.AddTransient<ПараметрыPage>();
                    services.AddTransient<ПресетыViewModel>();
                    services.AddTransient<ПресетыPage>();
                    services.AddTransient<ГлавнаяViewModel>();
                    services.AddTransient<ГлавнаяPage>();
                    services.AddTransient<ShellPage>();
                    services.AddTransient<ShellViewModel>();
                    services.AddTransient<ОбновлениеPage>();
                    services.AddTransient<ОбновлениеViewModel>();
                    services.AddTransient<ОбучениеPage>();
                    services.AddTransient<ОбучениеViewModel>();
                    services.AddTransient<УправлениеТемамиPage>();
                    services.AddTransient<УправлениеТемамиViewModel>();
                    services.AddTransient<ПрименениеPage>();
                    services.AddTransient<ПрименениеViewModel>();
                    // Configuration
                    services.Configure<LocalSettingsOptions>(
                        context.Configuration.GetSection(nameof(LocalSettingsOptions)));
                }).Build();
            GetService<IAppNotificationService>().Initialize();
        }
        catch (Exception ex)
        {
            HandleCriticalError(ex);
            Current.Exit();
        }

        UnhandledException += (_, e) => { HandleCriticalError(e.Exception); };
    }

    #region JSON and Initialization

    protected async override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            base.OnLaunched(args);
            // TODO: add notification setting to app settings
            /*GetService<IAppNotificationService>().Show(string.Format("AppNotificationSamplePayload".GetLocalized(),
                AppContext.BaseDirectory));*/

            await GetService<IActivationService>().ActivateAsync(args);
            
            _logger = Host!.Services.GetRequiredService<ILogger<App>>();

            await Task.Delay(1500);
            await Task.Run(() =>
            {
                SetPriorityClass(Process.GetCurrentProcess().Handle, /*NORMAL_PRIORITY_CLASS*/0x20);
            });
        }
        catch (Exception e)
        {
            await LogHelper.LogError(e);
        }
    }

    private static void HandleCriticalError(Exception ex)
    {
        if (_logger is not null)
            _logger.LogCritical(ex, "A critical application error occurred.");
        else Debug.WriteLine(ex);
    }
    
    /// <summary>
    ///     Проверка на отсутствие других запущенных экземпляров приложения
    /// </summary>
    private static void CheckForSecondInstance()
    {
        var currentProcess = Process.GetCurrentProcess();
        var anotherProcess = Process.GetProcesses()
            .FirstOrDefault(p => p.ProcessName == currentProcess.ProcessName && p.Id != currentProcess.Id);

        // Если открыто ещё одно окно приложения
        if (anotherProcess != null)
        {
            var hWnd = ActivationInvokeHandler.FindMainWindowHwnd(null, "Saku Overclock");
            ActivationInvokeHandler.BringToFrontWindow(anotherProcess.MainWindowHandle);
            ActivationInvokeHandler.ChangeAllWindowState(hWnd, 5);
            ActivationInvokeHandler.ChangeWindowState(hWnd, 5);
            ActivationInvokeHandler.SwitchToMainWindow(hWnd, true);
            Current.Exit();
        }
    }

    /// <summary>
    ///     Фикс запуска в "режиме эффективности" на Windows 11
    /// </summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetPriorityClass(IntPtr hProcess, uint dwPriorityClass);

    #endregion
}