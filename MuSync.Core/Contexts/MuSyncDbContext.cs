using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MuSync.Core.Entities.Criticals;
using MuSync.Core.Entities.Music.Artists;
using MuSync.Core.Entities.Music.Discographies;
using MuSync.Core.Entities.Music.Histories;
using MuSync.Core.Entities.Music.Playlists;
using MuSync.Core.Entities.Music.Releases;
using MuSync.Core.Entities.Music.Sessions;
using MuSync.Core.Entities.Music.Songs;
using MuSync.Core.Entities.Synchronizations;

namespace MuSync.Core.Contexts;

[SuppressMessage("ReSharper", "UnusedMember.Global")]
public sealed class MuSyncDbContext(DbContextOptions<MuSyncDbContext> options) : DbContext(options)
{
    public DbSet<Critical> Criticals => Set<Critical>();

    public DbSet<MusicArtist> MusicArtists => Set<MusicArtist>();
    public DbSet<MusicDiscography> MusicDiscographies => Set<MusicDiscography>();
    public DbSet<MusicHistory> MusicHistories => Set<MusicHistory>();
    public DbSet<MusicPlaylist> MusicPlaylists => Set<MusicPlaylist>();
    public DbSet<MusicPlaylistSong> MusicPlaylistSongs => Set<MusicPlaylistSong>();
    public DbSet<MusicRelease> MusicReleases => Set<MusicRelease>();
    public DbSet<MusicSession> MusicSessions => Set<MusicSession>();
    public DbSet<MusicSong> MusicSongs => Set<MusicSong>();
    public DbSet<Synchronization> Synchronizations => Set<Synchronization>();

    public DbSet<TidalArtist> TidalArtists => Set<TidalArtist>();
    public DbSet<TidalDiscography> TidalDiscographies => Set<TidalDiscography>();
    public DbSet<TidalHistory> TidalHistories => Set<TidalHistory>();
    public DbSet<TidalPlaylist> TidalPlaylists => Set<TidalPlaylist>();
    public DbSet<TidalRelease> TidalReleases => Set<TidalRelease>();
    public DbSet<TidalSession> TidalSessions => Set<TidalSession>();
    public DbSet<TidalSong> TidalSongs => Set<TidalSong>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        #region Criticals

        var critical = modelBuilder.Entity<Critical>();
        critical.HasKey(entry => entry.Id);
        critical.Property(entry => entry.Source).IsRequired();
        critical.Property(entry => entry.Message).IsRequired();

        #endregion Criticals

        #region Artists

        var artist = modelBuilder.Entity<MusicArtist>();
        artist.HasKey(entry => entry.Id);
        artist.Property(entry => entry.Name).IsRequired();

        var tidalArtist = modelBuilder.Entity<TidalArtist>();
        tidalArtist.HasKey(entry => entry.Id);
        tidalArtist.HasIndex(entry => entry.TidalId).IsUnique();
        tidalArtist.Property(entry => entry.TidalId).IsRequired();
        CascadeOneToOne(tidalArtist, entry => entry.Artist, entry => entry.ArtistId);

        #endregion Artists

        #region Discographies

        var discography = modelBuilder.Entity<MusicDiscography>();
        discography.HasKey(entry => entry.Id);
        CascadeOneToOne(discography, entry => entry.Artist, entry => entry.ArtistId);

        var tidalDiscography = modelBuilder.Entity<TidalDiscography>();
        tidalDiscography.HasKey(entry => entry.Id);
        tidalDiscography.HasIndex(entry => entry.DiscographyId).IsUnique();
        tidalDiscography.HasIndex(entry => entry.TidalArtistId).IsUnique();
        CascadeOneToOne(tidalDiscography, entry => entry.Discography, entry => entry.DiscographyId);
        CascadeOneToOne(tidalDiscography, entry => entry.TidalArtist, entry => entry.TidalArtistId);

        #endregion Discographies

        #region Releases

        var release = modelBuilder.Entity<MusicRelease>();
        release.HasKey(entry => entry.Id);
        release.Property(entry => entry.Title).IsRequired();
        release.Property(entry => entry.ReleaseType).HasConversion<string>();

        var tidalRelease = modelBuilder.Entity<TidalRelease>();
        tidalRelease.HasKey(entry => entry.Id);
        tidalRelease.HasIndex(entry => entry.TidalId).IsUnique();
        tidalRelease.Property(entry => entry.TidalId).IsRequired();
        CascadeOneToOne(tidalRelease, entry => entry.Release, entry => entry.ReleaseId);

