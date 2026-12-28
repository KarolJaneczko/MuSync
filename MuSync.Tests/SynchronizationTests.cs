using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MuSync.Core.Entities.Music.Artists;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Extensions;
using MuSync.Integrations.Tidal.Services.Discographies;
using MuSync.Shared.Functionalities;
using MuSync.Shared.Logging;
using MuSync.Tests.Fixtures;
using Xunit;

namespace MuSync.Tests;

public sealed class SynchronizationTests(TemporaryDataFixture fixture) : IClassFixture<TemporaryDataFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_selected_syncs_run_in_order_and_an_error_does_not_stop_the_next_one()
    {
        await using var services = CreateServices(out var errors);
        var synchronization = Assert.Single(services.GetServices<IFunctionality>());

        await synchronization.RunAsync(Token);

        Assert.Equal(["[Playlists]", "[Artists]", "[Collection]"], errors.Select(Prefix));

        errors.Clear();
        synchronization.Options.Single(option => option.Name == "Artists").IsSelected = false;

        await synchronization.RunAsync(Token);

        Assert.Equal(["[Playlists]", "[Collection]"], errors.Select(Prefix));

        static string Prefix(string message) => message.Split(' ')[0];
    }

    [Fact]
    public async Task A_cancel_ends_the_whole_run_and_is_not_logged_as_an_error()
    {
        await using var services = CreateServices(out var errors);
        var synchronization = Assert.Single(services.GetServices<IFunctionality>());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => synchronization.RunAsync(new CancellationToken(canceled: true)));

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_Tidal_collection_is_emptied_only_when_its_option_is_selected(bool remove)
    {
        var tokenFile = Path.Combine(fixture.Root, $"token-{remove}.json");
        await File.WriteAllTextAsync(tokenFile, """{ "AccessToken": "fake", "ExpiresAt": "2100-01-01T00:00:00Z" }""", Token);

        var tidal = new FakeTidal();
        await using var services = CreateServices(out var errors, tidal, new Dictionary<string, string?>
        {
            ["Integrations:Tidal:ClientId"] = "placeholder",
            ["Integrations:Tidal:TokenCacheFile"] = tokenFile,
        });
        var synchronization = Assert.Single(services.GetServices<IFunctionality>());
        var removal = synchronization.Options.Single(option => option.Name == "Remove collection from Tidal");
        Assert.False(removal.IsSelected);

        foreach (var option in synchronization.Options)
        {
            option.IsSelected = option.Name == "Collection" || (remove && option == removal);
        }

        await synchronization.RunAsync(Token);

        Assert.Empty(errors);
        Assert.Equal(remove ? ["GET", "DELETE"] : ["GET"], tidal.Methods);
    }

    [Fact]
    public async Task The_discography_sync_covers_artists_that_are_not_marked_as_checked()
    {
        var database = fixture.CreateDatabase();

        await using (var context = await database.Service.OpenAsync(Token))
        {
            context.TidalArtists.AddRange(
                new TidalArtist { Artist = new MusicArtist { Name = "Checked" }, TidalId = "1" },
                new TidalArtist { Artist = new MusicArtist { Name = "New" }, TidalId = "2" });
            await context.SaveChangesAsync(Token);
        }

        var writer = new TidalDiscographyWriter(database.Service, NullLogger.Instance);
        var tracked = await writer.EnsureTrackedAsync(Token);
        await writer.MarkCheckedAsync(tracked.Single(artist => artist.TidalId == "1").TidalDiscographyId, Token);

        var toCheck = await writer.EnsureTrackedAsync(Token);

        Assert.Equal(["1", "2"], toCheck.Select(artist => artist.TidalId).Order());
    }

    // Without a ClientId in the configuration every sync fails before its first request.
    private ServiceProvider CreateServices(
        out List<string> errors,
        FakeTidal? tidal = null,
        Dictionary<string, string?>? configuration = null)
    {
        var messages = errors = [];
        var provider = new AppLoggerProvider();
        provider.EntryLogged += entry => messages.Add(entry.Message);

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuration ?? []).Build());
        services.AddLogging(logging => logging.AddProvider(provider));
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
