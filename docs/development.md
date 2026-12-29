# MuSync: developer guide

WPF desktop app with one functionality, **Syncing**: a run does the selected syncs one after another.
**Artists** mirrors the artists the user follows into the SQLite database, **Collection** moves the releases saved in the
Tidal collection there (once they are in the database, they are removed from Tidal), **Discography** compares every
followed artist, marked as checked or not, with Tidal and lists the releases missing from the database and the saved ones
Tidal no longer offers, and **Playlists** backs up Tidal playlists, with a history of what changed between runs, and
rebuilds `MuSync-All`, the one playlist on Tidal with the songs of all of them.

Single-user tool, no CI. `MuSync.Tests` holds the unit tests (xUnit); the rest of the verification happens through
throwaway harnesses (see **Verifying changes**). This file is the authority on the code and the data.

## Build

```bash
dotnet build MuSync.slnx -v q --nologo
dotnet test --solution MuSync.slnx
```

The `net10.0` projects need a .NET 10 SDK (10.0.x); a 9.x SDK fails with `NETSDK1045` before compiling anything.
The solution is the one `MuSync.slnx`; an old `MuSync.sln` next to it makes a bare `dotnet build` fail with `MSB1011`.

`global.json` holds one setting, `test.runner = Microsoft.Testing.Platform`, and pins no SDK. xUnit v3 runs on that
platform, and on the .NET 10 SDK `dotnet test` refuses it (`Testing with VSTest target is no longer supported`) unless
the repository opts in; the VSTest packages (`Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`) stay for the IDEs'
test explorers.

Output: `MuSync.App/bin/Debug/net10.0-windows/MuSync.exe`. Packages are centrally versioned in
`Directory.Packages.props` — add versions there, not in the `.csproj`.

`MuSync.App` pins `RuntimeIdentifier` to `win-x64`, so the app is x64-only and carries the native SQLite of that
platform alone (about 10 MB instead of 40 MB with a `runtimes/<rid>` folder for every platform);
`AppendRuntimeIdentifierToOutputPath` is off so the output path stays as above. A `bin` built before the pin keeps
its old `runtimes/` folders until it is deleted.

`app.manifest` makes the app per-monitor DPI aware (v2): a window moved to a monitor of another scale re-lays out at
that scale (checked on this machine, 125% to 100% and back) instead of being bitmap-scaled, which greys the 1 px ink
rules. `MainWindow.SizeToScreen` still reads `SystemParameters.WorkArea`, which WPF converts with the system DPI, so
the first start after a scale change that was not signed out of may open slightly off-size; that case was not observed.

`Resources/MuSync.ico` (a paper M on an ink square, 16, 32, 48 and 256 px PNG frames, the two small ones pure ink and
paper) is the application icon through `ApplicationIcon`: the exe, the dll and the window's title bar carry it. Windows
may keep the old icon on a pinned shortcut until it is pinned again.

The window's frame is black, which WPF has no property for: `MainWindow.PaintFrameBlack` asks the Desktop Window Manager
(`DwmSetWindowAttribute`) for its dark mode, which turns the title and the window buttons white, and for a black border
and title bar. All three need Windows 11; an older one keeps the frame it has. The code `LibraryImport` generates for the
call uses pointers, hence `AllowUnsafeBlocks` in the `.csproj`.

`Directory.Build.props` holds `Nullable` and `ImplicitUsings` for every project (`TargetFramework` stays in
each `.csproj`) and makes every nullable warning an error. It also turns SourceLink off: the repository uses SHA-256
object IDs, and the SourceLink.GitHub of the 10.0.405 SDK fails the build with `SourceRoot.RevisionId ... is not a valid
commit hash` on a 64-character hash. The cost is no source link in the `.pdb`, which a single-user app does not use. `.editorconfig` sets file-scoped namespaces, `var`,
primary constructors and collection expressions to `warning`, which `EnforceCodeStyleInBuild` makes the build
report. An up-to-date build compiles nothing and so reports none of it; add `--no-incremental` to see them.

The IDE is JetBrains Rider. `.idea/.idea.MuSync/.idea` holds its project files: the shared ones are tracked, and the
`.gitignore` inside it keeps the personal ones (`workspace.xml`, `shelf/`, data sources) out, as the root one does with
`*.DotSettings.user`. The `resharper_` rules in `.editorconfig` keep the code style through a Code Cleanup: braces always,
expression bodies, trailing commas, no indentation inside XML docs. Use the *MuSync* profile (`MuSync.slnx.DotSettings`):
the built-in ones do things `.editorconfig` cannot switch off. *Reformat & Apply Syntax Style* drops argument names
(`optional: false`), and *Full Cleanup* also reorders members. One of the rules switches an inspection off, *Possible
performance issues caused by unlimited string length*: it is about SQL Server, where a string without a maximum length
becomes `nvarchar(max)`, while SQLite stores every string as `TEXT` and knows no length.

## Layout

| Project | Holds |
|---|---|
| `MuSync.App` | WPF shell, views, theme resource dictionaries, `appsettings.json`, the host that composes everything |
| `MuSync.Integrations.Tidal` | API client, auth, JSON:API models, the sync, reader, writer and playlist services |
| `MuSync.Core` | entities, the EF Core `MuSyncDbContext`, `DatabaseService` (creates and opens the `.db`), `LogService` (keeps the log in it) |
| `MuSync.Shared` | settings and functionality contracts, app-wide constants, logging provider |
| `MuSync.Tests` | the xUnit tests; references `Core`, `Shared` and `Integrations.Tidal`, never `App` |

`MuSync.Shared` knows nothing about any integration: what only Tidal uses lives in
`MuSync.Integrations.Tidal` (`TidalConstants.GeneratedPlaylists`, `SyncPlaylistsSettings`),
and the integration registers its own settings in `AddTidalIntegration()`.

References run `App` → `Integrations.Tidal` → `Core` → `Shared`, and `App` → `Core` directly, for the DI call, the
`DatabaseService` warm-up in `App.OnStartup` and the `LogService` that the views and the runner take themselves. No
view opens the database.

## Functionalities

A functionality implements `IFunctionality` (`Name` + `RunAsync`) and is registered in the container. `MainWindow` builds
the sidebar from the registrations, in their order: one button right under MENU and one `FunctionalityView` per
functionality. Adding one needs no XAML and no window change. The buttons are radio buttons: the one whose view is shown
stays filled until another is picked.

A functionality's `Options` (none by default) are the check boxes under its name, each a `FunctionalityOption`: a name,
the work it stands for, which returns the summary to log, and whether it is selected. They are disabled during a run, and
a change lasts until the app closes. **Syncing** has one per sync, listed alphabetically, which is also the order they run
in: Artists, Collection, Discography, Playlists. All are selected except Discography, which takes about ten minutes and,
when it is selected, keeps Playlists waiting that long.

Each view owns its log box: it subscribes to `AppLoggerProvider.MessageLogged` only while its own run is in
flight, so one functionality's output never lands in another's box. They do share one session at a time in the
database (see **Logging**), so a running view disables the other views' Run buttons — and `FunctionalityRunner`
turns away any run while its own Run button is disabled. The window's
taskbar button shows the indeterminate progress state for as long as a run is in flight (`MainWindow.Register`, off
the same `RunningChanged`); there is deliberately no elapsed-time timer, status line or warning counter.

The box follows the end of the log only while the reader is at the bottom. `FunctionalityRunner` keeps that flag
current from the box's scroll events, not from its geometry at flush time (a view that is not shown is not measured,
so a geometry check would latch it off): a change of the content or of the window is not the reader scrolling. A box
scrolled up stays where it is, also across showing another view and coming back, and one at the bottom catches up with
the next line. The cost: a reader who scrolled up and left does not see the run's last line (a summary, `Canceled`,
`Error`) come into view. Scrolling back down follows again, and the next run starts at the end.

The view that owns a run shows a Cancel button beside its Run button, for as long as that run is in flight and in no
other view. Run does not turn into Cancel, because its `IsEnabled` is the lock between views. Closing the window
cancels the same way. A cancel ends the whole run: what the earlier syncs saved stays, the later ones do not start.
Nothing rolls a cancelled run back, so it can leave:

