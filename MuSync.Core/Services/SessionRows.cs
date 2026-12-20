using Microsoft.EntityFrameworkCore;
using MuSync.Core.Contexts;
using MuSync.Core.Entities.Music.Sessions;

namespace MuSync.Core.Services;

/// <summary>
/// The two writes of a session row, shared by <see cref="LogService"/> and the warm-up in
/// <see cref="DatabaseService.WarmUpAsync"/>, so the warm-up pays the first-use cost of exactly the statements a Run
/// click runs.
/// </summary>
internal static class SessionRows
{
    public static async Task<int> StartAsync(MuSyncDbContext database)
    {
        var session = new MusicSession { StartedAt = DateTime.UtcNow };
        database.MusicSessions.Add(session);
        await database.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);

        return session.Id;
    }

    /// <remarks>
    /// <paramref name="finishedAt"/> is taken by the caller before it opens the database, which can wait out a locked
    /// file. It stays a parameter: <c>DateTime.UtcNow</c> inside the lambda would be translated to SQLite's own clock.
    /// </remarks>
    public static Task FinishAsync(MuSyncDbContext database, int sessionId, DateTime? finishedAt) =>
        database.MusicSessions
            .Where(entry => entry.Id == sessionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.FinishedAt, finishedAt));
}
