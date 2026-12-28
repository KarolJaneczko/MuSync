using System.Windows;
using Microsoft.Extensions.Logging;
using MuSync.Core.Services;
using MuSync.Shared.Functionalities;
using MuSync.Shared.Logging;

namespace MuSync.Views.Functionalities;

public partial class FunctionalityView : IFunctionalityView
{
    private const double LogHeightWithBoard = 120;

    private readonly IFunctionality _functionality;
    private readonly ILogger _logger;
    private readonly FunctionalityRunner _runner;
    private readonly Func<Task>? _refreshBoard;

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

        if (functionality is not IDiscographyFunctionality discography)
        {
            return;
        }

        var board = new DiscographyBoardView(discography, logger);
        board.RecheckRequested += id => RecheckFromBoard(discography, board, id);

        _refreshBoard = board.RefreshAsync;

        ShowBoard(board);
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
            await _runner.RunExclusiveAsync(_functionality.RunAsync, _refreshBoard);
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

    private async void RecheckFromBoard(IDiscographyFunctionality discography, DiscographyBoardView board, int tidalDiscographyId)
    {
        try
        {
            await _runner.RunExclusiveAsync(ct => discography.RecheckArtistAsync(tidalDiscographyId, ct), board.RefreshAsync);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error rechecking the artist from board");
        }
    }

    private void ShowBoard(DiscographyBoardView board)
    {
        BoardHost.Content = board;

        BoardRow.Height = new GridLength(1, GridUnitType.Star);
        BoardRule.Visibility = Visibility.Visible;
        LogRow.Height = new GridLength(LogHeightWithBoard);
    }
}