- **Playlists:** the backup is one `SaveChanges`, so a cancel during the fetch or during the write leaves the
  database as it was.
- **The combined step** (after that write): a cancel changes Tidal and records nothing: the combined playlist
  is built before the previous one is deleted, so a cancel while it is being filled leaves a half-filled playlist of
  that name beside the complete one (the next run finds both by name and deletes them once its own is built), and no
  `Combined` rows are written. The stored content of `MuSync-All` stays that of the last recorded build, so the next
  successful build writes the net difference. A cancel leaves no row of its own (the line `Canceled` is not stored), so
  its only traces are the `Music_Sessions` row and the extra `MuSync-All` on Tidal; a synchronization without a `Combined`
  row proves nothing, because a rebuild identical to the last one writes none either. An *error* inside the rebuild is
  saved in `Tidal_Sessions`.
- **Collection:** the database write is one `SaveChanges`, whole or not at all. A cancel in the removal leaves
  part of the releases in Tidal's collection, and the next run stores them again (matched on `TidalId`) and removes
  what is left, so the removal can be repeated.
- **The other writers** also commit with one `SaveChanges` (Discography has two, the rows of new artists first and
  `IsUpdated` once all are compared, so a cancel between them stores nothing of what the log already lists): no cancel
  leaves half a write.

The token also reaches the sign-in wait (`GetAuthorizationCodeAsync`, 5 minutes), which stops its listener when the run
is cancelled.

An error ends only its own sync: it is logged and the next one starts. That includes a sign-in that was not completed,
so each of the remaining syncs asks for it again.

A sync service does nothing but orchestrate; the work is split by direction, so
the name says where the data goes:

- **`...SyncService`** — the entry point, one per sync (`TidalPlaylistsSyncService`,
  `TidalArtistsSyncService`): read, write, return the summary of what changed. `TidalSyncService` is the functionality
  that runs them and logs those summaries.
- **`...Reader`** — platform in (`TidalLibraryReader`, `TidalArtistsReader`).
- **`...Writer`** — data out, wherever it goes: the database (`TidalArtistsWriter`, `TidalPlaylistsWriter`) or back
  to the platform (`TidalCombinedPlaylistWriter`).

Each sync owns a folder under `MuSync.Integrations.Tidal/Services/` — `Playlists`, `Artists`,
`Collection`, `Discographies` — with its sync service, reader and writers, `Syncing` holds `TidalSyncService` and `Auth`
holds `TidalAuthService`. Nothing sits loose in `Services/`. What more than one sync needs is a service of
its own instead of a copy: `TidalApiClientFactory` (in `Clients/`) builds the API client for a run, so no sync
service touches `IHttpClientFactory`.

A synchronization reports what it added and what it removed, not what it "updated": Tidal's follower counts
move constantly (13 of 14 artists changed within three days), so an update counter is nonzero on every run
and says nothing.

Flow of **Syncing**: `FunctionalityView` → `TidalSyncService` → the selected syncs, always in alphabetical order:
Artists, Collection, Discography, Playlists. Discography has to stay behind Artists and Collection, because it reads what
they have saved.

Flow of **Playlists**: `TidalPlaylistsSyncService` →
`TidalPlaylistsWriter.EnsureReadyAsync` (the preflight, before any request) → `TidalApiClient` →
`TidalLibraryReader` → `TidalPlaylistsWriter.WriteAsync` → `DatabaseService` (writes `MuSync.db`) →
`TidalCombinedPlaylistWriter` → `TidalPlaylistsWriter.WriteCombinedAsync`.

The combined playlist (`MuSync-All`) holds every song of the backed-up playlists once, in random order. Every Playlists
run builds it anew, in another order, also when nothing changed, which takes about 40 s; a link to it works until the
next run, because the new playlist has an id of its own.

Flow of **Artists**: `TidalArtistsSyncService` →
`TidalApiClient` → `TidalArtistsReader` → `TidalArtistsWriter` → `DatabaseService`
(writes `MuSync.db`).

Flow of **Collection**: `TidalCollectionSyncService` → `TidalAuthService` (whether the token may write; nothing is read
otherwise) → `TidalApiClient` → `TidalCollectionReader` → `TidalCollectionWriter` → `DatabaseService` →
`TidalCollectionRemovalWriter`, which takes the releases just stored out of the Tidal collection. The removal starts only
after the database write has committed (a write that fails ends the sync before it) and covers nothing the reader did not
return with its details, so a release that was not stored is never removed.

Flow of **Discography**: `TidalDiscographySyncService` → `TidalDiscographyWriter`
(tracks every `Tidal_Artists` row, hands over all of them and the releases saved in `Tidal_Releases`)
→ `TidalDiscographyReader` (Tidal's side: the releases of each artist, reduced to the ones the database misses, and the
saved ones Tidal no longer offers) → `TidalDiscographySyncService`, which logs each artist as soon as it is compared →
`TidalDiscographyWriter` again, which stores `IsUpdated` once all are.

The reader asks for the details of 20 releases at a time, so the last releases of an artist wait for those of the next
one. Asking artist by artist would show each a moment earlier and take more requests (up to 192 instead of 131 for the
releases saved on 2026-12-30 alone), and the time of a run follows their number (see
[performance-notes.md](performance-notes.md)).

No flow mentions signing in: every request gets its token from `TidalAuthHandler` — see **HTTP pipeline**.
`TidalSyncService` still calls `TidalAuthService.AuthorizeAsync` itself before every sync and discards the token it
returns: a sign-in the handler does itself runs under the 60 s `HttpClient.Timeout`, so a browser sign-in that takes
longer fails there with the framework's timeout message, while this call waits the 5 minutes. Collection calls it too,
because the scope check that follows needs a loaded token. `TidalAuthService.GetUserId` has no caller since the Tidal
user id left the backup.

`FunctionalityRunner`, which every view runs through, opens a session for every run and closes it after the
run's last log line, so a functionality never does it itself.

## Logging

`AppLoggerProvider` (`MuSync.Shared`) is the one logger provider the application adds besides the debug
output, and it writes no file. It hands every message to whoever listens:

- `MessageLogged`, every message, formatted — the log box of the view whose run is in flight;
- `EntryLogged`, warnings and above as a `LogEntry` (UTC) — `LogService` in `MuSync.Core`, which keeps them in
  the database.

Every message of a sync starts with its name, `[Artists] 111 artists in the database, 0 new, 0 unfollowed`, in both
places. `TidalSyncService` runs each sync in a log scope that is a plain string, and `AppLoggerProvider` puts such a
scope in front of the message, so the warnings of the HTTP handlers carry it too. The scopes `HttpClient` opens for its
requests are not strings and are skipped.

**A sync logs one information message, the summary it returns, or `Error` when it failed.** It logs both when it
failed after a save (the rebuild of `MuSync-All`, the removal from the Tidal collection): the next run no longer sees
what that save changed. Discography also logs its findings artist by artist, before the summary. Nothing announces a step
or counts progress, so the box stays empty until there is a result; that the run is alive shows on the taskbar button.
Warnings (a playlist that could not be read, a release without details) still come as they happen. The summary of
Playlists goes on, one line each, with what differs from the previous run: the new playlists, those that lost or gained
songs, and the deleted ones. It always ends with the combined playlist: how many songs it holds, what differs from its
last recorded build, or `unchanged`, and the songs Tidal refused (`!`), in every run as long as a playlist holds them.
Its songs are listed by artist and title, those of the other playlists in the order of the playlist.

```
[Playlists] 58 listed, 1 new, 1 modified, 1 deleted; songs: 4 added, 1 removed (synchronization 120)
  Rock: 40 -> 41 songs
    - Artist - A song that left
    + Artist - A song that joined
    + Artist - Another one
  Chill: new, 2 songs
  Jazz: deleted
  MuSync-All: 3284 -> 3286 songs, 4 refused by Tidal
    - Artist - A song that left
    - Artist - The one song of Jazz
    + Artist - A song that joined
    + Artist - Another one
    + Artist - The first song of Chill
    + Artist - The second song of Chill
    ! (unknown artist) - A song dropped before its first backup
    ! Artist - A fourth one
    ! Artist - A song the catalogue dropped
    ! Artist - A third one
```

