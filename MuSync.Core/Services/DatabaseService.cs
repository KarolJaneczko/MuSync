using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MuSync.Core.Contexts;
using MuSync.Shared.Configuration;
using MuSync.Shared.Constants;

namespace MuSync.Core.Services;

public sealed class DatabaseService(
    IOptions<GeneralSettings> generalSettings,
    ILogger<DatabaseService> logger)
{
    /// <summary>
    /// Creates the database file and its schema when they are missing, and returns a context the
    /// caller owns for the rest of its unit of work.
    /// </summary>
    ///
    /// <remarks>
    /// A context per unit of work, built here rather than taken from the container: the application
    /// resolves everything from the root provider, where one context would live as long as the
    /// application and keep every entity it ever tracked.
    /// </remarks>
    public async Task<MuSyncDbContext> OpenAsync(CancellationToken cancellationToken)
    {
        var context = CreateContext(out var path);

        try
        {
            if (await context.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false))
            {
                logger.LogInformation("Created the database {DatabasePath}", path);
            }

            return context;
        }
        catch
        {
            await context.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// <see cref="OpenAsync"/> for the one caller that cannot await: a log call, which can come from any thread
    /// and has to be done when it returns.
    /// </summary>
    public MuSyncDbContext Open()
    {
        var context = CreateContext(out var path);

        try
        {
            if (context.Database.EnsureCreated())
            {
                logger.LogInformation("Created the database {DatabasePath}", path);
            }

            return context;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Pays EF Core's first-use cost on a private in-memory database by running the session path of <see cref="LogService"/>,
    /// so a Run click does not pay it on the UI thread.
    /// </summary>
    public async Task WarmUpAsync()
    {
        try
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync().ConfigureAwait(false);

            await using var context = new MuSyncDbContext(new DbContextOptionsBuilder<MuSyncDbContext>()
                .UseSqlite(connection)
                .Options);

            await context.Database.EnsureCreatedAsync().ConfigureAwait(false);

            var sessionId = await SessionRows.StartAsync(context).ConfigureAwait(false);
            await SessionRows.FinishAsync(context, sessionId, DateTime.UtcNow).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Database warm-up failed: {ex.Message}");
        }
    }

    private MuSyncDbContext CreateContext(out string path)
    {
        path = Path.Combine(generalSettings.Value.MainDataDirectory, AppConstants.Database.FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        return new MuSyncDbContext(new DbContextOptionsBuilder<MuSyncDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder
            {
                DataSource = path,
                DefaultTimeout = AppConstants.Database.LockTimeoutSeconds,
            }.ToString())
            .Options);
    }
}