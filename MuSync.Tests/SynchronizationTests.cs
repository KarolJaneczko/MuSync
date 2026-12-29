using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MuSync.Core.Entities.Music.Artists;
using MuSync.Core.Entities.Music.Discographies;
using MuSync.Core.Entities.Music.Releases;
using MuSync.Core.Enums;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Extensions;
using MuSync.Shared.Constants;
using MuSync.Shared.Functionalities;
using MuSync.Shared.Logging;
using MuSync.Tests.Fixtures;
using Xunit;

namespace MuSync.Tests;

public sealed class SynchronizationTests(TemporaryDataFixture fixture) : IClassFixture<TemporaryDataFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_Selected_Syncs_Run_In_Order_And_An_Error_Does_Not_Stop_The_Next_One()
    {
        await using var services = CreateServices(out var errors);
        var synchronization = Assert.Single(services.GetServices<IFunctionality>());

        await synchronization.RunAsync(Token);

        Assert.Equal(["[Artists]", "[Collection]", "[Playlists]"], errors.Select(Prefix));

        errors.Clear();
        synchronization.Options.Single(option => option.Name == "Artists").IsSelected = false;

        await synchronization.RunAsync(Token);

        Assert.Equal(["[Collection]", "[Playlists]"], errors.Select(Prefix));
    }

    [Fact]
    public async Task A_Cancel_Ends_The_Whole_Run_And_Is_Not_Logged_As_An_Error()
    {
        await using var services = CreateServices(out var errors);
        var synchronization = Assert.Single(services.GetServices<IFunctionality>());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => synchronization.RunAsync(new CancellationToken(canceled: true)));

        Assert.Empty(errors);
    }

    [Fact]
    public async Task The_Syncs_Run_In_Alphabetical_Order_And_Each_Logs_A_Summary()
    {
        await using var services = CreateServices(out var log, new FakeTidal());
        var synchronization = Assert.Single(services.GetServices<IFunctionality>());

        foreach (var option in synchronization.Options)
        {
            option.IsSelected = true;
        }

        await synchronization.RunAsync(Token);

        Assert.Equal(["[Artists]", "[Collection]", "[Discography]", "[Playlists]"], log.Select(Prefix));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_Tidal_Collection_Is_Emptied_Only_After_It_Was_Saved(bool saved)
    {
        var tidal = new FakeTidal();
        await using var services = CreateServices(out var log, tidal);
        var synchronization = SelectOnly(services, "Collection");

        if (!saved)
        {
            await using var context = await services.GetRequiredService<DatabaseService>().OpenAsync(Token);
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER Refuse BEFORE INSERT ON Music_Releases BEGIN SELECT RAISE(ABORT, 'refused'); END",
                Token);
        }

        await synchronization.RunAsync(Token);

        Assert.StartsWith(saved ? "[Collection] 1 releases in the database, 1 new" : "[Collection] Error", Assert.Single(log));
        Assert.Equal(saved ? ["GET", "DELETE"] : ["GET"], tidal.Requests.Select(Prefix));
    }

    [Theory]
    [InlineData("Collection", "DELETE /v2/userCollectionAlbums/me/relationships/items", "[Collection] 1 releases in the database, 1 new")]
    [InlineData("Playlists", "POST /v2/playlists", "[Playlists] 1 listed, 1 new")]
    public async Task What_Was_Saved_Is_Logged_Even_When_The_Step_After_It_Fails(string sync, string refused, string summary)
    {
        var tidal = new FakeTidal { Refused = refused };
        tidal.Answers["/v2/userCollectionPlaylists/me/relationships/items"] = Document("playlists", "name", "Rock");
        await using var services = CreateServices(out var log, tidal);

        await SelectOnly(services, sync).RunAsync(Token);

        Assert.Equal(2, log.Count);
        Assert.StartsWith(summary, log[0]);
        Assert.StartsWith($"[{sync}] Error", log[1]);
    }

    [Fact]
    public async Task Every_Playlist_Sync_Rebuilds_The_Combined_Playlist_And_Reports_Its_Size_Difference_And_Refused_Songs()
    {
        const string combined = TidalConstants.GeneratedPlaylists.CombinedName;

        var tidal = new FakeTidal();
        tidal.Answers["/v2/userCollectionPlaylists/me/relationships/items"] = Document("playlists", "name", "Rock", "Chill", combined);
        tidal.Answers["/v2/playlists/Chill/relationships/items"] = Document("tracks", "title", "Shared", "Second");
        tidal.Answers["/v2/playlists"] = Document("playlists", "name", "Built");
        tidal.Answers["/v2/playlists/Built/relationships/items"] = """
            {
              "meta": {
                "skipped": [
                  { "id": "Refused", "type": "tracks", "reason": "NOT_FOUND" },
                  { "id": "Dropped", "type": "tracks", "reason": "NOT_FOUND" }
                ]
              }
            }
            """;
        tidal.Answers["/v2/tracks"] = JsonSerializer.Serialize(new
        {
            data = new[] { "First", "Shared", "Second", "Third", "Refused" }.Select(song => new
            {
                id = song,
                type = "tracks",
                relationships = new { artists = new { data = new[] { new { id = "Band", type = "artists" } } } },
            }),
            included = new[] { new { id = "Band", type = "artists", attributes = new { name = "Band" } } },
        });

        await using var services = CreateServices(out var log, tidal);
        var synchronization = SelectOnly(services, "Playlists");

        Assert.Equal([$"  {combined}: new, 3 songs"], await RunWithRockAsync("First", "Shared"));
        Assert.Equal([$"  {combined}: 3 songs, unchanged"], await RunWithRockAsync("First", "Shared"));
        Assert.Equal(
            [
                $"  {combined}: 3 -> 3 songs, 2 refused by Tidal",
                "    - Band - First",
                "    + Band - Third",
                "    ! (unknown artist) - Dropped",
                "    ! Band - Refused",
            ],
            await RunWithRockAsync("Shared", "Third", "Refused", "Dropped"));
        Assert.Equal(
            [
                $"  {combined}: 3 songs, unchanged, 2 refused by Tidal",
                "    ! (unknown artist) - Dropped",
                "    ! Band - Refused",
            ],
            await RunWithRockAsync("Shared", "Third", "Refused", "Dropped"));

        async Task<IEnumerable<string>> RunWithRockAsync(params string[] titles)
        {
            tidal.Answers["/v2/playlists/Rock/relationships/items"] = Document("tracks", "title", titles);
            tidal.Requests.Clear();
            log.Clear();

            await synchronization.RunAsync(Token);

            Assert.Equal(
                ["POST /v2/playlists", "POST /v2/playlists/Built/relationships/items", $"DELETE /v2/playlists/{combined}"],
                tidal.Requests.Where(request => Prefix(request) != "GET"));

            return Assert.Single(log).Split(Environment.NewLine).SkipWhile(line => !line.Contains(combined));
        }
    }

    [Fact]
    public async Task The_Combined_Playlist_Gets_A_New_Random_Order_In_Every_Run_And_Its_Log_Stays_Sorted()
    {
        const string combined = TidalConstants.GeneratedPlaylists.CombinedName;
        var songs = Enumerable.Range(1, 130).Select(number => $"Song {number}").ToArray();
        var (left, kept, joined, refused) = (songs[..10], songs[10..110], songs[110..120], songs[120..]);

        var tidal = new FakeTidal();
        tidal.Answers["/v2/userCollectionPlaylists/me/relationships/items"] = Document("playlists", "name", "Rock");
        tidal.Answers["/v2/playlists"] = Document("playlists", "name", "Built");
        tidal.Answers["/v2/playlists/Built/relationships/items"] = JsonSerializer.Serialize(new
        {
            meta = new { skipped = refused.Select(song => new { id = song, type = "tracks", reason = "NOT_FOUND" }) },
        });

        await using var services = CreateServices(out var log, tidal);
        var synchronization = SelectOnly(services, "Playlists");

        var first = await RunWithRockAsync([.. left, .. kept, .. refused]);
        var second = await RunWithRockAsync([.. left, .. kept, .. refused]);
        Assert.NotEqual(first, second);

        await RunWithRockAsync([.. kept, .. joined, .. refused]);
        Assert.Equal(
            [$"  {combined}: 110 -> 110 songs, 10 refused by Tidal", .. Lines('-', left), .. Lines('+', joined), .. Lines('!', refused)],
            log[^1].Split(Environment.NewLine).SkipWhile(line => !line.Contains(combined)));

        async Task<List<string>> RunWithRockAsync(string[] titles)
        {
            tidal.Answers["/v2/playlists/Rock/relationships/items"] = Document("tracks", "title", titles);
            tidal.AddedItems.Clear();

            await synchronization.RunAsync(Token);

            Assert.NotEqual(titles, tidal.AddedItems);
            Assert.Equal(titles.Order(), tidal.AddedItems.Order());

            await using var context = await services.GetRequiredService<DatabaseService>().OpenAsync(Token);
            var stored = await context.MusicPlaylistSongs
                .Where(row => row.Playlist.Name == combined)
                .OrderBy(row => row.Position)
                .Select(row => row.Song.Title)
                .ToListAsync(Token);

            Assert.Equal(tidal.AddedItems.Except(refused), stored);
            Assert.False(await context.MusicHistories.AnyAsync(row => row.Type == MusicHistoryType.PlaylistModified, Token));

            return stored;
        }

        static IEnumerable<string> Lines(char sign, string[] titles) =>
            titles.Order().Select(title => $"    {sign} (unknown artist) - {title}");
    }

    [Fact]
    public async Task The_Discography_Sync_Covers_Every_Artist_Checked_Or_Not_And_Logs_Each_As_Soon_As_It_Is_Compared()
    {
        var released = new Dictionary<string, int> { ["Checked"] = 10, ["Added"] = 11, ["Complete"] = 1 };

        var tidal = new FakeTidal();
        tidal.Answers["/v2/userCollectionArtists/me/relationships/items"] = JsonSerializer.Serialize(new
        {
            data = released.Keys.Append("Bare").Select(artist => new { id = artist, type = "artists" }),
            included = released.Keys.Select(artist => new
            {
                id = artist,
                type = "artists",
                relationships = new { albums = new { links = new { next = $"/artists/{artist}/relationships/albums" } } },
            }),
        });

        foreach (var (artist, count) in released)
        {
            tidal.Answers[$"/v2/artists/{artist}/relationships/albums"] = JsonSerializer.Serialize(new
            {
                data = Enumerable.Range(1, count).Select(day => new { id = $"{artist} {day}", type = "albums" }),
            });
        }

        tidal.Answers["/v2/albums"] = JsonSerializer.Serialize(new
        {
            data = released.SelectMany(artist => Enumerable.Range(1, artist.Value).Select(day => new
            {
                id = $"{artist.Key} {day}",
                type = "albums",
                attributes = new
                {
                    title = $"{artist.Key} {day}",
                    type = "EP",
                    releaseDate = $"2026-12-{day:00}",
                    availability = new[] { "STREAM" },
                },
            })),
        });

        await using var services = CreateServices(out var log, tidal);
        var database = services.GetRequiredService<DatabaseService>();

        // The requests go to the log, which shows what was logged before each of them.
        tidal.Requests = log;

        await using (var context = await database.OpenAsync(Token))
        {
            var artist = Artist("Checked");

            context.TidalDiscographies.Add(new TidalDiscography
            {
                TidalArtist = artist,
                Discography = new MusicDiscography { Artist = artist.Artist },
                IsChecked = true,
            });
            context.TidalArtists.AddRange(Artist("Added"), Artist("Complete"), Artist("Bare"), Artist("Unfollowed"));
            context.TidalReleases.Add(new TidalRelease { Release = new MusicRelease(), TidalId = "Complete 1" });
            await context.SaveChangesAsync(Token);
        }

        await SelectOnly(services, "Discography").RunAsync(Token);

        await using (var context = await database.OpenAsync(Token))
        {
            var rows = await context.TidalDiscographies.Include(row => row.TidalArtist).OrderBy(row => row.TidalArtist.TidalId).ToListAsync(Token);

            Assert.Equal(
                [("Added", false, true), ("Bare", false, null), ("Checked", true, true), ("Complete", false, false), ("Unfollowed", false, null)],
                rows.Select(row => (row.TidalArtist.TidalId, row.IsChecked, row.IsUpdated)));
        }

        Assert.Equal(
            [
                "GET /v2/userCollectionArtists/me/relationships/items",
                "GET /v2/artists/Checked/relationships/albums",
                "GET /v2/artists/Added/relationships/albums",
                "GET /v2/albums",
                "[Discography] Checked: 10 not checked yet",
                .. Enumerable.Range(1, 10).Reverse().Select(day => $"    2026-12-{day:00}  EP      Checked {day}"),
                "GET /v2/artists/Complete/relationships/albums",
                "GET /v2/albums",
                "[Discography] Added: 11 not checked yet",
                "[Discography] 2 artists were not compared, Tidal returned nothing about them (unfollowed?): Bare, Unfollowed",
                "[Discography] 3 of 5 artists compared with Tidal, 2 with releases not checked yet, 0 saved releases no longer available on Tidal",
            ],
            log.SelectMany(message => message.Split(Environment.NewLine)));
    }

    [Fact]
    public async Task The_Discography_Sync_Lists_Every_Saved_Release_That_Is_No_Longer_Available_On_Tidal()
    {
        string[] artists = ["Band", "Guest"];
        string[] listed = ["Listed", "Blocked"];

        var tidal = new FakeTidal();
        tidal.Answers["/v2/userCollectionArtists/me/relationships/items"] = JsonSerializer.Serialize(new
        {
            data = artists.Select(artist => new { id = artist, type = "artists" }),
            included = artists.Select(artist => new
            {
                id = artist,
                type = "artists",
                relationships = new { albums = new { data = listed.Select(release => new { id = release, type = "albums" }) } },
            }),
        });
        tidal.Answers["/v2/albums"] = JsonSerializer.Serialize(new
        {
            data = listed.Append("Unlisted").Select(release => new
            {
                id = release,
                type = "albums",
                attributes = new { title = release, availability = release == "Blocked" ? Array.Empty<string>() : ["STREAM"] },
            }),
        });

        await using var services = CreateServices(out var log, tidal);

        await using (var context = await services.GetRequiredService<DatabaseService>().OpenAsync(Token))
        {
            context.TidalArtists.AddRange(artists.Select(Artist));
            context.TidalReleases.AddRange(
            [
                Release("Listed", MusicReleaseType.Album, day: 31, "Band"),
                Release("Unlisted", MusicReleaseType.Album, day: 30, "Band"),
                Release("Blocked", MusicReleaseType.Ep, day: 20, "Band"),
                Release("Shared", MusicReleaseType.Album, day: 15, "Guest,Band"),
                .. Enumerable.Range(1, 10).Select(day => Release($"Gone {day}", MusicReleaseType.Single, day, "Band")),
            ]);
            await context.SaveChangesAsync(Token);
        }

        await SelectOnly(services, "Discography").RunAsync(Token);

        Assert.Equal(
            [
                "[Discography] Band: 12 saved but no longer available on Tidal",
                "    2020-12-20  EP      Blocked",
                "    2020-12-15  ALBUM   Shared",
                .. Enumerable.Range(1, 10).Reverse().Select(day => $"    2020-12-{day:00}  SINGLE  Gone {day}"),
                "[Discography] Guest: 1 saved but no longer available on Tidal",
                "    2020-12-15  ALBUM   Shared",
                "[Discography] 2 of 2 artists compared with Tidal, 0 with releases not checked yet, 12 saved releases no longer available on Tidal",
            ],
            log.SelectMany(message => message.Split(Environment.NewLine)));

        static TidalRelease Release(string title, MusicReleaseType type, int day, string artists) => new()
        {
            Release = new MusicRelease { Title = title, ReleaseType = type, ReleaseDate = new DateOnly(2020, 12, day) },
            TidalId = title,
            TidalArtists = artists,
        };
    }

    private static TidalArtist Artist(string name) => new() { Artist = new MusicArtist { Name = name }, TidalId = name };

    private static string Prefix(string message) => message.Split(' ')[0];

    private static IFunctionality SelectOnly(ServiceProvider services, string name)
    {
        var synchronization = Assert.Single(services.GetServices<IFunctionality>());

        foreach (var option in synchronization.Options)
        {
            option.IsSelected = option.Name == name;
        }

        return synchronization;
    }

    private static string Document(string type, string attribute, params string[] values) => JsonSerializer.Serialize(new
    {
        data = values.Select(value => new { id = value, type }),
        included = values.Select(value => new { id = value, type, attributes = new Dictionary<string, string> { [attribute] = value } }),
    });

    // Without a fake Tidal there is no ClientId either, and every sync fails before its first request.
    private ServiceProvider CreateServices(out List<string> log, FakeTidal? tidal = null)
    {
        var configuration = new Dictionary<string, string?>();

        if (tidal is not null)
        {
            var tokenFile = Path.Combine(fixture.Root, "token.json");
            File.WriteAllText(tokenFile, """{ "AccessToken": "fake", "ExpiresAt": "2100-01-01T00:00:00Z" }""");

            configuration["Integrations:Tidal:ClientId"] = "placeholder";
            configuration["Integrations:Tidal:TokenCacheFile"] = tokenFile;
        }

        var messages = log = [];
        var provider = new AppLoggerProvider();
        provider.MessageLogged += messages.Add;

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuration).Build());
        services.AddLogging(logging => logging
            .SetMinimumLevel(LogLevel.Warning)
            .AddFilter(AppConstants.AppName, LogLevel.Information)
            .AddProvider(provider));
        services.AddSingleton(fixture.CreateDatabase().Service);
        services.AddTidalIntegration();
        services.AddHttpClient(TidalConstants.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => tidal ?? new FakeTidal());

        return services.BuildServiceProvider();
    }

    private sealed class FakeTidal : HttpMessageHandler
    {
        public List<string> Requests { get; set; } = [];

        public List<string> AddedItems { get; } = [];

        public string? Refused { get; init; }

        public Dictionary<string, string> Answers { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add($"{request.Method} {path}");

            if (Requests[^1] == Refused)
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            if (request.Method == HttpMethod.Post && path.EndsWith("/relationships/items", StringComparison.Ordinal))
            {
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                AddedItems.AddRange(body.RootElement.GetProperty("data").EnumerateArray().Select(item => item.GetProperty("id").GetString()!));
            }

            var answer = JsonNode.Parse(Answers.GetValueOrDefault(path) ?? """
                {
                  "data": [{ "id": "1", "type": "albums" }],
                  "included": [{ "id": "1", "type": "albums", "attributes": { "title": "Release" } }]
                }
                """)!;

            if (HttpUtility.ParseQueryString(request.RequestUri.Query).GetValues("filter[id]") is { } ids)
            {
                answer["data"]!.AsArray().RemoveAll(item => !ids.Contains((string?)item!["id"]));
            }

            return new HttpResponseMessage { Content = new StringContent(answer.ToJsonString()) };
        }
    }
}