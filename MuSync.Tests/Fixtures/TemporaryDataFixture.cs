using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MuSync.Core.Services;
using MuSync.Shared.Configuration;
using MuSync.Shared.Constants;

namespace MuSync.Tests.Fixtures;

public sealed class TemporaryDataFixture : IDisposable
{
    private int _created;

    public TemporaryDataFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "MuSync.Tests", $"{Guid.NewGuid():N}-data");

        if (Root.Contains("MuSync-Cache", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The test data directory must not be the app's data directory: {Root}");
        }

        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public TestDatabase CreateDatabase()
    {
        var directory = Path.Combine(Root, $"database-{Interlocked.Increment(ref _created)}");
        var service = new DatabaseService(
            Options.Create(new GeneralSettings { MainDataDirectory = directory }),
            NullLogger<DatabaseService>.Instance);

        return new TestDatabase(service, Path.Combine(directory, AppConstants.Database.FileName));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

public sealed record TestDatabase(DatabaseService Service, string FilePath);
