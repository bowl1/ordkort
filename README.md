# Ordkort

A Danish verb flashcard app with spaced repetition (SM-2), using 515 entries from a user-provided vocabulary list.

> 🚧 Work in progress — see [TASKS.md](TASKS.md) for progress.

<!-- Screenshot or GIF of the review screen goes here -->

## Features

- 515 verb entries from the supplied PDF, including phrases, with infinitive, present, past and past participle forms, plus English and Chinese learning glosses
- SM-2 spaced repetition: answer Again / Hard / Good / Easy and each card comes back at the right time
- Decks, search, and simple study statistics
- REST API with OpenAPI documentation

## Tech stack

**Backend:** C# · .NET 10 · ASP.NET Core Minimal APIs · Entity Framework Core · PostgreSQL
**Frontend:** React · Vite · TypeScript
**Testing:** xUnit · WebApplicationFactory · Testcontainers
**DevOps:** Docker · GitHub Actions

## Architecture

<!-- Architecture diagram goes here -->

```
React frontend → Minimal API endpoints → Services (ReviewService, StatsService)
                                              ↓ uses IScheduler (Sm2Scheduler, pure logic)
                                         EF Core → PostgreSQL
```

The SM-2 algorithm lives behind an `IScheduler` interface and has no database or clock dependency,
so it is fully unit-tested on its own. `Card` keeps its scheduling state private and only changes it
through `ApplySchedule`.

## Getting started

One-click local runtime: Docker Desktop with Docker Compose. .NET 10 SDK and Node.js are only needed for running source code or checks on the host.

The API provides `/health`, development API documentation, the initial EF Core data model and migration, read-only deck endpoints at `/api/decks`, read-only card listing/search endpoints, and due-card queries at `/api/decks/{deckId}/due?limit=20`. Reviews can be submitted to `POST /api/cards/{id}/review` with `{ "quality": 4 }`; the API applies SM-2 and records the review atomically. Global statistics are available at `GET /api/stats`. The React frontend has an English UI with deck browsing, searchable read-only cards, learning statistics, and flip-card reviews with four ratings and keyboard shortcuts.

The app uses a fixed 515-entry vocabulary: users can browse, search, review and view statistics. Deck/card creation, editing and deletion are removed. Existing databases and review progress are preserved; no reset or new migration is needed. The only business write endpoint is review submission.

For first setup, copy `.env.example` to `.env` and replace the password. Keep your existing `.env` if already configured. Then one command starts the database, API and frontend:

```bash
docker compose up -d --build --wait
```

- App: http://localhost:5173 (also http://127.0.0.1:5173)
- API documentation: http://localhost:5051/scalar
- PostgreSQL on the host: `127.0.0.1:5433`

Compose loads the password from `.env`, waits for PostgreSQL readiness, then starts the API and static frontend. No manual connection-string export or separate `dotnet run` / `npm run dev` is needed. The first build downloads images and dependencies; later builds reuse cached layers.

```bash
docker compose logs -f api   # API logs
# Stop all three services; the named database volume is retained.
docker compose down
# Start again using the existing images and data.
docker compose up -d --wait
```

The local stack uses Development for API documentation/CORS and binds ports only on loopback. It is not a public deployment configuration. Database data stays in the existing `postgres-data` volume. Browser API requests use `localhost:5051`; container-to-container database requests use `postgres:5432`.

Startup applies migrations and imports the bundled vocabulary only if there are no decks. The 515 entries form six decks (100/100/100/100/100/15 cards). Restarting fills blank learning fields on cards matching both source rank and infinitive, preserving existing content, original vocabulary and review progress. `rank` / `frequencyRank` is the source-list order, not a verified frequency ranking.

For manual migration commands, install `dotnet-ef` 10.0.15 and run `dotnet ef database update --project src/Ordkort.Api` with the same connection string. `SeedData__Enabled=false` disables startup migration/import when managing initialization separately.

Each entry includes a Danish example, Chinese translation, usage notes and Danish speech text. Dictionary IPA is available for 504 entries; the remaining 11 have dictionary audio links. Recording URLs are available for 24 entries overall. Source IPA conventions and compound abbreviations are preserved and explained in usage notes. See [learning content sources](docs/VERB_DATA.md).

The frontend shows deck summaries, searchable cards, statistics and review cards with forms, meanings, examples, usage and available IPA. Danish vocabulary and Chinese learning translations are preserved within the English interface. Pronunciation playback remains later frontend work. Browser speech synthesis depends on an available Danish voice; API pronunciation fields alone do not play audio.

For source-code development instead of Docker-hosted application containers, stop `api` and `frontend` first to free their ports, keep the Compose database running, and follow [source development setup](frontend/README.md). Vite uses `VITE_API_URL` (default `http://localhost:5000`); the Docker frontend sets it to `http://localhost:5051` at build time. Frontend checks: `npm run build` and `npm run lint` inside `frontend/`.

After Compose is healthy, an optional read-only integration check (requires Node.js) verifies the built frontend, API, database and CORS:

```bash
node scripts/check-compose.mjs
```

Run the tests with Docker running. Testcontainers starts a separate temporary PostgreSQL instance and resets its database between tests; it does not use the local Compose database:

```bash
dotnet test
```

If Docker Desktop on macOS reports an invalid socket bind mount, run:

```bash
TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE=/var/run/docker.sock dotnet test
```

## How SM-2 works

<!-- Short explanation with the formula and an example -->

## What I learned

<!-- Fill in at the end -->

## Word list

The input is the user-provided [original vocabulary PDF](docs/data/verblist.pdf) (`verblist copy.pdf`) (PDF metadata: Anders Basby, 2012-01-25). Despite its “500” title, it contains 515 distinct entries. Danish source forms are retained, including explicitly documented suspected errors; English and Chinese learning glosses were added with dictionary references.

See [data sources, transformation rules, attribution and review notes](docs/VERB_DATA.md). The PDF supplied no redistribution license; its reuse permission remains unconfirmed. Wiktionary-derived glosses are attributed separately under CC BY-SA 4.0. The original PDF is included unchanged at the user’s request; the downloaded dictionary dump is not included.
