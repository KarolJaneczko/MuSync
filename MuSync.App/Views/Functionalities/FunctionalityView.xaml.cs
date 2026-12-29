using System.Windows;
using Microsoft.Extensions.Logging;
using MuSync.Core.Services;
using MuSync.Shared.Functionalities;
using MuSync.Shared.Logging;

namespace MuSync.Views.Functionalities;

public partial class FunctionalityView : IFunctionalityView
{
    private readonly IFunctionality _functionality;
    private readonly ILogger _logger;
    private readonly FunctionalityRunner _runner;

    public FunctionalityView(
        IFunctionality functionality,
        ILogger logger,
        LogService logService,
        AppLoggerProvider appLoggerProvider)
    {
        _functionality = functionality;
        _logger = logger;

        InitializeComponent();

        HeadlineTextBlock.Text = functionality.Name;
        OptionsItemsControl.ItemsSource = functionality.Options;

        _runner = new FunctionalityRunner(functionality.Name, RunButton, LogTextBox, logger, logService, appLoggerProvider);
        _runner.RunningChanged += running => CancelButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        _runner.RunningChanged += running => OptionsItemsControl.IsEnabled = !running;
    }

    #region View operations

    public event Action<bool>? RunningChanged
    {
        add => _runner.RunningChanged += value;
        remove => _runner.RunningChanged -= value;
    }

    public void SetRunEnabled(bool enabled) => _runner.SetRunEnabled(enabled);

    public Task StopAsync(TimeSpan timeout) => _runner.StopAsync(timeout);

    #endregion View operations

    private async void RunButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _runner.RunExclusiveAsync(_functionality.RunAsync);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while running the synchronization");
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _runner.Cancel();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while canceling the run");
        }
    }
}