using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MuSync.Core.Entities.Music.Artists;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Extensions;
using MuSync.Integrations.Tidal.Services.Discographies;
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
    public async Task Every_Sync_Logs_One_Message()
    {
        await using var services = CreateServices(out var log, new FakeTidal());
        var synchronization = Assert.Single(services.GetServices<IFunctionality>());

        foreach (var option in synchronization.Options)
        {
            option.IsSelected = true;
        }

        await synchronization.RunAsync(Token);

        Assert.Equal(["[Artists]", "[Collection]", "[Playlists]", "[Discography]"], log.Select(Prefix));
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

    [Fact]
    public async Task Every_Playlist_Sync_Rebuilds_The_Combined_Playlist_And_Reports_Its_Size_And_Difference()
    {
        const string combined = TidalConstants.GeneratedPlaylists.CombinedName;

        var tidal = new FakeTidal();
        tidal.Answers["/v2/userCollectionPlaylists/me/relationships/items"] = Document("playlists", "name", "Rock", "Chill", combined);
        tidal.Answers["/v2/playlists/Chill/relationships/items"] = Document("tracks", "title", "Shared", "Second");
        tidal.Answers["/v2/playlists"] = Document("playlists", "name", "Built");
        tidal.Answers["/v2/playlists/Built/relationships/items"] =
            """{ "meta": { "skipped": [{ "id": "Refused", "type": "tracks", "reason": "NOT_FOUND" }] } }""";

        await using var services = CreateServices(out var log, tidal);
        var synchronization = SelectOnly(services, "Playlists");

        Assert.Equal([$"  {combined}: new, 3 songs"], await RunWithRockAsync("First", "Shared"));
        Assert.Equal([$"  {combined}: 3 songs, unchanged"], await RunWithRockAsync("First", "Shared"));
        Assert.Equal(
            [$"  {combined}: 3 -> 3 songs, 1 refused by Tidal", "    - First", "    + Third"],
            await RunWithRockAsync("Shared", "Third", "Refused"));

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
    public async Task The_Discography_Sync_Covers_Every_Artist_Checked_Or_Not()
    {
        var tidal = new FakeTidal();
        tidal.Answers["/v2/userCollectionArtists/me/relationships/items"] = """
            {
              "data": [{ "id": "1", "type": "artists" }, { "id": "2", "type": "artists" }, { "id": "3", "type": "artists" }],
              "included": [
                { "id": "1", "type": "artists", "relationships": { "albums": { "data": [{ "id": "11", "type": "albums" }] } } },
                { "id": "2", "type": "artists", "relationships": { "albums": { "data": [{ "id": "22", "type": "albums" }] } } }
              ]
            }
            """;
        tidal.Answers["/v2/albums"] = """
            {
              "data": [
                { "id": "11", "type": "albums", "attributes": { "title": "One", "availability": ["STREAM"] } },
                { "id": "22", "type": "albums", "attributes": { "title": "Two", "availability": ["STREAM"] } }
              ]
            }
            """;

        await using var services = CreateServices(out var log, tidal);
        var database = services.GetRequiredService<DatabaseService>();

        await using (var context = await database.OpenAsync(Token))
        {
            context.TidalArtists.AddRange(
                new TidalArtist { Artist = new MusicArtist { Name = "Checked" }, TidalId = "1" },
                new TidalArtist { Artist = new MusicArtist { Name = "Added" }, TidalId = "2" },
                new TidalArtist { Artist = new MusicArtist { Name = "Complete" }, TidalId = "3" });
            await context.SaveChangesAsync(Token);
        }

        var writer = new TidalDiscographyWriter(database);
        var tracked = await writer.EnsureTrackedAsync(Token);
        await writer.MarkCheckedAsync(tracked.Single(artist => artist.TidalId == "1").TidalDiscographyId, Token);

        await SelectOnly(services, "Discography").RunAsync(Token);

        await using (var context = await database.OpenAsync(Token))
        {
            var rows = await context.TidalDiscographies.OrderBy(row => row.TidalArtist.TidalId).ToListAsync(Token);

            Assert.Equal([(true, true), (false, true), (false, false)], rows.Select(row => (row.IsChecked, row.IsUpdated == true)));
        }

        Assert.Equal(
            ["[Discography] all 3 artists compared with Tidal, 2 with releases not checked yet", "  Added", "  Checked"],
            log[^1].Split(Environment.NewLine));
    }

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
        public List<string> Requests { get; } = [];

        public Dictionary<string, string> Answers { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add($"{request.Method} {path}");

            return Task.FromResult(new HttpResponseMessage
            {
                Content = new StringContent(Answers.GetValueOrDefault(path) ?? """
                    {
                      "data": [{ "id": "1", "type": "albums" }],
                      "included": [{ "id": "1", "type": "albums", "attributes": { "title": "Release" } }]
                    }
                    """),
            });
        }
    }
}