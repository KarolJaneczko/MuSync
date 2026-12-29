# Tidal API notes

What MuSync relies on, and the parts of the API that do not behave the way the reference page suggests.

Base URL `https://openapi.tidal.com/v2`, JSON:API (`application/vnd.api+json`).

- Reference: https://tidal-music.github.io/tidal-api-reference/?accessTier=THIRD_PARTY
- Raw spec (the useful one — the portal is a SPA and cannot be fetched):
  https://tidal-music.github.io/tidal-api-reference/tidal-api-oas.json

Download the spec and query it locally rather than reading the portal; it carries machine-readable access
tiers and enums that the rendered page buries.

On 2026-10-02 that URL first answered `200` with the body `404: Not Found`, and by the evening served the real
document again (OpenAPI 3.0.1, `info.version` 1.10.148, 1.7 MB). Paths in it say `{id}` where this app sends `me`.
An unofficial mirror with one slice per resource is https://github.com/api-evangelist/tidal/tree/main/openapi
(`tidal-usercollectionalbums-api-openapi.yml` and so on); where it disagrees with the official spec the spec wins
(the mirror caps a `DELETE` on the albums collection at 20 items, the spec at 50).

## Access tiers — check before using anything

Every operation carries `x-path-item-properties.required-access-tier` in the spec. **This app is
`THIRD_PARTY`.** Anything marked `INTERNAL` returns `400 GENERIC_REQUEST_ERROR` at runtime even though it
is fully documented.

```bash
python -c "import json,io;d=json.load(io.open('tidal-api-oas.json',encoding='utf-8'));\
print({p:{m:o.get('x-path-item-properties',{}).get('required-access-tier') \
for m,o in i.items() if isinstance(o,dict)} for p,i in d['paths'].items() if 'tracks' in p})"
```

Known results:

| Tier | Endpoint / feature |
|---|---|
| `THIRD_PARTY` | `GET /tracks`, `GET /playlists/{id}/relationships/items`, `POST`/`DELETE` on playlists and their items, `usageRules` |
| `INTERNAL` | the whole **media resource replacement** feature — both `replaceMedia=` and the `replacement` relationship |
| `THIRD_PARTY` | `GET /userCollectionArtists/me/relationships/items` — the followed artists |
| `THIRD_PARTY` | `GET`, `POST`, `DELETE` on `/userCollectionAlbums/me/relationships/items` — the saved albums, singles and EPs (`GET` measured, `DELETE` in use, see below, `POST` from the spec) |
| `INTERNAL` | `credits`, `genres`, `lyrics`, `trackStatistics`, `suggestedTracks`, `metadataStatus` |
| `INTERNAL` | `/artists/{id}/relationships/following` and `/followers`, so a follow is readable through the user's own collection and never through the artist |

Scopes have tiers too: `playlists.read`, `playlists.write`, `collection.read`, `user.read`,
`search.read`, `entitlements.read` are `THIRD_PARTY`; **`r_usr` and `w_usr` are `INTERNAL`** — the spec
lists them next to the usable scopes in `security`, but they must not be requested.

`collection.write` ("Write access to a user's My Collection") is `THIRD_PARTY` in the official spec, and the `POST`
and `DELETE` on the albums collection name it. Without it a write answers
`403 {"code":"UNAUTHORIZED","detail":"Required mutation scope is missing"}` — seen on a `POST` under `collection.read`
alone and again on the first `DELETE` of the collection removal (the token held `playlists.read`,
`playlists.write`, `collection.read`, `user.read`, `entitlements.read`, `search.read`). The scope has to be in
`Integrations:Tidal:Scopes` *and* enabled for the app at developer.tidal.com; the Collection sync checks the
granted scope before it reads anything and stops with a message when it is missing.

## Endpoints MuSync calls

```
GET    /userCollectionArtists/me/relationships/items?include=items,items.profileArt,items.roles
GET    /userCollectionArtists/me/relationships/items?include=items,items.albums
GET    /albums?filter[id]=...&countryCode=...
GET    /userCollectionPlaylists/me/relationships/items?include=items
GET    /userCollectionAlbums/me/relationships/items?include=items,items.artists
DELETE /userCollectionAlbums/me/relationships/items
GET    /playlists/{id}/relationships/items?include=items
GET    /tracks?filter[id]=...&include=artists,albums
POST   /playlists
POST   /playlists/{id}/relationships/items
DELETE /playlists/{id}
```

