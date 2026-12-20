using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.Logging;
using MuSync.Shared.Functionalities;

namespace MuSync.Views.Functionalities;

public partial class DiscographyBoardView
{
    private readonly IDiscographyFunctionality _functionality;
    private readonly ILogger _logger;

    public DiscographyBoardView(IDiscographyFunctionality functionality, ILogger logger)
    {
        _functionality = functionality;
        _logger = logger;

        InitializeComponent();

        Loaded += async (_, _) => await RefreshAsync();
    }

    public event Action<int>? RecheckRequested;

    public async Task RefreshAsync()
    {
        try
        {
            var board = await _functionality.GetBoardAsync(CancellationToken.None);

            UncheckedItemsControl.ItemsSource = board.ToCheck;
            UpToDateItemsControl.ItemsSource = board.UpToDate;
            UpdatedItemsControl.ItemsSource = board.Updated;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading the discography board");
        }
    }

    private async void MarkCheckedButton_Click(object sender, RoutedEventArgs e)
    {
        DiscographyBoardRow? row = null;

        try
        {
            row = ((FrameworkElement)sender).DataContext as DiscographyBoardRow;
            if (row == null)
            {
                return;
            }

            await _functionality.MarkCheckedAsync(row.TidalDiscographyId, CancellationToken.None);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error marking {ArtistName} as checked", row?.Name ?? "(null)");
        }
    }

    private void UpdatedRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2)
        {
            return;
        }

        if (((FrameworkElement)sender).DataContext is not DiscographyBoardRow row)
        {
            return;
        }

        RecheckRequested?.Invoke(row.TidalDiscographyId);
    }
}