`modified` counts the stored playlists whose songs, order, name, description or access type changed. Only the songs get
lines of their own. The message itself is not stored; the history in the database holds all of it (see **Database**).

`(unknown artist)` is a song without artists in the database: Tidal names none for a song its catalogue has dropped, so
one that was dropped before its first backup never had any (see [tidal-api.md](tidal-api.md)).

Discography logs an artist as soon as it is compared, in the order Tidal lists them: how many releases the database
misses and, when there are at most ten, the releases themselves, then every saved release Tidal no longer offers, both the
newest first. An artist with neither gets no line:

```
[Discography] First artist: 2 not checked yet
    2026-11-14  SINGLE  A new single
    2024-02-09  EP      An older EP
[Discography] Second artist: 37 not checked yet
[Discography] Second artist: 1 saved but no longer available on Tidal
    2019-05-17  ALBUM   An album Tidal took down
[Discography] 111 of 111 artists compared with Tidal, 48 with releases not checked yet, 1 saved releases no longer available on Tidal
```

Releases of one title count once, with the newest date. An artist Tidal no longer lists as followed, or lists
without its details, is not compared: a warning names it, and its `IsUpdated` stays as it was.

A saved release is no longer available when Tidal, asked for it by id, leaves it out or returns it as not streamable in
`CountryCode` (see [tidal-api.md](tidal-api.md)). That is only logged, the row stays as it is. A release of two followed
artists is listed under both and counted once in the summary. One that Tidal replaced with a new id is in both lists: gone
under the old id, not checked under the new one. Not covered is a release none of whose artists was compared (13 of the
2619 saved on 2026-12-30 credit no followed artist).

What `LogService` keeps:

- **Warnings and errors, under the session of the run in progress.** `FunctionalityRunner` opens a `Music_Sessions` row
  when a run starts and closes it after the run's last log line, the error that ended the run included; each
  warning or error becomes a `Tidal_Sessions` row carrying the functionality's name. That is `Syncing` for all
  four syncs, told apart by the prefix of `Message`; older rows carry its previous name (`Synchronization`) or the names
  the syncs had as separate functionalities (`Sync playlists`, `Sync collection`, `Sync discography`). A session whose
  `FinishedAt` is `NULL` did not end cleanly: the app died in it, was closed while its run was still going after
  the shutdown timeout, or closing it failed (the box says so).
- **Criticals** (`LogLevel.Critical`) in `App_Criticals`, with or without a session, and not copied into
  `Tidal_Sessions`. The only source today is `App.OnUnhandledException`, on `AppDomain.UnhandledException`,
  which fires for a crash on the UI thread, in an `async void` and on any other thread (each was injected into
  the real exe while it was idle and each left its row; a crash in a run differs only by the open session,
  which keeps `FinishedAt` `NULL`). The write is synchronous, because the process is gone once the handler
  returns. Anything the code catches stays an `Error`; logging a call site as `Critical` is how a new "this
  breaks the app" case gets here.

The reason of a failure is added by `AppLoggerProvider`, not by the call site: a log call that carries an exception
gets `: ` and the message of its **base** exception (`GetBaseException()`) appended, and that text is what the log box
shows and what `LogEntry.Message` — so `Tidal_Sessions.Message` and `App_Criticals.Message` — keeps; `LogEntry.Exception`
stays the full `ToString()`. It is skipped when that message is empty or already inside the text. A catch therefore
passes the exception and writes no `{Message}` of its own: `logger.LogError(ex, "Error")` reads
`Error: SQLite Error 19: 'UNIQUE constraint failed: ...'`, where the outer `DbUpdateException` says only "See the
inner exception". A cancellation is the one exception to the base rule: an `OperationCanceledException` keeps its own
message, because an `HttpClient.Timeout` is a `TaskCanceledException` whose inner chain ends in an OS-localized socket
error ("The I/O operation has been aborted ..."), while the outer message names the timeout. What a wrapper says of
itself reaches the `Exception` column alone: an `HttpRequestException`'s host and port, a `XamlParseException`'s
line and position. A warning that passes a `TidalApiException` carries Tidal's refusal in its text — up to 800
characters of the response body, once per refused chunk in `TidalCombinedPlaylistWriter`. Two places name the reason
themselves because they log without the exception: `TidalRetryHandler` for a transport failure, and
`TidalLibraryReader` for a playlist or a chunk of artists it could not read.

Saving is best effort and never the reason a run fails. A run that cannot open its session carries on without
one, a save that fails (a file that has no log tables yet, a locked file, an unset `MainDataDirectory`) is
reported once per run as a warning in the box, and a critical that cannot be saved is lost. `DatabaseService.Open()`,
the synchronous twin of `OpenAsync`, exists for this: a log call cannot await.

Deliberate gaps, and what they cost:

- Warnings and errors logged while no session is open are not kept; they reach the debug output only. That is the
  shutdown, and a run whose session could not be opened.
- The reverse: a session is a time window, so a warning or error from anywhere in the app logged during a run is saved
  under that run and its functionality.
- `Music_Sessions` carries no functionality, by design: a run that logged nothing, or died, is a row of timestamps that
  cannot say what it was. Only `Tidal_Sessions` names the functionality, on each entry.
- Every entry of a session goes to `Tidal_Sessions`, whatever the functionality, because every functionality is
  Tidal's today. A functionality of a second integration has to say which table is its own before it can log.