Write payloads (camelCase, `JsonDefaults.ApiWrite`):

```jsonc
// POST /playlists
{ "data": { "type": "playlists", "attributes": { "name": "MuSync-All", "accessType": "UNLISTED" } } }

// POST /playlists/{id}/relationships/items   — optional meta.positionBefore appends elsewhere
{ "data": [ { "id": "12345", "type": "tracks" } ] }

// DELETE /userCollectionAlbums/me/relationships/items   — 1 to 50 items per request by the spec (the app sends 20), needs collection.write
{ "data": [ { "id": "442389907", "type": "albums" } ] }
```

Folders are a separate resource (`UserCollectionFolders`); creating a playlist never touches them, so a
playlist is created outside any folder by default.

The playlist writes belong to the combined playlist, which every Playlists sync rebuilds.
It is built before the previous one is deleted, so two playlists named `MuSync-All` exist
for the length of a run, and after a failed or cancelled run until the next successful one deletes both. The live API
accepts that: the builds of 2026-12-21 and 2026-12-25 ran in this order.

## Writes answer 200 and still drop items

`POST /playlists/{id}/relationships/items` returns `200` with the items it refused listed under
`meta.skipped`:

```jsonc
{ "data": [...], "meta": { "skipped": [ { "id": "88724134", "type": "tracks", "reason": "NOT_FOUND" } ] } }
```

For **this** endpoint `reason` has exactly one documented value, `NOT_FOUND`, and it describes a single
item — the rest of the batch was stored. (`ALREADY_PRESENT` exists only on user-collection endpoints; a
playlist may hold duplicates.) `TidalCombinedPlaylistWriter.GetSkipped` therefore drops only the named
items, and writes off the whole batch if it ever sees an undocumented reason.

Ignoring this is what made a run report 2413 tracks stored when 2391 actually were.

## Why a track the catalogue dropped has no artists

A track the catalogue no longer serves in the user's country still sits in the playlist and still comes
back with title, duration and ISRC from `include=items`. But `GET /tracks?filter[id]=...` — the only
source of artists and album — silently omits it. So **empty `artists` is the observable trace of a track
the catalogue dropped**, and it is also the item Tidal answers `NOT_FOUND` for on a write. The code does not
pre-filter on it, because a `/tracks` chunk that fails leaves `artists` empty for playable tracks too:
`TidalMusicSong.IsUnplayable` looks at the title alone, and Tidal's `NOT_FOUND` decides the rest.

`usageRules` (`subscription: [STREAM, DJ, STEM, DOWNLOAD]`) looked like the principled signal but came
back empty for most tracks in practice and produced false positives. `availability` is deprecated and
scheduled for removal.

## A followed artist's first external link is not its Tidal page

`externalLinks` comes back ordered by nothing useful: of 20 followed artists, 4 led with a social profile
(2 `TWITTER`, 1 `FACEBOOK`, 1 `INSTAGRAM`) and 16 with `TIDAL_SHARING`. So `GetFirstExternalLink()` — which
is right for playlists and tracks — would store an artist's Instagram profile as its Tidal url.
`TidalMusicArtist.Create` builds `https://tidal.com/browse/artist/{id}` instead, which is
character for character what the `TIDAL_SHARING` link holds when it is there.

Observed on the same 20 artists: `name`, `popularity` and `numberOfFollowers` on every one, and `handle`,
`spotlighted` and `contributionsEnabled` on none — documented but absent in practice. `ownerType` is being
backfilled: 15 of 20 one day, 18 of 20 three days later, which is what the spec means by "may be null
during rollout". `popularity` is a **double** 0.0–1.0, so `GetInt32` silently reads it as `null` — on tracks as
well as on artists.

## Nested includes carry the picture and the credits for free

`include` on the collection endpoint takes relationship paths, not just `items`, so one paged request can
bring the artists and what hangs off them. Measured against the live account:

| include | what comes back | worth storing |
|---|---|---|
| `items.profileArt` | one `artworks` per artist, 20 of 20, `mediaType: IMAGE`, the same picture in 80–1280 px variants (750, 320 and 160 px offered for every artist) | yes — take the widest `files[].href` |
| `items.roles` | `artistRoles` — `Artist`, `Songwriter`, `Producer`, `Performer`, `Production team`, `Engineer`, `Misc`; 1 to 7 per artist, 20 of 20 | yes — joined into one column |
| `items.albums` | 342 albums for 20 artists, but **capped at 20 per artist with its own `next` cursor**, so an inline count is a lie, not a discography | no — needs per-artist paging |
| `items.biography` | nothing at all: `included` came back with no biography resources | no |

