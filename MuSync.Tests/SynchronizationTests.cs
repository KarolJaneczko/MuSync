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
        var synchronization = Assert.Single(services.GetServices<IFunctionality>());

        foreach (var option in synchronization.Options)
        {
            option.IsSelected = option.Name == "Collection";
        }

        if (!saved)
        {
            await using var context = await services.GetRequiredService<DatabaseService>().OpenAsync(Token);
            await context.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER Refuse BEFORE INSERT ON Music_Releases BEGIN SELECT RAISE(ABORT, 'refused'); END",
                Token);
        }

        await synchronization.RunAsync(Token);

        Assert.StartsWith(saved ? "[Collection] 1 releases in the database, 1 new" : "[Collection] Error", Assert.Single(log));
        Assert.Equal(saved ? ["GET", "DELETE"] : ["GET"], tidal.Methods);
    }

    [Fact]
    public async Task The_Discography_Sync_Covers_Artists_That_Are_Not_Marked_As_Checked()
    {
        var database = fixture.CreateDatabase();

        await using (var context = await database.Service.OpenAsync(Token))
        {
            context.TidalArtists.AddRange(
                new TidalArtist { Artist = new MusicArtist { Name = "Checked" }, TidalId = "1" },
                new TidalArtist { Artist = new MusicArtist { Name = "New" }, TidalId = "2" });
            await context.SaveChangesAsync(Token);
        }

        var writer = new TidalDiscographyWriter(database.Service);
        var tracked = await writer.EnsureTrackedAsync(Token);
        await writer.MarkCheckedAsync(tracked.Single(artist => artist.TidalId == "1").TidalDiscographyId, Token);

        var toCheck = await writer.EnsureTrackedAsync(Token);

        Assert.Equal(["1", "2"], toCheck.Select(artist => artist.TidalId).Order());
    }

    private static string Prefix(string message) => message.Split(' ')[0];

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
        public List<string> Methods { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Methods.Add(request.Method.Method);

            return Task.FromResult(new HttpResponseMessage
            {
                Content = new StringContent("""
                    {
                      "data": [{ "id": "1", "type": "albums" }],
                      "included": [{ "id": "1", "type": "albums", "attributes": { "title": "Release" } }]
                    }
                    """),
            });
        }
    }
}