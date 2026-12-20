using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using MuSync.Core.Services;
using MuSync.Shared.Logging;

namespace MuSync.Views.Functionalities;

public sealed class FunctionalityRunner(
    string functionality,
    Button runButton,
    TextBox logTextBox,
    ILogger logger,
    LogService logService,
    AppLoggerProvider appLoggerProvider)
{
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _run;

    public event Action<bool>? RunningChanged;

    public void SetRunEnabled(bool enabled) => runButton.IsEnabled = enabled;

    public void Cancel() => _ = _cancellationTokenSource?.CancelAsync();

    public async Task StopAsync(TimeSpan timeout)
    {
        if (_cancellationTokenSource is not null)
        {
            await _cancellationTokenSource.CancelAsync();
        }

        if (_run is not null)
        {
            await _run.WaitAsync(timeout);
        }
    }

    public Task RunExclusiveAsync(Func<CancellationToken, Task> action, Func<Task>? afterward = null)
    {
        if (_cancellationTokenSource is not null || !runButton.IsEnabled)
        {
            return Task.CompletedTask;
        }

        return _run = RunCoreAsync(action, afterward);
    }

    private async Task RunCoreAsync(Func<CancellationToken, Task> action, Func<Task>? afterward)
    {
        IAsyncDisposable? session = null;

        try
        {
            _cancellationTokenSource = new CancellationTokenSource();
            ClearLog();

            runButton.IsEnabled = false;
            RunningChanged?.Invoke(true);
            appLoggerProvider.MessageLogged += OnMessageLogged;
            logTextBox.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrollChanged));

            var token = _cancellationTokenSource.Token;
            session = await Task.Run(() => logService.BeginSessionAsync(functionality, token), token);

            await action(token);
        }
        catch (OperationCanceledException) when (_cancellationTokenSource?.IsCancellationRequested == true)
        {
            logger.LogInformation("Canceled");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error");
        }
        finally
        {
            if (session is not null)
            {
                await session.DisposeAsync();
            }

            appLoggerProvider.MessageLogged -= OnMessageLogged;
            logTextBox.RemoveHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrollChanged));
            runButton.IsEnabled = true;
            RunningChanged?.Invoke(false);
            _cancellationTokenSource?.Dispose();
            _cancellationTokenSource = null;

            if (afterward is not null)
            {
                await afterward();
            }
        }
    }

    #region Log box

    private readonly Lock _logGate = new();
    private readonly List<string> _pendingLog = [];
    private bool _flushScheduled;

    // Follows the end of the log until the reader scrolls away from it. Driven by the box's own scroll events and
    // touched on the UI thread only, so a box that is detached (another view shown) keeps what it last knew.
    private bool _following = true;

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e is { ExtentHeightChange: 0, ViewportHeightChange: 0 })
        {
            _following = e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 1;
        }
    }

    private void OnMessageLogged(string message)
    {
        if (logTextBox.Dispatcher.HasShutdownStarted)
        {
            return;
        }

        lock (_logGate)
        {
            _pendingLog.Add($"{DateTime.Now:HH:mm:ss}  {message}");

            if (_flushScheduled)
            {
                return;
            }

            _flushScheduled = true;
        }

        logTextBox.Dispatcher.BeginInvoke(DispatcherPriority.Background, Flush);
    }

    private void Flush()
    {
        string batch;

        lock (_logGate)
        {
            _flushScheduled = false;

            if (_pendingLog.Count == 0)
            {
                return;
            }

            batch = string.Join(Environment.NewLine, _pendingLog) + Environment.NewLine;
            _pendingLog.Clear();
        }

        logTextBox.AppendText(batch);

        if (_following)
        {
            logTextBox.ScrollToEnd();
        }
    }

    private void ClearLog()
    {
        lock (_logGate)
        {
            _pendingLog.Clear();
        }

        logTextBox.Clear();
        _following = true;
    }

    #endregion Log box
}