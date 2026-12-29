using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MuSync.Core.Contexts;
using MuSync.Core.Entities.Music.Histories;
using MuSync.Core.Entities.Music.Playlists;
using MuSync.Core.Entities.Music.Songs;
using MuSync.Core.Entities.Synchronizations;
using MuSync.Core.Enums;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Models.Music;
using SongKey = (string ResourceType, string TidalId);

namespace MuSync.Integrations.Tidal.Services.Playlists;

public sealed class TidalPlaylistsWriter(
    DatabaseService databaseService,
    ILogger logger)
{
    private const string MissingTableText = "no such table";
    private const string OrderField = "Order";

    /// <summary>
    /// Stops a run before its first request when the file predates the playlist tables or still carries the tables
    /// under their old names, which <c>EnsureCreated</c> neither adds to nor renames in an existing file.
    /// </summary>
    /// <remarks>
    /// The message is thrown without an inner exception on purpose: the log box shows the message of the
    /// base exception only, and SQLite's own text does not say what to do.
    /// </remarks>
    public async Task EnsureReadyAsync(CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await database.MusicPlaylists.AnyAsync(cancellationToken).ConfigureAwait(false);
            await database.MusicPlaylistSongs.AnyAsync(cancellationToken).ConfigureAwait(false);
            await database.MusicSongs.AnyAsync(cancellationToken).ConfigureAwait(false);
            await database.Synchronizations.AnyAsync(cancellationToken).ConfigureAwait(false);
            await database.MusicHistories.AnyAsync(cancellationToken).ConfigureAwait(false);
            await database.TidalHistories.AnyAsync(cancellationToken).ConfigureAwait(false);
            await database.TidalPlaylists.AnyAsync(cancellationToken).ConfigureAwait(false);
            await database.TidalSongs.AnyAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqliteException ex) when (ex.Message.Contains(MissingTableText, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The database lacks tables of the current schema ({ex.Message.TrimEnd('.')}). Close the app, back up MuSync.db and run "
                + "docs/sql/rename-tables.py against it once; the command is in docs/development.md under Database.");
        }
    }

    #region Backup

    /// <returns>
    /// The id of the synchronization row, saved with everything the run changed in one transaction, and the summary for the
    /// log: the counts, then each playlist whose songs changed with the ones it lost and gained.
    /// </returns>
    public async Task<(int SynchronizationId, string Summary)> WriteAsync(TidalLibrary library, CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        var synchronization = new Synchronization { FetchedAt = library.FetchedAt.UtcDateTime };
        database.Synchronizations.Add(synchronization);

        var songs = await LoadSongsAsync(database, cancellationToken).ConfigureAwait(false);

        var playlists = await database.TidalPlaylists
            .Include(row => row.Playlist)
            .ToDictionaryAsync(row => row.TidalId, StringComparer.Ordinal, cancellationToken)
            .ConfigureAwait(false);

        var content = (await database.MusicPlaylistSongs.ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(row => row.PlaylistId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(row => row.Position).ThenBy(row => row.Id).ToList());

        foreach (var song in library.Playlists.SelectMany(entry => entry.Songs))
        {
            StoreSong(database, songs, song);
        }

        var added = 0;
        var modified = 0;
        var songsAdded = 0;
        var songsRemoved = 0;
        var differences = new List<string>();

        foreach (var entry in library.Playlists)
        {
            var incoming = entry.Playlist;
            var headerChanged = false;
            List<MusicPlaylistSong>? stored = null;

            if (!playlists.TryGetValue(incoming.Id, out var row))
            {
                row = incoming.ToNewRow();
                database.TidalPlaylists.Add(row);
                playlists[incoming.Id] = row;
                Record(database, synchronization, row.Playlist, MusicHistoryType.PlaylistAdded);
                added++;
            }
            else
            {
                stored = content.GetValueOrDefault(row.PlaylistId) ?? [];

                if (row.DeletedAt is not null)
                {
                    row.DeletedAt = null;
                    Record(database, synchronization, row.Playlist, MusicHistoryType.PlaylistAdded);
                    added++;
                }

                // A bare identifier carries a placeholder name that must not replace a real one.
                if (incoming.HasDetails)
                {
                    headerChanged = RecordChanges(database, synchronization, row, incoming) > 0;
                    incoming.ApplyTo(row);
                }
            }

            var contentChanged = false;

            if (entry.SongsRead)
            {
                var changes = DiffContent(
                    database,
                    synchronization,
                    row.Playlist,
                    stored ?? [],
                    [.. entry.Songs.Select(song => (songs.ByKey[(song.Type, song.Id)], song.AddedAt?.UtcDateTime))],
                    songs,
                    detectOrder: true);

                contentChanged = changes.Reordered || (stored is not null && changes.Added.Count + changes.Removed.Count > 0);
                songsAdded += changes.Added.Count;
                songsRemoved += changes.Removed.Count;
                differences.AddRange(DescribeSongs(row.Playlist.Name, stored?.Count, entry.Songs.Length, changes));
            }

            modified += headerChanged || contentChanged ? 1 : 0;
        }

        var deleted = MarkDeleted(database, synchronization, library, playlists);
        differences.AddRange(deleted.Select(row => $"  {row.Playlist.Name}: deleted"));

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var counts = $"{library.Playlists.Count} listed, {added} new, {modified} modified, {deleted.Count} deleted; "
                     + $"songs: {songsAdded} added, {songsRemoved} removed (synchronization {synchronization.Id})";

        return (synchronization.Id, string.Join(Environment.NewLine, [counts, .. differences]));
    }

    private static List<string> DescribeSongs(string playlist, int? before, int after, ContentChanges changes)
    {
        if (before is null)
        {
            return [$"  {playlist}: new, {after} songs"];
        }

        if (changes.Added.Count + changes.Removed.Count == 0)
        {
            return [];
        }

        return
        [
            $"  {playlist}: {before} -> {after} songs",
            .. changes.Removed.Select(song => $"    - {Describe(song)}"),
            .. changes.Added.Select(song => $"    + {Describe(song)}"),
        ];
    }

    // Tidal names no artists for a song its catalogue has dropped, so one dropped before its first backup has none stored.
    private static string Describe(MusicSong song) => $"{(song.Artists.Length > 0 ? song.Artists : "(unknown artist)")} - {song.Title}";

    private static int RecordChanges(
        MuSyncDbContext database,
        Synchronization synchronization,
        TidalPlaylist row,
        TidalMusicPlaylist incoming)
    {
        var count = 0;

        Compare(nameof(MusicPlaylist.Name), row.Playlist.Name, incoming.Name);
        Compare(nameof(TidalPlaylist.Description), row.Description, incoming.Description);
        Compare(nameof(TidalPlaylist.AccessType), row.AccessType, incoming.AccessType);

        return count;

        void Compare(string field, string? oldValue, string? newValue)
        {
            if (string.Equals(oldValue, newValue, StringComparison.Ordinal))
            {
                return;
            }

            Record(
                database,
                synchronization,
                row.Playlist,
                MusicHistoryType.PlaylistModified,
                field: field,
                oldValue: oldValue,
                newValue: newValue);
            count++;
        }
    }

    private List<TidalPlaylist> MarkDeleted(
        MuSyncDbContext database,
        Synchronization synchronization,
        TidalLibrary library,
        Dictionary<string, TidalPlaylist> playlists)
    {
        var listed = library.Playlists.Select(entry => entry.Playlist.Id).ToHashSet(StringComparer.Ordinal);
        var live = playlists.Values.Where(row => row.DeletedAt is null).ToList();

        if (listed.Count == 0 && library.IgnoredPlaylistIds.Count == 0 && live.Count > 0)
        {
            logger.LogWarning(
                "Tidal returned no playlists but {StoredCount} are stored - none was marked deleted",
                live.Count);
            return [];
        }

        var gone = live
            .Where(row => !listed.Contains(row.TidalId) && !library.IgnoredPlaylistIds.Contains(row.TidalId))
            .ToList();

        foreach (var row in gone)
        {
            row.DeletedAt = synchronization.FetchedAt;
            Record(database, synchronization, row.Playlist, MusicHistoryType.PlaylistDeleted);
        }

        return gone;
    }

    #endregion Backup

    #region Combined playlist

    /// <summary>
    /// Records a rebuild of the combined playlist. Its Tidal id changes on every rebuild, so it is never the difference:
    /// a row is written only when the content or the set of refused songs differs from the last recorded build. A build
    /// that Tidal refused as a whole (<see cref="TidalCombinedPlaylistResult.BuiltPlaylistId"/> null) records nothing.
    /// </summary>
    /// <remarks>
    /// Meant to be called with <see cref="CancellationToken.None"/>: it records what already happened on Tidal.
    /// </remarks>
    /// <returns>
    /// The lines for the log: how many songs the playlist holds, then the ones it lost and gained since the last build and
    /// the ones Tidal refused.
    /// </returns>
    public async Task<string> WriteCombinedAsync(
        int synchronizationId,
        TidalCombinedPlaylistResult result,
        CancellationToken cancellationToken)
    {
        if (result.BuiltPlaylistId is null)
        {
            // Tidal accepted nothing and the previous playlist stays. A row per refused song would also make the next good
            // build, identical to the last recorded one, differ from this one; the refusal is in the log (Tidal_Sessions).
            return $"  {TidalConstants.GeneratedPlaylists.CombinedName}: not built, the previous one stays";
        }

        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        var synchronization = await database.Synchronizations
            .SingleAsync(row => row.Id == synchronizationId, cancellationToken)
            .ConfigureAwait(false);

        var songs = await LoadSongsAsync(database, cancellationToken).ConfigureAwait(false);
        var tidalPlaylists = database.TidalPlaylists;

        var playlist = await database.MusicPlaylists
            .Where(row => row.Name == TidalConstants.GeneratedPlaylists.CombinedName
                          && !tidalPlaylists.Any(tidal => tidal.PlaylistId == row.Id))
            .OrderBy(row => row.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        var created = playlist is null;

        if (playlist is null)
        {
            playlist = new MusicPlaylist { Name = TidalConstants.GeneratedPlaylists.CombinedName };
            database.MusicPlaylists.Add(playlist);
            Record(database, synchronization, playlist, MusicHistoryType.PlaylistAdded);
        }

        var stored = created
            ? []
            : await database.MusicPlaylistSongs
                .Where(row => row.PlaylistId == playlist.Id)
                .OrderBy(row => row.Position)
                .ThenBy(row => row.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

        var changes = DiffContent(
            database,
            synchronization,
            playlist,
            stored,
            [.. result.Placed.Select(item => (songs.ByKey[(item.Type, item.Id)], (DateTime?)null))],
            songs,
            detectOrder: false);

        var skipped = result.Skipped
            .DistinctBy(item => (item.Type, item.Id))
            .Select(item => (Song: songs.ByKey[(item.Type, item.Id)], item.Reason))
            .ToList();

        var skippedChanged = !(await GetLastSkippedSongIdsAsync(database, playlist, created, cancellationToken).ConfigureAwait(false))
            .SetEquals(skipped.Select(item => item.Song.SongId));

        // The build is in random order, so its lines are sorted: the same songs read the same in every log.
        var lines = DescribeSongs(playlist.Name, created ? null : stored.Count, result.Placed.Count, changes with
        {
            Added = [.. changes.Added.OrderBy(Describe, StringComparer.OrdinalIgnoreCase)],
            Removed = [.. changes.Removed.OrderBy(Describe, StringComparer.OrdinalIgnoreCase)],
        });

        if (lines.Count == 0)
        {
            lines.Add($"  {playlist.Name}: {result.Placed.Count} songs, unchanged");
        }

        if (skipped.Count > 0)
        {
            lines[0] += $", {skipped.Count} refused by Tidal";
            lines.AddRange(skipped.Select(item => $"    ! {Describe(item.Song.Song)}").Order());
        }

        var summary = string.Join(Environment.NewLine, lines);

        if (!created && changes.Added.Count + changes.Removed.Count == 0 && !skippedChanged)
        {
            // Positions of the kept items are refreshed silently: every build has a random order of its own.
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return summary;
        }

        Record(
            database,
            synchronization,
            playlist,
            MusicHistoryType.Combined,
            oldValue: result.DeletedPlaylistIds.Count > 0
                ? string.Join(TidalHistory.IdSeparator, result.DeletedPlaylistIds)
                : null,
            newValue: result.BuiltPlaylistId);

        foreach (var item in skipped)
        {
            Record(database, synchronization, playlist, MusicHistoryType.CombinedSkipped, item.Song.Song, newValue: item.Reason);
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return summary;
    }

    private static async Task<HashSet<int>> GetLastSkippedSongIdsAsync(
        MuSyncDbContext database,
        MusicPlaylist playlist,
        bool created,
        CancellationToken cancellationToken)
    {
        if (created)
        {
            return [];
        }

        var lastBuild = await database.MusicHistories
            .Where(row => row.PlaylistId == playlist.Id && row.Type == MusicHistoryType.Combined)
            .MaxAsync(row => (int?)row.SynchronizationId, cancellationToken)
            .ConfigureAwait(false);

        if (lastBuild is null)
        {
            return [];
        }

        var songIds = await database.MusicHistories
            .Where(row => row.PlaylistId == playlist.Id
                          && row.Type == MusicHistoryType.CombinedSkipped
                          && row.SynchronizationId == lastBuild)
            .Select(row => row.SongId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. songIds.OfType<int>()];
    }

    #endregion Combined playlist

    #region Shared

    private static async Task<SongIndex> LoadSongsAsync(MuSyncDbContext database, CancellationToken cancellationToken)
    {
        var rows = await database.TidalSongs.Include(row => row.Song).ToListAsync(cancellationToken).ConfigureAwait(false);

        return new SongIndex(
            rows.ToDictionary(row => (row.ResourceType, row.TidalId)),
            rows.ToDictionary(row => row.SongId, row => (row.ResourceType, row.TidalId)));
    }

    private static void StoreSong(MuSyncDbContext database, SongIndex songs, TidalMusicSong song)
    {
        SongKey key = (song.Type, song.Id);

        if (songs.ByKey.TryGetValue(key, out var row))
        {
            song.ApplyTo(row);
            return;
        }

        row = song.ToNewRow();
        database.TidalSongs.Add(row);
        songs.ByKey[key] = row;
    }

    /// <summary>
    /// A multiset diff by song, so a playlist holding a song twice needs no special case. Occurrences are paired in order;
    /// a pair keeps its row and only takes the new position silently.
    /// </summary>
    private static ContentChanges DiffContent(
        MuSyncDbContext database,
        Synchronization synchronization,
        MusicPlaylist playlist,
        List<MusicPlaylistSong> stored,
        List<(TidalSong Song, DateTime? AddedAt)> incoming,
        SongIndex songs,
        bool detectOrder)
    {
        var storedKeys = stored.Select(row => songs.KeyBySongId[row.SongId]).ToList();
        var queues = new Dictionary<SongKey, Queue<int>>();

        for (var index = 0; index < storedKeys.Count; index++)
        {
            if (!queues.TryGetValue(storedKeys[index], out var queue))
            {
                queues[storedKeys[index]] = queue = new Queue<int>();
            }

            queue.Enqueue(index);
        }

        var taken = new bool[stored.Count];
        var pairs = new List<int>();
        var incomingKeys = new List<SongKey>(incoming.Count);
        var added = new List<MusicSong>();

        for (var index = 0; index < incoming.Count; index++)
        {
            var (song, addedAt) = incoming[index];
            var key = (song.ResourceType, song.TidalId);
            incomingKeys.Add(key);

            if (queues.TryGetValue(key, out var queue) && queue.Count > 0)
            {
                var old = queue.Dequeue();
                taken[old] = true;
                pairs.Add(old);
                stored[old].Position = index + 1;
                stored[old].AddedAt = addedAt;
                continue;
            }

            database.MusicPlaylistSongs.Add(new MusicPlaylistSong
            {
                Playlist = playlist,
                Song = song.Song,
                Position = index + 1,
                AddedAt = addedAt,
            });
            Record(database, synchronization, playlist, MusicHistoryType.SongAdded, song.Song);
            added.Add(song.Song);
        }

        var removed = new List<MusicSong>();

        for (var index = 0; index < stored.Count; index++)
        {
            if (taken[index])
            {
                continue;
            }

            var song = songs.ByKey[storedKeys[index]].Song;
            database.MusicPlaylistSongs.Remove(stored[index]);
            Record(database, synchronization, playlist, MusicHistoryType.SongDeleted, song);
            removed.Add(song);
        }

        // Inserts and removals alone turn the old sequence into the new one exactly when the longest common
        // subsequence is as long as the number of pairs; anything shorter is a song that moved.
        var reordered = detectOrder
                        && !IsAscending(pairs)
                        && LongestCommonSubsequence(storedKeys, incomingKeys) < pairs.Count;

        if (reordered)
        {
            Record(
                database,
                synchronization,
                playlist,
                MusicHistoryType.PlaylistModified,
                field: OrderField);
        }

        return new ContentChanges(added, removed, reordered);
    }

    private static bool IsAscending(List<int> values)
    {
        for (var index = 1; index < values.Count; index++)
        {
            if (values[index] < values[index - 1])
            {
                return false;
            }
        }

        return true;
    }

    private static int LongestCommonSubsequence(List<SongKey> first, List<SongKey> second)
    {
        var previous = new int[second.Count + 1];
        var current = new int[second.Count + 1];

        foreach (var left in first)
        {
            for (var column = 1; column <= second.Count; column++)
            {
                current[column] = left == second[column - 1]
                    ? previous[column - 1] + 1
                    : Math.Max(previous[column], current[column - 1]);
            }

            (previous, current) = (current, previous);
        }

        return previous[second.Count];
    }

    /// <summary>
    /// One change is a <see cref="MusicHistory"/> row (what, where, when) and the <see cref="TidalHistory"/> row that holds
    /// Tidal's side of it (the field and the values); every change from this backup has both.
    /// </summary>
    private static void Record(
        MuSyncDbContext database,
        Synchronization synchronization,
        MusicPlaylist playlist,
        MusicHistoryType type,
        MusicSong? song = null,
        string? field = null,
        string? oldValue = null,
        string? newValue = null)
    {
        var history = new MusicHistory
        {
            Synchronization = synchronization,
            Playlist = playlist,
            Song = song,
            Type = type,
        };

        database.MusicHistories.Add(history);
        database.TidalHistories.Add(new TidalHistory
        {
            History = history,
            Field = field,
            OldValue = oldValue,
            NewValue = newValue,
        });
    }

    private sealed record SongIndex(Dictionary<SongKey, TidalSong> ByKey, Dictionary<int, SongKey> KeyBySongId);

    private sealed record ContentChanges(List<MusicSong> Added, List<MusicSong> Removed, bool Reordered);

    #endregion Shared
}
