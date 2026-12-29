using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using MuSync.Core.Services;
using MuSync.Shared.Functionalities;
using MuSync.Shared.Logging;
using MuSync.Views.Functionalities;

namespace MuSync.Views;

public partial class MainWindow
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    private const double InitialWidthRatio = 0.8;
    private const double InitialHeightRatio = 0.7;
    private const double MinimumSizeRatio = 0.45;

    private readonly ILogger<MainWindow> _logger;
    private readonly List<IFunctionalityView> _views = [];

    private bool _shutdownCompleted;

    public MainWindow(
        ILogger<MainWindow> logger,
        IEnumerable<IFunctionality> functionalities,
        ILoggerFactory loggerFactory,
        LogService logService,
        AppLoggerProvider appLoggerProvider)
    {
        _logger = logger;

        InitializeComponent();
        SizeToScreen();

        foreach (var functionality in functionalities)
        {
            var view = new FunctionalityView(
                functionality,
                loggerFactory.CreateLogger<FunctionalityView>(),
                logService,
                appLoggerProvider);

            Register(view);

            var button = new Button { Content = functionality.Name };
            button.Click += (_, _) => ShowFunctionality(view);
            MenuButtons.Children.Add(button);
        }

        _logger.LogInformation("Ready");
    }

    #region App operations

    private async Task ShutdownAsync()
    {
        _logger.LogInformation("Closing the window. Cancelling the current tasks");

        try
        {
            foreach (var view in _views)
            {
                await view.StopAsync(ShutdownTimeout);
            }

            _logger.LogInformation("Tasks shut down correctly");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while closing the window");
        }
        finally
        {
            _shutdownCompleted = true;
            await Dispatcher.InvokeAsync(Close, DispatcherPriority.Normal);
        }
    }

    #endregion App operations

    #region Overrides

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);

        if (e.Cancel)
        {
            return;
        }

        if (_shutdownCompleted)
        {
            return;
        }

        e.Cancel = true;
        _ = ShutdownAsync();
    }

    #endregion Overrides

    #region Sidebar navigation

    private void Register(IFunctionalityView view)
    {
        _views.Add(view);

        view.RunningChanged += running =>
        {
            TaskbarItemInfo.ProgressState = running ? TaskbarItemProgressState.Indeterminate : TaskbarItemProgressState.None;

            foreach (var other in _views.Where(other => !ReferenceEquals(other, view)))
            {
                other.SetRunEnabled(!running);
            }
        };
    }

    private void ShowFunctionality(UIElement view)
    {
        if (ReferenceEquals(FunctionalityHost.Content, view))
        {
            return;
        }

        FunctionalityHost.Content = view;

        PlaceholderTextBlock.FadeOut();
        FunctionalityHost.SlideIn(fromY: 12);
    }

    #endregion Sidebar navigation

    #region Window size

    private void SizeToScreen()
    {
        var workArea = SystemParameters.WorkArea;

        Width = workArea.Width * InitialWidthRatio;
        Height = workArea.Height * InitialHeightRatio;
        MinWidth = workArea.Width * MinimumSizeRatio;
        MinHeight = workArea.Height * MinimumSizeRatio;

        Left = workArea.Left + (workArea.Width - Width) / 2;
        Top = workArea.Top + (workArea.Height - Height) / 2;
    }

    #endregion Window size
}