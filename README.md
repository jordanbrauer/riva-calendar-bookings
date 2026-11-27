# Riva

Room booking for three meeting rooms. An ASP.NET Core (`net10.0`, MVC
controllers) app serves a Vue 3 + TypeScript SPA that Vite builds into
`src/Riva.Api/wwwroot`, backed by EF Core and SQLite. Razor renders the page
shell only (`Views/Home/Index.cshtml` is the `#app` mount point); everything the
browser shows comes from `/api`.

The hard part of the task is that two overlapping requests for the same room
must not both succeed. How that is enforced is in
[Concurrency](#concurrency-why-exactly-one-of-two-requests-wins); what that
choice costs is in
[Tradeoffs](#tradeoffs-and-how-a-production-version-would-differ).

## Prerequisites

- **.NET SDK 10.** `global.json` pins `10.0.100` with `rollForward: latestFeature`, so any 10.0.x SDK works (verified here on 10.0.404). The ASP.NET Core runtime ships with the SDK; `dotnet --list-sdks` confirms the install.
- **Node 22** (Vite 8 needs 20.19.x or 22.12+, and Vitest supports 20/22/24 — so the odd-numbered 23 is outside its range). Verified here on Node 22.23.5 / npm 10.9.9; CI pins the 22 line.
- **No SQLite install.** The native library travels with `Microsoft.Data.Sqlite`.
- **Make** — ships with the Xcode Command Line Tools on macOS (`xcode-select --install`) and is already present on the CI runner.

You do not need `dotnet` on your `PATH`: `make` adds `~/.dotnet` itself when the
SDK is installed there.

## Tasks

Every workflow below is a `make` target; running `make` on its own lists them.

| Target              | What it does                                                                       |
| ------------------- | ---------------------------------------------------------------------------------- |
| `make setup`        | install frontend dependencies and restore the pinned local tools                   |
| `make run`          | build the SPA, then serve the app on <http://localhost:5080>                       |
| `make dev`          | run the API on 5080 and Vite on 5173 together; Ctrl-C stops both                   |
| `make test`         | backend suite, then the frontend type check and suite                              |
| `make check`        | the full gate CI runs: build, both format checks, all tests, type check, SPA build |
| `make format`       | apply both formatters                                                              |
| `make format-check` | verify formatting without writing                                                  |
| `make build`        | compile the solution (warnings are errors)                                         |
| `make build-web`    | build the SPA into `src/Riva.Api/wwwroot`                                          |
| `make clean`        | delete generated output; keeps sources, `node_modules` and the database            |

## Setup

From a fresh clone:

```bash
make setup
```

## Run

```bash
make run
```

That builds the SPA and then starts the app, which serves it at
<http://localhost:5080>. `Views/Shared/_Layout.cshtml` references
`/assets/index.js` and `/assets/index.css` by fixed name and `UseStaticFiles()`
serves them from `wwwroot`, so the API and the UI share one origin. Building
first is not optional: without the SPA build the shell loads but its assets are
404, which is why `make run` does both.

Hot reload, API and Vite started together:

```bash
make dev
```

Vite serves the UI on <http://localhost:5173> and proxies `/api` to 5080.

The database needs no manual step: startup applies the EF Core migrations, so
the first run creates `src/Riva.Api/riva.db` (matched by `.gitignore`) with the
full schema and the sample data, and logs how many pending migrations it
applied.

Two settings are worth knowing when you poke at it, both passed as environment
variables:

- `ConnectionStrings__Bookings` overrides `Data Source=riva.db` (relative to the project directory).
- `Database__BusyTimeoutMilliseconds` is how long one SQLite statement waits for the write lock; the default
  is `5000`. Setting it to `0` alongside a short connection-string `Default Timeout` makes the `503` path easy
  to observe by holding a write lock from `sqlite3`.

Quick smoke, once `make run` is listening:

```bash
curl -s http://localhost:5080/api/health
curl -s http://localhost:5080/api/rooms
curl -s "http://localhost:5080/api/bookings?date=2030-06-01"
curl -s -X POST http://localhost:5080/api/bookings -H 'Content-Type: application/json' \
  -d '{"bookerName":"Ada Lovelace","roomId":1,"startAt":"2030-06-01T10:00:00Z","endAt":"2030-06-01T11:00:00Z"}'
```

## Test

```bash
make test      # 179 xUnit tests, then the frontend type check and 117 Vitest tests
make check     # the same gate CI runs, including both format checks and the SPA build
make format    # rewrite files with both formatters
```

Backend tests drive the real pipeline through `WebApplicationFactory<Program>`
over HTTP. Each test class owns its own throwaway SQLite file under the OS temp
directory, created by the same startup migration path the app uses, and the
fixture deletes the file and its `-wal`/`-shm` sidecars when the class finishes
— so `make test` never touches the development database. Frontend tests mount
SFCs with `@vue/test-utils` in jsdom and stub `fetch`.

`.github/workflows/ci.yml` runs the same gate as `make check` on `push` and
`pull_request`.

## Sample data

Three rooms, seeded through EF Core's `HasData`, so the rows live inside the
`InitialCreate` migration and migration ids are stable across databases:

| Id  | Name   |
| --- | ------ |
| 1   | Room A |
| 2   | Room B |
| 3   | Room C |

No bookings are seeded — every booking in a fresh database was made through the
API. Because the seed is migration data rather than a startup side effect,
restarting or re-migrating never duplicates it.

## API

All payloads are JSON. Instants are ISO-8601 with an explicit UTC offset, and
the server writes them back as UTC with a trailing `Z`.

| Method   | Path                            | Success                                                                    | Failure                                                                                                                           |
| -------- | ------------------------------- | -------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------- |
| `GET`    | `/api/health`                   | `200` `{"status":"ok"}`                                                    | —                                                                                                                                 |
| `GET`    | `/api/rooms`                    | `200` `[{"id":1,"name":"Room A"}, …]`                                      | —                                                                                                                                 |
| `GET`    | `/api/bookings?date=yyyy-MM-dd` | `200` active bookings starting on that UTC day, ordered by room then start | `400` framework validation body with `errors.date` (no `code` member on this one)                                                 |
| `POST`   | `/api/bookings`                 | `201` + `Location: /api/bookings/{id}` and the stored booking              | `400` `validation_failed`; `404` `room_not_found`; `409` `booking_conflict`; `415` non-JSON `Content-Type`; `503` `database_busy` |
| `DELETE` | `/api/bookings/{id}`            | `204`, no body                                                             | `404` `booking_not_found`; `409` `already_cancelled`; `503` `database_busy`                                                       |

Request body for `POST /api/bookings`:

```json
{ "bookerName": "Ada Lovelace", "roomId": 1, "startAt": "2030-06-01T10:00:00Z", "endAt": "2030-06-01T11:00:00Z" }
```

`bookerName` is trimmed, must be non-blank, at most 140 characters, and free of
control characters. `roomId` must be an existing room. `startAt`/`endAt` must
carry an offset (`Z`, `+hh:mm`, `-hh:mm`) — a zone-less time is rejected rather
than read as server-local — `endAt` must be strictly after `startAt`, and both
must fall on the same UTC calendar day (`endAt` may be the next midnight, which
closes the day). Overlap is judged over half-open intervals `[startAt, endAt)`,
so 10:00–11:00 and 11:00–12:00 are adjacent, not overlapping, and different
rooms are independent.

Failures raised by the endpoints are RFC 7807 bodies
(`application/problem+json`) carrying a machine-readable `code` extension. The
`booking` member of a `booking_conflict` names the booking that holds the slot,
so the client can say which one instead of guessing from prose:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Room already booked.",
  "status": 409,
  "detail": "The room is booked from 2030-06-01T10:00:00Z to 2030-06-01T11:00:00Z.",
  "traceId": "00-…",
  "code": "booking_conflict",
  "booking": { "id": 1, "roomId": 1, "roomName": "Room A", "startAt": "…", "endAt": "…" }
}
```

Error codes: `validation_failed` (400), `room_not_found` (404 on create),
`booking_not_found` (404 on cancel), `booking_conflict` (409 on create),
`already_cancelled` (409 on cancel), `database_busy` (503, with
`Retry-After: 1`). Refusals the framework makes before an action runs carry no
`code`: a missing or malformed `date` query value (400), an absent or
unparseable JSON body (400), and a non-JSON `Content-Type` (415).

Cancellation is a soft cancel. It stamps `CancelledAt` on the row, which both
the day listing and the overlap check ignore, so the slot becomes bookable again
while the row keeps what was booked. Cancelling twice answers
`409 already_cancelled` rather than a silent success; cancelling an unknown
identity answers `404 booking_not_found`.

The schema enforces what SQLite can express, not just the controller: `CHECK`
constraints for `EndAt > StartAt`, a non-blank booker name (over the full
Unicode whitespace set) and a 140-character cap, plus a partial unique index on
`(RoomId, StartAt)` filtered to `CancelledAt IS NULL` as a last line of defence
against two active bookings starting at the same instant.

## OpenAPI and Scalar reference

Both are served by the app itself, with the document generated from the
controllers at request time, so it describes the code that runs:

- OpenAPI document: <http://localhost:5080/openapi/v1.json>
- Scalar reference UI: <http://localhost:5080/scalar/v1>

The document is not a checked-in file and has no CDN dependency;
`OpenApiDocumentTests` fetches both over HTTP and asserts the paths, parameters,
DTO schemas and problem media types.

One limitation, deliberate: `ProblemDetails` does not model the `code` and
`booking` extensions, so the documented 409/503 schemas do not name them. The
controllers' XML comments do.

## Concurrency: why exactly one of two requests wins

The overlap rule lives in `BookingsController`, and it is enforced by the
database's writer serialisation rather than by a check that could race.

1. **SQLite has one writer per database file.** WAL mode lets readers run alongside a writer, but writers are strictly serialised.
2. **The check and the insert share one transaction.** `Create` opens `BeginTransactionAsync(IsolationLevel.Serializable)`; Microsoft.Data.Sqlite maps that to `BEGIN IMMEDIATE`, so the write lock is acquired *before* the overlap query reads anything and is held until `COMMIT`.
3. **So there is no read-then-write window.** Request A's `SELECT` and its `INSERT` are one indivisible unit with respect to every other writer.
4. **Request B blocks, it does not race.** It waits in `BEGIN IMMEDIATE` for up to the connection's busy timeout (5 s by default, `Database:BusyTimeoutMilliseconds`), with the driver retrying the statement until the command timeout (30 s).
5. **B then sees A's committed row.** When A commits, B's transaction begins and its overlap query finds the row A wrote, so B answers `409 booking_conflict` naming that booking. B cannot insert a second row, because it never reaches its own `INSERT`.
6. **The order is irrelevant.** If B had won the lock, A would be the one answering 409. In both orders the outcome is exactly one `201` and one `409`, never two successes and never a 500.
7. **The unique index is a backstop, not the mechanism.** If some future write path bypassed the transaction, two active bookings with the same `(RoomId, StartAt)` would still be refused by `IX_Bookings_RoomId_StartAt_Active`, because two intervals that share a start instant necessarily overlap. Cancelled rows fall outside that filter, which is what makes a cancelled slot bookable again.

Two smaller pieces follow the same principle. Cancelling is a single conditional
UPDATE (`WHERE Id = @id AND CancelledAt IS NULL`), which SQLite applies
atomically, so two cancels cannot both report success and neither can overwrite
the first timestamp. And if the write lock cannot be outwaited at all, the
request answers `503 database_busy` with `Retry-After: 1` and persists nothing,
rather than turning an unrelated writer's contention into a 500 or a false
conflict.

Evidence, not just reasoning: `ConcurrentBookingEndpointTests` releases pairs of
HTTP requests through a `Barrier` (8 repetitions of identical intervals, plus
three different overlap shapes), sends a burst of 16 requests for one slot and
asserts exactly one `201` and fifteen `409`s with one stored row, proves a
blocked create waits for the writer ahead of it, and proves an expired wait
answers 503 with nothing stored. The same pairing was reproduced live with
`curl` against `dotnet run`: five runs, five `201`/`409` pairs, one row each.

## Tradeoffs, and how a production version would differ

Every demo-only decision below is deliberate: it keeps the assessment small
while leaving the correctness argument intact.

| Decision here                                             | Why                                                                                                              | Production analogue                                                                                                                                                                                                                                                                                 |
| :-------------------------------------------------------- | :--------------------------------------------------------------------------------------------------------------- | :-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Sample rooms seeded with `HasData` inside `InitialCreate` | Zero manual steps; the rows are versioned with the schema and never duplicated                                   | Reference data in its own migration or an idempotent seeding job; rooms become ordinary rows managed by an admin API, not migration data                                                                                                                                                            |
| Migrations applied at startup                             | A fresh clone runs against an empty database with one command                                                    | Migrate as a separate deploy step (`dotnet ef database update` in a release job, or a migration bundle) with expand/contract migrations that are backwards compatible, so N instances never race, a slow migration cannot fail a boot, and rollback is a decision rather than a side effect         |
| No authentication or authorisation                        | Out of scope for the brief; the "who" is a free-text `bookerName`                                                | Real identity (OIDC), a user reference instead of free text, and policy checks so only the booker, the room owner or an admin may cancel                                                                                                                                                            |
| One process, one SQLite file                              | SQLite's single writer makes the overlap rule simple and free to get right                                       | PostgreSQL with an exclusion constraint (`EXCLUDE USING gist (room_id WITH =, tstzrange(start_at, end_at) WITH &&)`), or `SELECT … FOR UPDATE` on the room row, or a distributed lock; horizontal scaling needs the rule in the database, not the app. SQLite over a network share is not supported |
| A bounded wait, then `503 database_busy`                  | A lock that cannot be outwaited is a temporary outage, so it is a retryable answer with `Retry-After`, not a 500 | Keep the bounded wait but add retry budgets or circuit breaking in the client, alert on the 503 rate, and consider queueing writes instead of failing them                                                                                                                                          |
| Overlap check in application code                         | SQLite cannot express interval exclusion                                                                         | Push the rule into a database constraint so no future write path can skip it and correctness does not depend on remembering the transaction                                                                                                                                                         |
| Fixed asset filenames (`assets/index.js`)                 | The Razor shell can reference them with no manifest step                                                         | Content-hashed filenames plus a manifest-reading tag helper, with long-lived immutable caching                                                                                                                                                                                                      |
| UTC everywhere, labelled in the UI                        | The brief asks for UTC throughout, and one zone avoids DST ambiguity                                             | Per-user or per-room time zones, DST-aware conversion at the edges, locale formatting on the client, and instants still stored in UTC                                                                                                                                                               |
| Soft-cancelled rows retained forever, no retention job    | Cancellation history is useful and the data volume is trivial here                                               | Partition/archive cancelled rows, add retention and reporting indexes                                                                                                                                                                                                                               |
| No pagination, rate limiting or per-IP quotas             | Three rooms and a browser demo                                                                                   | Paginate the day listing, rate-limit `POST`/`DELETE`, and cache hot read paths                                                                                                                                                                                                                      |
| OpenAPI problem schemas omit `code`/`booking`             | `ProblemDetails` does not declare the extensions                                                                 | Schema transformers or a documented error DTO so generated clients see the codes                                                                                                                                                                                                                    |

## Deliberately out of scope / what I would improve next

- **Room metadata and management.** No capacity, location, equipment or availability windows, and no way to create, rename or retire a room through the API or the UI — the three rooms only exist as seed data.
- **Authenticated users.** No login, no ownership, no audit trail beyond `CreatedAt`/`CancelledAt`.
- **Internationalisation and time zones.** The UI is English and UTC-only; there is no local-time rendering, no locale-aware date formatting, and no handling of a room or user in another zone.
- **Database-level exclusion constraints.** Belongs with the move to PostgreSQL for a production version; today the rule is enforced by the serialised check plus the partial unique index.
- **Observability.** No structured logging beyond ASP.NET defaults, no metrics, alerting, health/readiness split, rate limiting, retention or backup story.
- **Frontend depth.** No pagination or filtering, an uncapped list of transient notices (8 s lifetime, dismissible), and no browser automation: the responsive layout is evidenced by the Tailwind utilities in the templates and the media queries in the generated CSS, not by a viewport test or a screen-reader pass.
- **Recurring bookings, notifications and deployment**, which the brief puts out of scope.

## AI use

Implementation was done with AI coding agents ([Pi](https://pi.dev) +
`deepseek-flash`) rather than autocompletion: the work was broken into Backlog
tickets under `.backlog/`, and each ticket was picked up by an agent following
the workflow skills in `.agents/skills/` (`.agents/skills/ship-backlog-task`,
orchestrated by `.agents/skills/drive-backlog-run`) — research, a recorded plan,
implementation, the full build/test/format gates, then an independent review by
a second, fresh agent that had no author context and had to re-run the gates and
mutation-check the new tests before the ticket counted as done.

Agents implemented the ticket backlog in `.backlog/` — code, tests, migrations
and docs — and recorded the reasoning, evidence and review verdicts in the
tickets' notes. Where a decision was genuinely a product call, the options and
their consequences are recorded in the ticket rather than chosen silently.

Verification was not delegated to the prose: every command, status code and
`code` value above was run against this tree, and each concurrency outcome is
pinned by a test that fails if the behaviour regresses.

## Layout

```
Riva.slnx                     XML solution referencing both projects
global.json                   SDK pin
dotnet-tools.json             Local tool manifest (dotnet-ef)
src/Riva.Api/                 ASP.NET Core app
  Controllers/                API controllers + HomeController for the shell
  Contracts/                  Request/response records
  Validation/                 Create-booking validation
  Data/                       DbContext, connection configuration, UTC converter, busy-timeout interceptor
  Migrations/                 InitialCreate: schema, constraints, partial unique index, room seed
  Views/                      _ViewStart, _ViewImports, Shared/_Layout.cshtml, Home/Index.cshtml
  wwwroot/                    Vite build output (generated; only .gitkeep is tracked)
tests/Riva.Api.Tests/         xUnit integration tests via WebApplicationFactory<Program>
web/                          Vue 3 + TypeScript + Vite; `npm run build` writes to src/Riva.Api/wwwroot
```

Styling is Tailwind CSS v4, imported once from `web/src/style.css` and compiled
by `@tailwindcss/vite`, so components are styled with utility classes. Icons are
Heroicons, imported per glyph. `CONTRIBUTING.md` records the conventions and the
two formatting gates.
