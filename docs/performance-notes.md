# Performance notes

Findings from an adversarial audit of the codebase (6 reviewers proposing, 3 skeptics per proposal).
Recorded so the same ground is not re-surveyed every session.

Items that mention the exporter (`TidalExportWriter`, `ToSafeFileName`, `ToSingleLine`, `SongEntry`, the exported
`_warnings`, `File.Create` and the export files) describe code that was removed when the playlist backup moved into
the database. They stay as the record of what was measured; the code they name is gone.

## Applied

- **Log appends are coalesced.** `FunctionalityRunner` buffers messages under a `Lock` and flushes one
  `AppendText` at `DispatcherPriority.Background`. Before this, every log line posted its own
  `Normal`-priority dispatcher operation — `Normal` (9) outranks `Render` (7) and `Input` (5), so a
  diagnostic run froze the UI. `ConsoleTextBoxStyle` sets `TextWrapping=NoWrap` with a horizontal
  scrollbar, so each append also recomputed the widest-line extent over the whole buffer.
  Measured in a probe: 5000 lines collapse to 2 `AppendText` calls, order preserved.
- **`IsUndoEnabled=False`** on the console TextBox. `IsReadOnly` only blocks the user; programmatic
  `AppendText` still records an undo unit, and the stack is unbounded by default.
- **Dropped a no-op array copy** in `TidalExportWriter.ReadSongsAsync`. The `where parts.Length is
  SongsColumnCount` clause pins the length, so the `parts[^SongsColumnCount..]` that followed copied the
  whole array into an identical one, once per row of the previous `songs.txt`.
- **`ByteArrayExtensions.ToBase64Url` → `Base64Url.EncodeToString`** (.NET 9 BCL). Four chained string
  allocations become one call. This feeds the PKCE code challenge, so it was verified byte-identical to
  the old formula across 201 lengths plus the inputs that actually produce `+` and `/`.
- **`ToSafeFileName` no longer rescans.** `Path.GetInvalidFileNameChars()` hands back a fresh copy on
  every call and `Enumerable.Contains` over it was a 41-element linear scan *per character*; now a static
  cached array plus `Split`/`Join`. Verified identical on tricky names (consecutive invalid chars,
  dots-only, whitespace-only, over-length).
- **Deleted dead members**: `TidalApiRelationship.Links` and `TidalApiLinks.Self`. The only links read
  anywhere in the repo was `page.Links?.Next` on the *document*. (`TidalApiRelationship.Links` is back in use:
  the discography reader follows a relationship's own `next`.)
- **`JsonSingleOrArrayConverter.Read`**: ten explicit case labels that all fell through to `default`
  collapsed into a switch expression (37 → 21 lines).
- **`TryGetValue` with a discarded bool → `GetValueOrDefault`** at four sites in `TidalLibraryReader`.
- **Export**: the playlist name is normalised once per playlist instead of once per track (~2400 → ~60
  `ToSingleLine` calls), and `SongEntry.Key` is computed at construction instead of allocating a fresh
  string on each of its four reads per song.

## Rejected, with the reason (do not re-propose)

- **Parallelising the whole fetch.** The idea is sound only for a latency-bound run, and this one is not: it is
  ~170 sequential round trips, but 57% of a *Sync playlists* run is the retry handler waiting out `429`s (see the
  next entry). Three reviewers independently found further blockers, and they are in the *auth* layer:
  - `TidalAuthService.InvalidateAccessToken()` invalidates *whatever token is current*, not the one that
    failed. With N requests sharing a token, one expiry yields N simultaneous 401s: the first refreshes,
    the rest then mark the *fresh* token expired. Each request retries a 401 only once, so the second one
    throws — and `FetchPlaylistTracksAsync` swallows that into a warning, silently dropping a playlist
    from the backup. The cascade can also reach `SignInAsync`, i.e. an interactive browser prompt in the
    middle of an unattended sync.
  - Backoff is jitter-free (`Retry-After ?? 2^attempt`) with `MaxRequestAttempts = 4`, so concurrent
    requests throttle and retry in lockstep; exhausting the budget exports tracks with empty artists.
    For a backup tool that trades "slow but complete" for "fast but silently lossy".
  - `_warnings` is exported into the backup by reference, so parallel appends make the JSON diff unstably
    between runs; and the `[{Index}/{PlaylistCount}] {PlaylistName}` line is the app's only progress
    feedback, which a completion-ordered counter destroys.

  **If revisited:** fix the auth layer first (token-scoped invalidation, retry jitter), then parallelise
  *only* the enrichment pass, at 2–3 concurrent requests, collecting warnings per chunk and appending in
  chunk order, with the parallel body catching everything so no `AggregateException` escapes to the one
  `catch` the UI shows.

- **Pacing requests instead of waiting out the `429`.** One copy of `MuSync.db` (112 sessions, 2026-10-04 to
  2026-10-10) holds 1695 `Tidal has returned 429` warnings, every one with a 4 s wait (`Retry-After`: the fallback
  would say 2 s) and none on a second attempt, so no request was refused twice. Those waits are 74% of a full
  *Sync discography* run (13 runs, 545–574 s, 71–76% each) and 57% of a *Sync playlists* run (12 runs, 37–63%). The
  refusals of `/v2/albums` in *Sync discography* come 4.88–5.16 s apart (p10–p90 of 811 gaps, 95% within 4.8–5.3 s):
  the 4 s wait plus about a second for the repeat and the next request, so that endpoint is served about once per
  5 s. Pacing could drop only the refused round trip: at most that second (20%), probably about half of it (a guess,
  the log times the cycle and not the trips inside it); a quota looser than 4 s is not excluded either. The spec
  gives the `429` no header and no quota (none of its 381 operations declares one, `info.version` 1.10.162), and run
  time follows the request count (5.3–5.6 s per refusal over the 13 runs), so a real gain has to send fewer
  requests. If the policy is wanted anyway, only a `GET`-only spacing harness at 5, 4 and 3 s, run with the real
  token, can decide it.

- **Tuple `(Type, Id)` dictionary keys** instead of the interpolated `"type/id"`: correct, but the
  code-size claim was overstated and it is a micro-optimisation on a dictionary that holds hundreds of
  entries, not millions.

## Still open

Proposed, never adversarially judged (the verification pass ran out of budget), and not applied because
each changes behaviour or structure enough to want a real review first:

- **Parse responses straight off the content stream** instead of `ReadAsStringAsync` in
  `TidalApiClient.SendAsync`. The largest remaining win under the serialization lens (~9 MB of JSON per
  run currently materialises as strings first), but the error paths read the body too, so it needs care.
- **Open export files as async, unbuffered streams.** `File.Create` opens a *synchronous* handle with a
  4 KB buffer, so every `SerializeAsync` flush blocks a thread-pool thread.
- **A typed `HttpClient`** instead of the named client plus `IHttpClientFactory.CreateClient`. (The creation now
  sits in one place, `TidalApiClientFactory`, so this would be a change to that class only.)
- **`Enumerable.Index()`** for the playlist counter, and a target-typed conditional in
  `TidalApiResource.GetStrings` — both cosmetic.
