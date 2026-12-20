using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MuSync.Core.Extensions;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Extensions;
using MuSync.Shared.Configuration;
using MuSync.Shared.Constants;
using MuSync.Shared.Extensions;
using MuSync.Shared.Logging;
using MuSync.Views;

namespace MuSync;

public partial class App
{
    private IHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        IHost host;
        try
        {
            host = _host = CreateHost();
        }
        catch (Exception exception)
        {
            var cause = exception.GetBaseException();
            var message = cause == exception
                ? exception.Message
                : $"{exception.Message}{Environment.NewLine}{Environment.NewLine}{cause.Message}";

            MessageBox.Show(message, AppConstants.AppName, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        base.OnStartup(e);

        host.Services.GetRequiredService<LogService>();
        AppDomain.CurrentDomain.UnhandledException += (_, args) => OnUnhandledException(host, args);

        host.Services.GetRequiredService<MainWindow>().Show();

        var databaseService = host.Services.GetRequiredService<DatabaseService>();
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => _ = Task.Run(databaseService.WarmUpAsync));
        return;


        static void OnUnhandledException(IHost host, UnhandledExceptionEventArgs e)
        {
            var logger = host.Services.GetRequiredService<ILogger<App>>();

            if (e.ExceptionObject is Exception exception)
            {
                logger.LogCritical(exception, "Unhandled exception, the application is terminating");
            }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }

    private static IHost CreateHost()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Configuration
            .AddJsonFile(AppConstants.Settings.FileName, optional: false, reloadOnChange: false)
            .AddJsonFile(AppConstants.Settings.LocalFileName, optional: true, reloadOnChange: false)
            .AddEnvironmentVariables(AppConstants.Settings.EnvironmentPrefix);

        builder.Services.AddSingleton<AppLoggerProvider>();

        builder.Services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Warning);
            logging.AddFilter(AppConstants.AppName, LogLevel.Information);

            logging.AddDebug();
            logging.Services.AddSingleton<ILoggerProvider>(sp => sp.GetRequiredService<AppLoggerProvider>());
        });

        builder.Services.AddSettings<GeneralSettings>();
        builder.Services.AddDatabase();
        builder.Services.AddTidalIntegration();
        builder.Services.AddSingleton<MainWindow>();

        return builder.Build();
    }
}