The artworks carry no `meta.type` to pick a "primary" picture — there is exactly one artwork per artist —
so `TidalApiResource.GetLargestImageHref` just takes the widest file.

The relationship identifiers carry `meta.addedAt` — the date of the follow — exactly like the playlist
collection endpoint, and paging works the same way through `links.next`. Every identifier in the observed
response had its resource in `included`, but the reconcile treats a bare identifier as "still followed,
nothing new known" rather than overwriting a stored row with a placeholder.

## The albums collection

`GET /userCollectionAlbums/me/relationships/items?include=items,items.artists`, measured against the live
account (584 saved releases):

- Pages of 20 through `links.next`, 30 of them. Every identifier carries `meta.addedAt`, and every one had its
  album in `included`, with and without `countryCode` — so the import passes none. Paging the 30 pages back to
  back drew four `429`s; the retry handler's 4 s wait was enough each time.
- `items.artists` brings the artists (only the distinct ones of the page) and gives every album a
  `relationships.artists.data`. The relationship would paginate like `items.albums` does past 20 artists; that
  was never observed and is not followed. The identifiers in that list, in Tidal's order, are what
  `Tidal_Releases.TidalArtists` stores, so they are kept even when an artist's resource is missing from `included`;
  the names go to `Music_Releases.Artists` only for the artists that are there. Measured: all 584 albums listed their
  artists (99 of them more than one). The credits and an artist's own `relationships/albums` listing are not the
  same set — one of the 48 saved releases credited to a followed artist was missing from that artist's listing.
- Album attributes: `title`, `barcodeId`, `numberOfVolumes`, `numberOfItems`, `duration`, `explicit`,
  `releaseDate` (a plain date), `copyright`, `popularity`, `accessType`, `availability`, `mediaTags`,
  `externalLinks`, `type`, `albumType`, `createdAt`. `type` and `albumType` hold the same value: `ALBUM` 187,
  `SINGLE` 368, `EP` 29 here; the mirror lists those three and no `COMPILATION`. There is no `version`.

The discography check no longer pages this endpoint: what counts as saved is read from `Tidal_Releases`, since
the Collection sync leaves nothing here to compare with.

Whether a saved release is still on Tidal is asked with `GET /albums?filter[id]=...&countryCode=...`. It counts as gone
when the answer leaves it out, as `/tracks` does with a track the catalogue dropped (for albums that is assumed, not
observed), or when its `availability` holds no `STREAM`. Missing from the artist's own listing is no sign of it, see above.
Once Tidal stops sending the deprecated `availability`, every saved release will read as gone and none as missing.

Removing is `DELETE` on the same path with the body above. By the official spec the body's `data` holds 1 to 50
`{id, type: "albums"}` (the app sends 20), an `Idempotency-Key` header is optional, success is `200` with a
`Mutation_Response_Document` (`links`, free-form `meta` — no `skipped` list, unlike the add operations), and
failures are `400`, `404`, `409` or `422`. The first one tried (2026-10-02, 20:11) was refused with `403` for want of
`collection.write`. With that scope it evidently works: the log holds no failed removal since then, and reading the
collection drew its last `429` on 2026-11-25, although the database held over 2300 releases by that day. The success
status and what Tidal does with an id that is no longer in the collection were not looked at.

## Track attributes worth knowing

Mapped today: `title`, `version`, `duration`, `isrc`, `explicit`, `popularity`, `externalLinks`, `bpm`,
`key`, `keyScale`, `mediaTags`, `copyright.text`.

Available and unused: `toneTags`, `ai`, `spotlighted`, `accessType`, `createdAt`. `key`/`keyScale` report
`UNKNOWN` when unanalysed — mapped to `null` so the database stores `NULL`.

## Auth

OAuth Authorization Code + PKCE, loopback redirect, token cached at `TidalSettings.TokenCacheFile`.
A refresh **keeps the scopes of the original consent**, so widening `Scopes` in appsettings does nothing
until the user signs in again — `TidalAuthService.CoversConfiguredScopes` detects the gap and forces it.
A refresh refused with `429` or `5xx` fails the call and keeps the cached token; any other refusal signs in
again. It is a blacklist on purpose: the status Tidal answers an expired refresh token with was never observed.
