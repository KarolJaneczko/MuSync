using Microsoft.Extensions.Logging;
using MuSync.Core.Entities.Criticals;
using MuSync.Core.Entities.Music.Sessions;
using MuSync.Shared.Logging;

namespace MuSync.Core.Services;

/// <summary>
/// Keeps what the application logs in the database: warnings and errors against the session of the run in
/// progress, criticals on their own.
/// </summary>
///
/// <remarks>
/// Saving a log entry is never allowed to be the reason something else fails: every write swallows its own
/// failure and reports it as a warning, once per session for the entries of a run.
/// Entries logged while no session is open (a view failing between runs) are not kept.
/// </remarks>
public sealed class LogService : IDisposable
{
    [ThreadStatic] private static bool _saving;

    private readonly Lock _gate = new();
    private readonly AppLoggerProvider _appLoggerProvider;
    private readonly DatabaseService _databaseService;
    private readonly ILogger<LogService> _logger;

    private ActiveSession? _active;
    private bool _failureReported;

    public LogService(
        AppLoggerProvider appLoggerProvider,
        DatabaseService databaseService,
        ILogger<LogService> logger)
    {
        _appLoggerProvider = appLoggerProvider;
        _databaseService = databaseService;
        _logger = logger;

        _appLoggerProvider.EntryLogged += OnEntryLogged;
    }

    #region Sessions

    public async Task<IAsyncDisposable?> BeginSessionAsync(
        string functionality,
        CancellationToken cancellationToken)
    {
        ActiveSession? open;

        lock (_gate)
        {
            open = _active;
        }

        if (open is not null)
        {
            _logger.LogWarning(
                "The session of \"{Functionality}\" is still open - warnings and errors of this run are not recorded separately",
                open.Functionality);

            return null;
        }

        try
        {
            await using var database = await _databaseService
                .OpenAsync(cancellationToken)
                .ConfigureAwait(false);

            var sessionId = await SessionRows.StartAsync(database).ConfigureAwait(false);

            var active = new ActiveSession(this, sessionId, functionality);

            lock (_gate)
            {
                _active = active;
                _failureReported = false;
            }

            _logger.LogInformation("Session {SessionId} - warnings and errors are saved to the database", sessionId);

            return active;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(
                ex,
                "Cannot open a session in the database - warnings and errors of this run will not be saved");

            return null;
        }
    }

    private async Task EndSessionAsync(ActiveSession session)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_active, session))
            {
                return;
            }

            _active = null;
        }

        try
        {
            DateTime? finishedAt = DateTime.UtcNow;

            await using var database = await _databaseService.OpenAsync(CancellationToken.None).ConfigureAwait(false);

            await SessionRows.FinishAsync(database, session.Id, finishedAt).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cannot close session {SessionId}", session.Id);
        }
    }

    private sealed class ActiveSession(LogService owner, int id, string functionality) : IAsyncDisposable
    {
        public int Id => id;
        public string Functionality => functionality;

        public ValueTask DisposeAsync() => new(owner.EndSessionAsync(this));
    }

    #endregion Sessions

    #region Entries

    private void OnEntryLogged(LogEntry entry)
    {
        if (_saving)
        {
            return;
        }

        _saving = true;

        try
        {
            if (entry.Level >= LogLevel.Critical)
            {
                SaveCritical(entry);
            }
            else
            {
                SaveToSession(entry);
            }
        }
        finally
        {
            _saving = false;
        }
    }

    private void SaveCritical(LogEntry entry)
    {
        try
        {
            using var database = _databaseService.Open();

            database.Criticals.Add(new Critical
            {
                LoggedAt = entry.Timestamp,
                Source = entry.Category,
                Message = entry.Message,
                Exception = entry.Exception?.ToString(),
            });

            database.SaveChanges();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cannot save the critical error to the database");
        }
    }

    private void SaveToSession(LogEntry entry)
    {
        ActiveSession? active;

        lock (_gate)
        {
            active = _active;
        }

        if (active is null)
        {
            return;
        }

        try
        {
            using var database = _databaseService.Open();

            database.TidalSessions.Add(new TidalSession
            {
                SessionId = active.Id,
                Functionality = active.Functionality,
                Level = entry.Level,
                LoggedAt = entry.Timestamp,
                Message = entry.Message,
                Exception = entry.Exception?.ToString(),
            });

            database.SaveChanges();
        }
        catch (Exception ex)
        {
            bool report;

            lock (_gate)
            {
                report = !_failureReported;
                _failureReported = true;
            }

            if (report)
            {
                _logger.LogWarning(ex, "Cannot save a warning or an error to the database (reported once per run)");
            }
        }
    }

    #endregion Entries

    public void Dispose() => _appLoggerProvider.EntryLogged -= OnEntryLogged;
}