- Nothing prunes the three tables.
- Saves are synchronous, on the thread that logged them — about 2–3 ms each when idle (400 from eight threads
  took 0.7–2.3 s, more under load); warnings are few, a burst of hundreds slows the run by that much apiece.
  Opening the session runs on a pool thread (`FunctionalityRunner` wraps `BeginSessionAsync` in `Task.Run`), so the
  Run click returns at once whatever the open costs; closing it when the run ends still runs on the UI thread.
  Opening or closing a session takes 2–6 ms once EF Core is warm, and
  `DatabaseService.WarmUpAsync` makes it so in the background (`App.OnStartup`, once the
  window is idle: a private in-memory database, so it never touches `MainDataDirectory` or the file and logs
  nothing; about 0.7–0.8 s of pool-thread CPU; a failure only reaches the debug output). A click a second or more
  after launch then opens in about 45 ms and closes in about 55 ms (the first touch of the real file, which the
  warm-up cannot cover), against 0.6 s and 0.15 s cold; a click while the warm-up still runs does the cold work
  itself, in parallel. Measured in a console harness (Release) and, for the whole fail-fast
  Sync collection run, in the real exe through UI Automation: from the click to the error line 0.57–0.68 s cold and
  0.18–0.23 s warmed, with the longest stall of the window (UI Automation's own calls included) 0.10–0.12 s cold
  and 0.10–0.14 s warmed, against 0.49–0.58 s and 0.17–0.20 s while the open was still on the UI thread; the
  run is not shorter, the open only no longer holds the window. **A database file locked by a write transaction
  makes any of these wait `AppConstants.Database.LockTimeoutSeconds` (10 s, the SQLite default was 30 s) before
  it fails** (measured with a second connection holding the lock). The open at the Run
  click waits on its pool thread: with the file locked the click handler returned in 0 ms and the window's longest
  stall was 48 ms (in-process, against 10.1 s with the open on the UI thread), while the run itself starts only
  once the wait is over, without a session. The session close and a crash still wait on the thread they run on:
  the window freezes at the end of a run, and a crash waits that long to leave its row. The data writers
  wait the same way. The wait is per blocked write, not per run: every logged warning and the session close wait
  it again. The constant is never 0, which waits without limit.
- A crash leaves no row when it comes before `OnStartup` has registered the handler (`App.InitializeComponent`,
  which loads `App.xaml` and `Theme.xaml`, runs first), after `OnExit` has disposed the host, or as a stack
  overflow or `FailFast`, none of which raise `AppDomain.UnhandledException`. The one startup failure that is
  reported is a host that cannot be built: `OnStartup` builds it first, and a configuration that does not load (a
  missing comma, an unclosed brace, an empty file, an unescaped backslash in a path) ends in a message box with
  the file, the line and the position, exit code 1 and no database. The box is the plain, unthemed OS dialog, and
  nothing is logged because there is no logger yet. The Windows Application event log keeps its own entry for an
  unhandled exception (.NET Runtime 1026, seen for each of the three injected ones).
- Cancel and closing the window both cancel the run in flight, and `FunctionalityRunner` logs that as the information
  line `Canceled`, which is not stored. Closing the window then waits for the whole run — the session close included, and
  a run whose session is still being opened — for `ShutdownTimeout` (5 s) and logs
  `Tasks shut down correctly`; a run still going after that is given up on (`Error while closing the window`) and
  its session keeps `FinishedAt` `NULL`. A request that exceeds `HttpClient.Timeout` (60 s, the retry waits included)
  also surfaces as `TaskCanceledException`, but the run's own token is not cancelled then, so it is an `Error`
  with the framework's message, saved under the session like any other.

## HTTP pipeline

Everything that happens *around* a Tidal request lives in `DelegatingHandler`s on the named client, not in
the caller:

```
TidalApiClient → TidalRetryHandler → TidalAuthHandler → the network
```

- `TidalAuthHandler` puts the bearer token on every request and, on a `401`, forces one refresh and sends
  it again. **A service that talks to Tidal never sees a token.**
- `TidalRetryHandler` waits out `429` and `5xx` (`Retry-After`, else exponential) up to
  `TidalConstants.Limits.MaxRequestAttempts`. A `GET` that fails in transport (`HttpRequestException`: DNS,
  connect, an answer cut off before its headers) is sent again the same way, with the exponential wait (2, 4 and
  8 s at four attempts, so about 14 s of outage is covered); a `POST` or `DELETE` never is, because it may already
  have been carried out. Anything else it hands straight back. Every attempt and wait shares the 60 s
  `HttpClient.Timeout`, and a body cut off after the headers is read outside the handler, so it is not retried. A retry
  is logged as a warning, except after a `429`: Tidal answers dozens of requests in every run with one, so it is a
  `Debug` line, which the app's filter drops.
- `TidalApiClient` is left with one job: send, and turn the answer into a `TidalApiDocument` or a
  `TidalApiException`.
- Retry sits **outside** auth so every attempt re-runs the token check. `TidalAuthService` therefore needs
  an HTTP client that does *not* carry the auth handler — that is what `TidalConstants.AuthHttpClientName`
  is for; asking the API client for a token would call the handler that needs the token.

The clients are built per run by `TidalApiClientFactory`, which asks `IHttpClientFactory` for
`TidalConstants.HttpClientName`, so the handlers come along without the caller arranging anything.

## Conventions

- C# 14 / .NET 10: primary constructors, collection expressions, file-scoped namespaces, `extension`
  members (see `ServiceCollectionExtensions`).
- Services are plain `sealed` classes. Some are DI singletons (`TidalPlaylistsSyncService`), some are constructed
  inline per run with already-resolved values (`TidalLibraryReader`) — follow whichever the neighbours use.
- **Never touch `IOptions<T>.Value` in a constructor or a field initializer.** Reading it validates, and
  validating while the container is built turns a half-filled `appsettings.json` into a crash at launch
  instead of a message in the log box. `DatabaseService` and `TidalAuthService` both read settings through
  a property, per call.
- **Comments only where they explain a non-obvious "why".** No narrating what the code already says.
- English identifiers, English log messages.
- **Every word of a test name starts with a capital letter**, joined by underscores:
  `A_Cancel_Ends_The_Whole_Run_And_Is_Not_Logged_As_An_Error`.
- An entity property is `init` unless something changes it on a stored row, then it is `set`.
- **Pass the exception to the logger, never repeat its `{Message}`** — `AppLoggerProvider` appends the reason (see
  **Logging**), so a template that ends in a reason reads twice or, worse, names the useless outer message. Write the
  template so that a `: reason` after it reads naturally.
- Prefer minimal diffs over unrelated refactors.
- **Shared helpers, so the copies cannot drift apart:** `MuSyncDbContext.CascadeOneToOne` / `CascadeManyToOne` (every
  relationship of the model, all cascading), `SessionRows` (the two writes of a session row, for `LogService` and the
  warm-up), `TidalApiQuery` (a path with an escaped id, and the `filter%5Bid%5D=` query), `TidalApiResource`'s
  `ReadString` / `ReadInt32` (every attribute, meta and link read) and `TidalAuthService.SplitScopes`. Each replaced
  copies that were identical; the EF model, the DDL, the requests to a fake Tidal, the mapped library and the session
  rows were diffed before and after and came out the same.
- **Deliberately not unified** (looked at and rejected; reopen only with a new reason): a generic paging or
  "collection items" helper for the readers (deduplication differs on purpose, and `TryGetValue` versus
  `GetValueOrDefault` is a choice per site); a generic merge-by-`TidalId` writer (each writer's policy is a documented
  rule); an interface or base class for `ToNewRow` / `ApplyTo` or for the entities (the rules differ, a base class can
  change the column order, and `[Table]` is the only mapping an entity carries); wrapping open plus `SaveChanges` in
  `DatabaseService` (it would hide how many commits a writer makes and its `CancellationToken.None`); merging `Open()`
  and `OpenAsync`; merging `SaveCritical` and `SaveToSession`; constants that only happen to be equal (both chunk sizes
  are 20, both separators are `,`); the `{ data: [{ id, type }] }` payload of the collection removal and the combined
  playlist (one of them empties the collection); the order of stored playlist content (`Position`, then `Id`), defined
  twice in `TidalPlaylistsWriter` and the input of its diff.
- The main window has no pixel size: `MainWindow.SizeToScreen` takes 80% × 70% of the primary screen's work
  area, with a minimum of 45% of it, and centres it there itself — `CenterScreen` would pick the monitor under
  the cursor, not the one the size was taken from. A view must not assume a fixed size.

## Configuration

Configuration, logging and DI are composed by a `HostApplicationBuilder` in `App.CreateHost`, with
`DisableDefaults = true`: the host adds no sources and no providers of its own, so what is read and where
it is logged stays written down in one place. The host is built but never started — there are no hosted
services, and its console lifetime has no place in a window.

`MuSync.App/appsettings.json`, three top-level sections whose names come from `AppConstants.AppSettings`:

```
General            -> GeneralSettings          (MainDataDirectory)
Integrations:Tidal -> TidalSettings            (ClientId, ClientSecret, Scopes, RedirectUri, TokenCacheFile, CountryCode)
Functionalities:Sync_Playlists -> SyncPlaylistsSettings  (IgnoredPlaylists; in MuSync.Integrations.Tidal)
```

Adding a setting class: implement `ISettings` (static `SectionName`; implement `Validate()` only when a value is
required, it does nothing by default), register with `services.AddSettings<T>()`. `appsettings.local.json` overrides
and is gitignored.

`ClientSecret` is optional: when it is set, every token request carries it as Basic authentication
(`TidalAuthService`). Like `ClientId` it belongs in `appsettings.local.json`; the tracked file leaves both empty.

`AddSettings` binds with `ErrorOnUnknownConfiguration`: a key in a bound section that its class has no property
for — in `appsettings.json`, `appsettings.local.json` or a `MUSYNC_` variable — makes the read of that class throw,
naming the key and the class but not the file. The removed `CreateCombinedPlaylist` and `DiagnosticMode` are such keys
now: left in a local file, either stops Playlists.
An unknown key under `General` fails the read `DatabaseService` makes at every open, so it blocks every
run that touches the database until it is fixed. **A mistyped section name is still ignored silently**:
`Functionalities:Sync_Playlist` is not a section of any class, so nothing checks what is under it. The same goes for
the removed `Functionalities:Sync_Collection`: left in a local file, it changes nothing.

Emptying the Tidal collection is neither a setting nor an option: the Collection sync does it after every successful save,
and it is the one thing that makes the app change that collection. It needs `collection.write`, which
is in the tracked `Integrations:Tidal:Scopes` (a new scope forces a new sign-in, and the app has to have it enabled at
developer.tidal.com). The
Collection sync checks the granted scope before it reads anything and stops with a message when the token lacks it, so a
missing scope never leaves a finished import and a bare `403`. A run removes everything it has just read and stored. A
release that was stored before is overwritten with Tidal's current data, because the database is where it lives from
now on.

The database is `AppConstants.Database.FileName` in `MainDataDirectory` — see **Database** below. The log lives
in it too (see **Logging**); there is no `log.txt` any more, and an old one in the data directory is just a
leftover.

`TidalConstants.GeneratedPlaylists.GetGeneratedPlaylistNames()` lists playlists the app creates itself;
`ResolveIgnoredPlaylists()` always folds them in so a backup never mirrors the app's own output.

## Database

EF Core 10 over SQLite, one file at `MainDataDirectory/MuSync.db`. `DatabaseService.OpenAsync` creates the
directory, the file and the schema, and hands back a context the caller owns for its unit of work.

One file holds every integration's data, in two layers:

- a **general** table for what the application knows about a thing wherever it came from —
  `Music_Artists` is the artist and the name. **It is only ever added to.** The name is written once,
  when an integration first reports the artist, and no later synchronization touches it: this table is
  the application's own record, not a copy of what a platform says today;
- an **integration** table for one platform's view of it — `Tidal_Artists` keys on its own `Id`,
  points at the general row through a unique foreign key, and carries the platform id (`TidalId`, unique,
  what a synchronization matches on) plus what only Tidal knows: followers, roles, picture, url, follow
  date. A second integration adds a table, never a column to someone else's.

Every table name carries a prefix and says which layer it is: integration tables name their integration (the entity is
`<Integration><Thing>` carrying `[Table("<Integration>_<Things>")]`), general tables name their domain — `Music_` for
what the application knows about music (`Music_Artists`, `Music_Discographies`, `Music_Histories`, `Music_Playlists`,
`Music_PlaylistSongs`, `Music_Releases`, `Music_Songs`, and `Music_Sessions`, placed there by choice although a
session is a run, not a piece of music) and `App_` for the application's own bookkeeping (`App_Criticals`,
`App_Synchronizations`). That attribute is the only mapping
living on an entity — keys, indexes, relationships and the enum-to-text converters stay in `OnModelCreating` — and
the name is written out rather than derived from the class, because `EnsureCreated` answers a silently renamed
table with an empty one instead of an error.