        #endregion Releases

        #region Sessions

        var session = modelBuilder.Entity<MusicSession>();
        session.HasKey(entry => entry.Id);

        var tidalSession = modelBuilder.Entity<TidalSession>();
        tidalSession.HasKey(entry => entry.Id);
        tidalSession.Property(entry => entry.Functionality).IsRequired();
        tidalSession.Property(entry => entry.Level).HasConversion<string>();
        tidalSession.Property(entry => entry.Message).IsRequired();
        CascadeManyToOne(tidalSession, entry => entry.Session, entry => entry.SessionId);

        #endregion Sessions

        #region Playlists

        var playlist = modelBuilder.Entity<MusicPlaylist>();
        playlist.HasKey(entry => entry.Id);
        playlist.Property(entry => entry.Name).IsRequired();

        var tidalPlaylist = modelBuilder.Entity<TidalPlaylist>();
        tidalPlaylist.HasKey(entry => entry.Id);
        tidalPlaylist.HasIndex(entry => entry.TidalId).IsUnique();
        tidalPlaylist.Property(entry => entry.TidalId).IsRequired();
        CascadeOneToOne(tidalPlaylist, entry => entry.Playlist, entry => entry.PlaylistId);

        var playlistSong = modelBuilder.Entity<MusicPlaylistSong>();
        playlistSong.HasKey(entry => entry.Id);
        CascadeManyToOne(playlistSong, entry => entry.Playlist, entry => entry.PlaylistId);
        CascadeManyToOne(playlistSong, entry => entry.Song, entry => entry.SongId);

        #endregion Playlists

        #region Songs

        var song = modelBuilder.Entity<MusicSong>();
        song.HasKey(entry => entry.Id);
        song.Property(entry => entry.Title).IsRequired();

        var tidalSong = modelBuilder.Entity<TidalSong>();
        tidalSong.HasKey(entry => entry.Id);
        tidalSong.HasIndex(entry => new { entry.ResourceType, entry.TidalId }).IsUnique();
        tidalSong.Property(entry => entry.TidalId).IsRequired();
        tidalSong.Property(entry => entry.ResourceType).IsRequired();
        CascadeOneToOne(tidalSong, entry => entry.Song, entry => entry.SongId);

        #endregion Songs

        #region Synchronizations

        var synchronization = modelBuilder.Entity<Synchronization>();
        synchronization.HasKey(entry => entry.Id);

        #endregion Synchronizations

        #region Histories

        var history = modelBuilder.Entity<MusicHistory>();
        history.HasKey(entry => entry.Id);
        history.Property(entry => entry.Type).HasConversion<string>();
        CascadeManyToOne(history, entry => entry.Synchronization, entry => entry.SynchronizationId);
        CascadeManyToOne(history, entry => entry.Playlist, entry => entry.PlaylistId);
        CascadeManyToOne(history, entry => entry.Song, entry => entry.SongId);

        var tidalHistory = modelBuilder.Entity<TidalHistory>();
        tidalHistory.HasKey(entry => entry.Id);
        CascadeOneToOne(tidalHistory, entry => entry.History, entry => entry.HistoryId);

        #endregion Histories
    }

    private static void CascadeOneToOne<TDependent, TPrincipal>(
        EntityTypeBuilder<TDependent> dependent,
        Expression<Func<TDependent, TPrincipal?>> principal,
        Expression<Func<TDependent, object?>> foreignKey)
        where TDependent : class
        where TPrincipal : class =>
        dependent.HasOne(principal).WithOne().HasForeignKey(foreignKey).OnDelete(DeleteBehavior.Cascade);

    private static void CascadeManyToOne<TDependent, TPrincipal>(
        EntityTypeBuilder<TDependent> dependent,
        Expression<Func<TDependent, TPrincipal?>> principal,
        Expression<Func<TDependent, object?>> foreignKey)
        where TDependent : class
        where TPrincipal : class =>
        dependent.HasOne(principal).WithMany().HasForeignKey(foreignKey).OnDelete(DeleteBehavior.Cascade);

    private sealed class UtcDateTimeConverter()
        : ValueConverter<DateTime, DateTime>(stored => stored, read => DateTime.SpecifyKind(read, DateTimeKind.Utc));
}