An entity is named by its segment and its thing: `<Segment><Thing>` for a general entity of the music segment
(`MusicArtist`, `MusicPlaylist`, `MusicSong`; a join takes the two things it joins, `MusicPlaylistSong`) and
`<Integration><Thing>` for an integration entity (`TidalArtist`), so a class name is its table name without the
underscore and the plural. The music entities, general and integration alike, live in `Core/Entities/Music/<Things>/`,
namespace `MuSync.Core.Entities.Music.<Things>` (`Music/Artists/` holds `MusicArtist` and `TidalArtist`); the same prefix
is on the `DbSet`s of the general entities (`MusicArtists`) and on the enums of the segment (`MusicReleaseType`,
`MusicHistoryType`). Foreign key properties (`ArtistId`) keep their names because they are the column names; navigation
properties (`Artist`) kept the plain noun by choice, and renaming them would not touch the schema. The
`App_` entities are not renamed (`Critical`, `Synchronization`, folders `Criticals/` and `Synchronizations/` straight
under `Entities/`): only the music segment was renamed, so the naming is lopsided on purpose, and `AppCritical` and
`AppSynchronization` would be a mechanical change. The plural is not decoration — a namespace named like a type
(`Services.Discography`) wins over the type inside the enclosing namespace, which is what once forced a
fully-qualified `Core.Entities.Discography`. The integration's API models are `Tidal` + `Music` + thing
(`TidalMusicArtist`, `TidalMusicRelease`), beside the entity `MusicArtist`; the names differ, so the code that maps one
to the other needs no qualified names. `.gitignore` carries an exception for `Core/Entities/Music/Releases/`, because the
Visual Studio template ignores every directory called `Releases`.

Deleting a general row cascades to the integration row, but a synchronization never deletes one: when the
collection no longer lists an artist, only the `Tidal_Artists` row goes. The general row stays,
because Tidal dropping an artist does not unmake what the application knows about them. A read that returns no
artists removes nothing and logs a warning, because an empty answer is as likely a broken one and the removal
would take the hand-set `IsChecked` flags with it (the cascade); unfollowing the last artist is therefore
mirrored only after another artist is followed.

The consequence, and it is deliberate: unfollowing and following again leaves the old general row behind and
writes a second one, since nothing links them any more. Matching an artist across sources is a feature of
its own (and must not be done on the name — bands share names); until it exists, a re-follow costs a
duplicate in the general table.

`Music_Releases` / `Tidal_Releases` follow the same split: the general row holds what any platform could tell
(title, artists, `MusicReleaseType`, release date, track count, duration); the Tidal row holds the `TidalId`,
the `Barcode`, when the release was added to the Tidal collection, and `TidalArtists`. That last column is the
link from a release to the artists: the `TidalId` of every artist Tidal credits it to, comma-separated
(`TidalRelease.ArtistIdSeparator`) — the same ids `Tidal_Artists.TidalId` holds. It is text and not a foreign
key on purpose: a release also names artists the user does not follow, so there is often no `Tidal_Artists` row
to point at. The cost is that finding a release by artist is a string match, not a join.

**The Collection sync never deletes a Tidal row.** A release that leaves the Tidal collection — unliked by hand or
removed by the sync itself — stays in the database, because moving it here is the point, and its
`TidalId` is what later features match on. It adds new releases and overwrites a release it already stores (matched on
`TidalId`, general row included). A row stored before `TidalArtists` existed has it empty until
it is overwritten that way or deleted and imported again — which works only for a release still
in Tidal's collection, and the removal takes releases out of it. Copy `MuSync.db` first (see the
backup below).

`Music_Discographies` / `Tidal_Discographies` track, per followed artist, whether the user has gone through the
artist's whole discography. The general row only points at the `MusicArtist`; the Tidal row adds `IsChecked` (set by
hand in a view the app no longer has; nothing sets it until a view of the catalogue does) and `IsUpdated` (`null` until
the first check, then whether the artist has a
release — album, EP or single, no recognized compilation, streamable in `CountryCode` — that is missing from
the collection saved in the database). The Discography sync creates the missing rows for every
`Tidal_Artists` row and checks every artist, whatever the two flags say, without touching `IsChecked`.

"Saved" means a `Tidal_Releases` row, not an entry in Tidal's collection: the Collection sync
empties Tidal's collection after the import, so only the database still knows what the user has. The price
is that a release liked in Tidal counts as missing until the Collection sync has stored it, and that an empty
`Tidal_Releases` makes every release of every artist missing — the reader logs a warning then.

**After a Collection sync `MuSync.db` is the only copy** of what the collection held. It is also the only copy of the
`IsChecked` flags typed in by hand and of the playlist backup and its
history; nothing backs it up. The tracked `appsettings.json` sets `MainDataDirectory` to
`D:\Programowanie\Repozytoria\GitHub_karol.janeczko@outlook.com\MuSync\MuSync-Cache`, inside this working tree, and `.gitignore` lists `MuSync-Cache/`, so
`git clean -fdx` or deleting the repository folder erases it; a worktree or a clone elsewhere does not, and its
tracked path still points here. Back it up before anything risky. With the
app closed, copy the whole folder — `MuSync.db`, its `-wal` if there is one, and the old `Tidal/` snapshot folders,
which are an archive of the JSON-era backup that no code reads any more — into a folder that does not exist yet (a
second copy into an existing one nests inside it and leaves the older `MuSync.db` at its root), named by date:

```powershell
Copy-Item D:\Programowanie\Repozytoria\GitHub_karol.janeczko@outlook.com\MuSync\MuSync-Cache -Destination E:\Dane\Backupy\MuSync-2026-10-11 -Recurse
```

With the app open, Python's `sqlite3` backup API copies the database alone, consistently (no `sqlite3` command-line
tool is installed):

```powershell
python -c "import sqlite3,sys; s=sqlite3.connect(sys.argv[1]); d=sqlite3.connect(sys.argv[2]); s.backup(d); d.close(); s.close()" D:\Programowanie\Repozytoria\GitHub_karol.janeczko@outlook.com\MuSync\MuSync-Cache\MuSync.db E:\Dane\Backupy\MuSync-2026-10-11.db
```

`MainDataDirectory` is used exactly as written: `%LOCALAPPDATA%` is not expanded, it makes a folder of that name
under the working directory with an empty `MuSync.db` in it. If the data ever moves, move the whole folder, write the
new path out in full in `appsettings.local.json`, rebuild so that file reaches `bin`, and take a first run that reports
every playlist as new as the sign the path is wrong.

`Music_Playlists` / `Tidal_Playlists` and `Music_Songs` / `Tidal_Songs` follow the same split, and are the playlist
backup. A playlist is its name; Tidal's view of it is `Tidal_Playlists` (`TidalId`, description, type, access type, dates,
url, `DeletedAt`). A song is title, artists, album and duration; `Tidal_Songs` adds `TidalId` and `ResourceType` (a track
id and a video id are separate number spaces, so the pair is unique), version, ISRC, explicit, bpm, key, tags, copyright,
popularity and url. `Music_PlaylistSongs` joins them, one row per occurrence with position and Tidal's `addedAt`; it is the
current content and the only thing the next run diffs against. `MuSync-All` is a `Music_Playlists` row with no Tidal row: its
`Music_PlaylistSongs` are the distinct items Tidal accepted into the last recorded build, and its history is `SongAdded` /
`SongDeleted` plus `Combined` / `CombinedSkipped`, written only when a build differs from the previous one (its Tidal id
changes on every rebuild and is never a difference). `App_Synchronizations` is the header of a committed Playlists sync
(one column, `FetchedAt`; it exists only for a run whose backup committed) and `Music_Histories` is its log, one row per
change, the way `Tidal_Sessions` is the log of `Music_Sessions`. A change is split like everything else: `Music_Histories`
holds what happened and where (its synchronization, its playlist, the song when it concerns one, the `Type`) and
`Tidal_Histories`, one row per change through a unique foreign key, holds Tidal's account of it, the `Field` that changed
and its old and new text (Tidal ids for `Combined`, Tidal's reason for `CombinedSkipped`). The time of a change is the
`FetchedAt` of its synchronization. Unlike `Music_Artists`, `Music_Playlists.Name` and the `Music_Songs` columns are
overwritten when Tidal says otherwise: a rename is the user's, and every change of name, description, access type or order
leaves a row.

| `MusicHistoryType` | Written when | Song | Field / old / new (`Tidal_Histories`) |
|---|---|---|---|
| `PlaylistAdded` | a listed Tidal id has no row, a deleted one is listed again, or the combined step creates `MuSync-All` | – | – |
| `PlaylistModified` | name, description or access type differs (one row per field); or `Field = Order` when the inserts and removals of the run cannot explain the new sequence | – | the field and its old and new text (`Order`: none) |
| `PlaylistDeleted` | a stored playlist is neither listed nor ignored: `DeletedAt` is set and its songs stay | – | – |
| `SongAdded` / `SongDeleted` | an occurrence appeared in / left a playlist whose songs were read without an error (a new playlist's first read is a baseline of `SongAdded` rows) | the song | – |
| `Combined` | a combined build differs from the last recorded one; a build Tidal refused as a whole (it keeps the previous playlist) records nothing | – | old: the deleted Tidal ids, new: the built id |
| `CombinedSkipped` | one per song a `Combined` build left out, written with it | the song | new: the reason |

Volatile data never produces a row, as with the follower counts: popularity, `LastModifiedAt`, positions, and every
field of a song. A playlist whose songs could not be read (`SongsRead` false) keeps its stored content and writes no
song rows, so a transient `429` never becomes hundreds of false `SongDeleted` for that playlist (`MuSync-All` is another
matter, see the gaps); an empty answer for the whole library
deletes nothing; a playlist the reader skipped by name (`IgnoredPlaylistIds`) is frozen, not deleted. Reading "what is
on Tidal now" means `DeletedAt IS NULL`.

Deliberate gaps of the playlist backup, and what they cost:

- **No `SongModified`.** A retitled song, a new version or ISRC overwrites the row and leaves no trace. Adding the type
  later is free, the column is text.
- **Every change has a `Tidal_Histories` row, empty or not.** A `SongAdded` carries no field and no values, so most of the
  rows are an id and a foreign key (about 5.9k of them for the first run), and the second row per change costs time on
  that run: in the replay harness the first write of 2884 occurrences takes 2.2-3.2 s and the combined step 1.0-1.9 s
  (several runs, noisy; one run before the split gave 2.1 s and 0.65 s, a build that is gone), and the runs
  after it little. It is
  there so that the row says where the change came from, as `Tidal_Artists` does for an artist: nothing checks that a
  `Music_Histories` row has one, and a change a second integration records would carry its own table's row. The old and
  new text of a rename sits there too, though the name itself is general: one place for the values, not one per field.
- **A reorder is one value-less `PlaylistModified` (`Field = Order`).** The previous order is not kept; membership at an
  earlier run can be replayed from the history, order cannot. `MuSync-All` has no `Order` row: its order is random.
- **The first run is a baseline**: every playlist `PlaylistAdded` and every occurrence `SongAdded` (about 2.9k rows,
  about 5.9k with the combined playlist). The old JSON snapshots are not imported, so the history starts with the first
  database run. A query for real additions excludes playlists added in the same synchronization and `MuSync-All`, whose
  additions repeat those of the playlists that feed it. Even then a new playlist whose
  read failed (or a stored one that was ignored and is not any more) gets its `SongAdded` rows in a later run, without a
  `PlaylistAdded` beside them, and they read as real additions.
- **The header is lean**: no Tidal user id, no totals, no link to `Music_Sessions` (the warnings of a run are found by time
  window; runs are exclusive). Another Tidal account reads as every old playlist deleted and the new ones added.
- **The combined playlist's history is the difference between builds, not a log of builds**, and it is written in a
  second transaction after the Tidal calls: an error or cancel inside the rebuild leaves Tidal changed and no row, and
  the next successful build writes the net difference. A rebuild identical to the last one is invisible, and so is a
  build Tidal refused as a whole (the previous `MuSync-All` stays; a warning in `Tidal_Sessions` says so).
  `MuSync-All` roughly doubles the content and the baseline, and repeats every `SongAdded` / `SongDeleted` of the
  playlists that feed it.
- **The build uses whatever the reader returned, a failed read included.** A playlist whose songs could not be read
  contributes none (or part) of them, so every song only that playlist holds leaves `MuSync-All` on Tidal and reads as
  `SongDeleted`, and `SongAdded` after the next good read: hundreds of rows for one transient failure of a large
  playlist. If every playlist fails to read, there is nothing to keep-previous on (that guard needs candidates), the
  previous `MuSync-All` is deleted and an empty one is built, with a `SongDeleted` per song. The history is true to Tidal,
  the cause is a failed read; the old pipeline rebuilt the same way. The first 15 synchronizations logged no such read.
  Every run builds the playlist by design, so skipping the rebuild is no way out; taking the stored songs of a playlist
  that could not be read would be one, and is an open decision.
- **`CombinedSkipped` compares songs, not reasons**, and the rows of the latest `Combined` are the baseline of the next
  comparison, so deleting them by hand makes the next build look changed once. In the database a song the catalogue
  dropped is visible only through these rows; the log of every run names it.
- **A playlist that left Tidal keeps its songs** and gets one `PlaylistDeleted`, no `SongDeleted` per song: every reader of
  "what is on Tidal now" filters `DeletedAt IS NULL`. **An ignored playlist is frozen, silently**: not refreshed, not
  deleted, no row; un-ignoring it catches up in one run, attributed to that run.
- **"Read without an error" is not "read completely".** A `2xx` answer that is short or empty (no exception) is taken as
  the playlist's content, so every stored song of it is written as `SongDeleted` and comes back as `SongAdded` with the
  next good read. Tidal's own `numberOfItems` is mapped but compared with nothing and not stored (the old JSON kept it);
  in each of the four old exports it equals the tracks read for 52 of 52 playlists that carry it (the two empty ones
  omit it), so comparing it with the songs
  read, and treating a mismatch as `SongsRead = false`, is the cheap guard; it is left out because it freezes a playlist
  if Tidal ever counts items it does not return. Still an open decision.
- **A song is a Tidal item, nothing more**: a re-release or a second Tidal id of one recording is a separate `MusicSong`, and
  nothing matches on ISRC or title.
- **Duplicates are paired first-with-first.** Removing the first of two identical copies is recorded as removing one
  copy, and the survivor's `AddedAt` is refreshed silently.
- **Cascade deletes**: a hand-run delete of a `Music_Playlists`, `Music_Songs` or `App_Synchronizations` row erases the
  history that points at it (and, through it, its `Tidal_Histories` row), and a `Music_Playlists` or `Music_Songs` row also
  the stored content (`Music_PlaylistSongs`) and its Tidal row; the next
  run then records that content again as additions, which a query for real additions counts. Nothing prunes the new
  tables (roughly 5–6 thousand history rows a year at one run a day).
- **A first-seen playlist or song without its resource** is stored under a placeholder (`(playlist {id})`,
  `(song {id})`) with no description or access type; when its resource arrives, the real name reads as a
  `PlaylistModified`, and so does each of the description and the access type it carries, up to three rows for a rename
  that never happened. Never seen in the real data (54 of 54 playlists had resources).
- **The new tables reach an old file through a script run by hand** (see below); the preflight stops the run before
  any request when they are missing, and proves existence, not columns.

`Music_Sessions` / `Tidal_Sessions` are the log, and the one pair where the integration table has many rows per general
row: `Music_Sessions` is one Run click (`StartedAt`, `FinishedAt`), `Tidal_Sessions` holds the warnings and errors logged
during it, one row each (`Functionality`, `Level` stored as text, `LoggedAt`, `Message`, `Exception`), pointing at
the session through a plain foreign key, not a unique one. `App_Criticals` stands alone, because a crash can come
outside any session: `LoggedAt`, `Source` (the logger's category), `Message`, `Exception`. See **Logging**.

An entity property is a column: what the table should not keep is not a property of the entity, it stays on
the API model (`TidalMusicArtist.Popularity`).

- **No context in the container.** Everything here resolves from the root provider, where a context from
  `AddDbContext` would live as long as the app and keep every entity it ever tracked, and where
  `AddDbContextFactory` would still leave that scoped registration behind. `DatabaseService` builds one
  per unit of work instead. It also reads `MainDataDirectory` only then, so an unfilled setting is an
  error of the run that needs it — reading settings while the container is built crashes the app at launch
  instead of reporting it in the log box.
- **`EnsureCreated` never alters an existing schema.** Adding a column to an entity leaves the old table
  in place and every query on the new column fails with `no such column`. There are no migrations and no
  `dotnet-ef`: with the app closed, delete the `.db` and let the next run write it again (connection
  pooling holds the file handle for as long as the process lives). After a Collection sync that loses
  the collection for good, because Tidal's copy was emptied, so copy `MuSync.db` first (see the
  backup above). A *new table* does not need that:
  `context.Database.GenerateCreateScript()` prints the DDL, and running the statements of the new tables
  against the closed file keeps everything already stored (the `IsChecked` flags are typed in by hand, and
  releases removed from Tidal cannot be fetched again; the rest can be). Without either, the first query fails with
  `no such table` — for the log tables, a run says `Cannot open a session ... no such table: Music_Sessions` in its box
  and saves nothing. A new *column* is one `ALTER TABLE ... ADD COLUMN` (a `NOT NULL` one needs a `DEFAULT`); a
  column the model no longer maps can stay
  in the file, EF ignores it, or go with `DROP COLUMN` on SQLite 3.35 or newer. Moving a column between tables
  is those two plus an `UPDATE` in between — write it as a script and run it on a copy of the `.db` first.
- **The table names changed once; `docs/sql/rename-tables.py` moves an existing file to them.** The prefixes (see above)
  and the split of `Tidal_Histories` into `Music_Histories` and a new `Tidal_Histories` do not reach a file `EnsureCreated`
  has already made. Until the script has been run, Playlists stops in its preflight, before any request, and names
  the script; the other syncs fail with a bare `no such table: Music_...` at their first query that touches a prefixed
  table (Collection after it has read the whole Tidal collection, Artists and Discography only when they
  have something to write there; otherwise they run on the `Tidal_` tables, which kept their names, and the script
  carries those rows over). Nothing is written by a sync that fails. With the app closed:

  ```powershell
  python D:\Programowanie\Repozytoria\GitHub_karol.janeczko@outlook.com\MuSync\docs\sql\rename-tables.py D:\Programowanie\Repozytoria\GitHub_karol.janeczko@outlook.com\MuSync\MuSync-Cache\MuSync.db
  ```

  It takes under a second on the real file. It first writes a copy of the file next to it (`MuSync.db.before-rename`;
  delete it when satisfied). Then, in one transaction, it rebuilds every table from the model's DDL (embedded in the script)
  and copies the rows under the same ids, compares each table with its original row for row, compares the result with the
  schema `EnsureCreated` writes, and commits only if all of that holds; any problem rolls back and the file is as it was.
  It also keeps the id counters (`sqlite_sequence`) where they were, and vacuums at the end, because the old tables leave
  their pages free. It refuses, changing nothing, a file with a table it does not know, a table missing, half of the
  playlist backup, a column it would drop or rows that point at nothing; a file already on the new names is left alone,
  and one that predates the playlist backup gets those tables, empty. The embedded DDL is the model of the day of the
  rename: a later change of the model needs its own script (`GenerateCreateScript()` stays the source for it).

  Checked on copies, with an independent driver that attaches the original as the oracle (924 checks): the real file (5923
  changes), the replay and scenario files the code before the rename wrote (every `MusicHistoryType`, `Combined` and
  `CombinedSkipped` included), a file that predates the playlist backup, the refusals above (each leaves no copy behind), a
  copy that cannot be written (an injected disk error: no copy or half copy is left, the retry works), a half-written copy
  from a killed run, a mistyped path, a file locked by another writer (the script waits 5 s and gives up, then runs once
  the lock is gone), a path with spaces and accents, a relative path, a second run, and a deleted newest row (the counter
  must not go back). The result equals a file made by `EnsureCreated` object for object, byte for byte, line ends included
  (35 objects; `sqlite_master` also lists `sqlite_sequence`, so a raw `count(*)` there says 36). The new code then wrote
  to a migrated copy of the replay file: the same library wrote no change, one more song wrote one `SongAdded` with both
  history rows. A file made by `EnsureCreated` needs no script.
- **SQLite cannot `ORDER BY` a `DateTimeOffset`** (`NotSupportedException`) and cannot translate a range
  comparison on one (`InvalidOperationException`); only equality works, and both failures happen at query
  time, not at build time. Timestamps on entities are `DateTime` in UTC, and a converter that
  `ConfigureConventions` applies to every `DateTime` property puts the UTC kind back on read.
- The package must stay at the `Microsoft.Extensions.*` version pinned in `Directory.Packages.props`; a
  newer EF Core demands newer extensions and restore fails with `NU1605`.
- WAL is on, so `MuSync.db-wal` and `MuSync.db-shm` sit next to the file while a connection is open.

## Tidal API

Everything learned the hard way is in **[tidal-api.md](tidal-api.md)** — read it before touching
anything under `MuSync.Integrations.Tidal`. The short version:

- Not every documented parameter is usable. Endpoints carry `x-path-item-properties.required-access-tier`
  in the spec; this app is `THIRD_PARTY`, so anything marked `INTERNAL` will 400 at runtime.
- Writes answer `200` while silently dropping items into `meta.skipped`. Read it or the totals lie.

Performance findings — what was applied, what was rejected and why — are in
**[performance-notes.md](performance-notes.md)**. Read it before proposing to parallelise the
fetch: the blockers are in the auth layer, not the fetch loop.

## Verifying changes

**Unit tests** live in `MuSync.Tests` (xUnit v3), run with `dotnet test --solution MuSync.slnx`.
`TemporaryDataFixture` gives every test a database file of its own under `%TEMP%\MuSync.Tests\<guid>-data` and
deletes the directory when the class is done; it builds `DatabaseService` from a `GeneralSettings` of its own and never
reads `appsettings.json`, so it cannot reach `MuSync-Cache` (a run leaves the file's hash and time as they were,
checked). `DatabaseFundamentalsTests` covers the ground the rest stands on: where the file goes, every table of the
model and its prefix, UTC timestamps, the database's own cascade, a session row opened and closed by `LogService`, the
playlist backup's baseline with one `Tidal_Histories` row per change and nothing for an unchanged library, its summary
with the songs that left and joined, and a
combined build Tidal refused as a whole recording nothing. Two deliberate breakages (the cascade turned to `Restrict`,
the early return of a refused build removed) each failed their test. `SynchronizationTests` covers the run as a whole: the
selected syncs in alphabetical order and under their prefix, an error that does not stop the next one, a cancel that
stops all of them, one summary per sync, the Tidal collection being emptied only after it was saved (a trigger makes
SQLite refuse the save), the combined playlist being rebuilt in every run with its size, its difference and the refused
songs in the log, and in another random order that leaves no history row, the summary of a save surviving an error in the
step after it, and the discography sync covering every artist, checked or not, logging each before the next request is
sent, and listing the releases of those that miss at most ten and every saved release Tidal no longer offers. Add a test
class per subject; every word of a test name starts with a capital letter.

What else works well here:

- **Logic and payload shapes** — a throwaway console app outside the repository referencing
  `MuSync.Integrations.Tidal`, with a fake `HttpMessageHandler` recording requests and a pre-seeded,
  unexpired token file so `TidalAuthService` never touches the network or opens a browser. Give
  `TokenCacheFile` as a rooted path: a relative name is looked up under `%LOCALAPPDATA%\MuSync`, a missing file
  means a sign-in, and a harness then waits five minutes with the user's browser open on the login page.
  Reflection reaches private statics (`MapTrack`, `IsUnplayable`) so the real code path is what gets tested.
  Never point a harness at the user's token with Collection selected, unless a guard refuses
  anything but `GET`: it would remove their collection.
  The working tree's own `bin` is no safe place either, because the build copies
  `appsettings.local.json` next to the exe; build and run from a `git archive` copy, which holds the tracked file
  only (no `ClientId`, but the tracked `MainDataDirectory`, so override that too).
- **WPF** — launch the exe and drive it through UI Automation (`System.Windows.Automation`); capture the
  window alone with `PrintWindow(hwnd, hdc, 2)`. Never screen-scrape the desktop: it catches whatever the
  user has open. Point the exe at a scratch data directory with `MUSYNC_General__MainDataDirectory`. To make
  Collection fail before any request, give
  `MUSYNC_Integrations__Tidal__TokenCacheFile` as a rooted path to a fake, unexpired token whose
  `scope` lacks `collection.write`, and set `MUSYNC_Integrations__Tidal__Scopes` to what that token holds. A copy
  built from `git archive` has no `ClientId` and stops earlier, on the settings validation, so give it a placeholder
  one in `MUSYNC_Integrations__Tidal__ClientId`.
- **A crash on purpose** — a `DOTNET_STARTUP_HOOKS` assembly outside the repository that throws on the Dispatcher (or
  a plain thread) after a delay, in the real exe: no test-only trigger in the product. The exit code is
  `-532462766` (`0xE0434352`) and the row is in `App_Criticals`.
- **The playlist backup** — a harness that replays the old JSON exports (`MuSync-Cache/Tidal/<timestamp>/playlists`,
  read only) as run 1 and run 2 against a scratch data directory, derives the expected history from the export's own
  `differences.txt`, and adds synthetic libraries for duplicates, moves, renames, deleted/ignored/unreadable playlists
  and the combined step (canned `TidalCombinedPlaylistResult`s, then a fake handler for `RebuildAsync`). The real
  `MuSync.db` is only ever copied, and the rename script is applied to the copy.
- Derive expectations from the real constants/rules rather than hard-coding them, so the harness does not
  quietly rot when a chunk size or predicate changes.

## Traps that cost time before

- **A missing `StaticResource` key is a runtime `XamlParseException`, not a build error.** After touching
  `MuSync.App/Resources/**`, cross-check that every key used is defined — the dictionary is currently
  closed (every key defined is used, every key used is defined).
- **Brushes from the shared palette are frozen and cannot be animated.** `ButtonStyles.xaml` declares
  per-instance `SolidColorBrush`es inside the `ControlTemplate` precisely so the storyboards can run. That is also why
  the trigger of a selected menu button fills a layer of its own (`Fill`) and leaves the brushes of `Root` alone.
- **An element set as a button's `Content` misses the hover inversion.** The storyboards animate
  `TextElement.Foreground` on the template's `Border`, and a `TextBlock` supplied as `Content` inherits from the
  `Button` instead, so its label stays black on the black fill. Give the button string content; to wrap or centre it,
  use a `ContentTemplate`, whose `TextBlock` does inherit from the `Border`.
- **The one `SnapsToDevicePixels` is on `AppWindowStyle`, and it is not dead weight.** It inherits to everything in the
  window. Without it, at 125% DPI, the pressed button's 1 px border blurs while it moves, though `UseLayoutRounding`
  stays on.
- **A window moved from 125% to a 100% monitor keeps faint grey on its 1 px `Border` strokes** (#202020 and #404040
  instead of black), and a resize does not clear it. A plain `Border` in an empty window does the same; a window
  created on the 100% monitor, and the move back to 125%, are pure. It is WPF's layout rounding after a per-monitor DPI
  change, not the theme.
- **Effects kill ClearType** on the whole subtree. The card shadow, when it existed, sat on a sibling
  `Rectangle` rather than on the card, to keep the log box crisp.
- **A `DateTime` written to the database must be `.UtcDateTime`.** The converter only relabels the kind on read
  (`stored => stored`); a `Local` value would be stored as local text.
- **A message meant for the log box is thrown without an inner exception.** `AppLoggerProvider` appends the base
  exception's message only, so an `InvalidOperationException` that wraps a `SqliteException` would show SQLite's text and
  lose the instruction (`TidalPlaylistsWriter.EnsureReadyAsync`).
- **`AutoDetectChangesEnabled` stays on in `TidalPlaylistsWriter`.** The writer edits tracked rows (names, positions,
  `DeletedAt`), and switching detection off saves none of those edits without a word.
- **Changing `Scopes` does not re-consent by itself** — a refresh keeps the scopes of the original grant.
  `TidalAuthService.CoversConfiguredScopes` forces a fresh sign-in when the cached token is short.
- The theme is deliberately two colours: `PaperColor` (#FFFFFF) and `InkColor` (#000000). Hierarchy comes
  from rule weight and type, never from grey. Fonts are Franklin Gothic / Arial / Lucida Console.
- **The log box's context menu is stock Windows, on purpose.** An implicit `ContextMenu` or `MenuItem` style does not
  reach the `TextBox`'s own editor menu and `ContextMenu="{x:Null}"` in a style does not suppress it, so theming it
  means an explicit `ContextMenu` on the box plus two templates (about 60 lines). The tooltip is themed, by the
  implicit `ToolTip` style in `SurfaceStyles.xaml`.
