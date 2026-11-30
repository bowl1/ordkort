# Ordkort

A local, single-user Danish verb trainer built with C# and ASP.NET Core. It uses spaced repetition to help learners practice 515 entries from a supplied vocabulary list.

The interface is English. Danish vocabulary and Chinese learning translations are preserved. Progress and remaining verification work are tracked in [TASKS.md](TASKS.md).

## Features

- Six fixed decks containing 100, 100, 100, 100, 100 and 15 cards.
- Infinitive, present, past and past participle forms, English/Chinese meanings, examples and usage notes.
- Read-only card browsing with search across Danish infinitives and English/Chinese meanings.
- Flip-card practice with Again, Hard, Good and Easy ratings, plus keyboard shortcuts 1–4.
- Automatic continuation after each batch of 20 due cards; completion appears only when the API returns no due cards.
- Total cards, currently due cards, reviews today and consecutive study days.
- OpenAPI and Scalar documentation for the local API.

Deck/card creation, editing and deletion are outside the current scope. Only submitting a review writes study progress. Pronunciation metadata is available, but an audio player has not been implemented.

## Run everything with Docker

Docker Desktop with Docker Compose is enough to run the app. A host .NET SDK and Node.js are needed only for source development or the checks described below.

On first use, create `.env` in the repository root with your own local database password:

```dotenv
POSTGRES_PASSWORD=replace-with-your-own-long-local-password
```

Keep an existing `.env` and its password when continuing with an initialized database. `.env` is ignored by Git. Compose constructs the API connection string from this password; no manual `export` is needed for Docker mode.

From the repository root:

```bash
docker compose up -d --build --wait
```

The first build downloads images and dependencies. Subsequent builds reuse cached layers.

| Service | Host address | Container port |
| --- | --- | --- |
| Frontend | http://localhost:5173 or http://127.0.0.1:5173 | 80 |
| API documentation | http://localhost:5051/scalar | 8080 |
| PostgreSQL | `127.0.0.1:5433` | 5432 |

Compose waits for PostgreSQL to become healthy, then starts the API, then the frontend. The API applies migrations before listening. An empty application imports the vocabulary into six decks. Later starts skip duplicate imports and fill only blank learning fields on matching entries, preserving existing content and review progress.

Useful commands:

```bash
docker compose ps                 # Service status
docker compose logs -f api        # API logs; Ctrl+C stops following logs
docker compose down               # Stop/remove containers, retain the database volume
docker compose up -d --wait       # Start again with existing images and data
```

PostgreSQL stores data in the named `postgres-data` volume. It survives normal container recreation and `docker compose down`. Adding `-v` to `down` deletes the volume and its data. A persistent volume is not a backup.

The local stack uses Development for Scalar and CORS, and exposes ports only on loopback. It is not a public Azure deployment configuration. Within Docker, the API connects to `postgres:5432`; the browser connects to `localhost:5051`.

## Use the app

1. Open a deck with **Browse cards** to inspect forms and meanings. **Search** accepts a Danish infinitive or an English/Chinese meaning; **Clear** restores the full deck.
2. Expand **Example & usage** to read the learning notes.
3. Choose **Review** or **Check due cards**. Recall the answer, then select **Reveal answer**.
4. Rate the card using a button or a number key:

| Button | Meaning | Keyboard key | API quality |
| --- | --- | --- | --- |
| Again | Forgot the answer | 1 | 1 |
| Hard | Remembered with difficulty | 2 | 3 |
| Good | Remembered normally | 3 | 4 |
| Easy | Remembered easily | 4 | 5 |

A successful save advances to the next card. While saving, repeat submissions and the page's back action are blocked. If the save result cannot be confirmed, **Reload due cards** rereads server state instead of automatically posting the score again.

Returning to the deck list refreshes due counts. **Statistics** reads saved server data; its **Refresh** button reloads it. Daily review totals and streaks use UTC dates. Repeated reviews of one card count separately. If today has no reviews yet, a streak may continue from yesterday.

## Architecture

Nginx serves the compiled React app. The browser calls the API; only the API connects to PostgreSQL.

```mermaid
flowchart LR
    UI["React and TypeScript"] -->|HTTP| API["Minimal API endpoints"]
    API --> Queries["DeckService / CardService / StatsService"]
    API --> Review["ReviewService"]
    Queries --> DB["AppDbContext / EF Core"]
    Review --> DB
    Review --> Scheduler["IScheduler / Sm2Scheduler"]
    DB --> PG[("PostgreSQL")]
```

- **Endpoints** bind and validate HTTP inputs, call services and return DTOs. EF entities are not returned directly.
- **Services** coordinate database operations. `ReviewService` reads a card, calls the scheduler, applies its result and adds a log in one save.
- **Card** protects scheduling properties with private setters and changes them through `ApplySchedule`.
- **Sm2Scheduler** is pure calculation: it receives state, quality and time, with no database or clock access.
- **TimeProvider** supplies current time to services and can be replaced by a fake clock in tests.

The single `SaveChangesAsync` in the review flow lets EF Core save the card update and review log in one transaction.

### Repository guide

```text
src/Ordkort.Api/
  Endpoints/       HTTP routing and response mapping
  Services/        Card, deck, review and statistics operations
  Scheduling/      Pure SM-2 algorithm and value records
  Models/          Entity, Deck, Card and ReviewLog
  Dtos/            Request/response records
  Data/            DbContext, initialization, verbs.json and migrations
frontend/src/
  api/             Typed fetch functions and API configuration
  components/      ReviewScreen, CardList and StatsScreen
  App.tsx          Deck list and simple view navigation
tests/Ordkort.Tests/
  Scheduling/      Algorithm tests
  Models/          Card behavior tests
  Services/        Review coordination and transaction tests
  Data/            Constraints, migrations, imports and backfill tests
  Api/             HTTP and CORS integration tests
  Infrastructure/  Test app factory and temporary PostgreSQL fixture
scripts/check-compose.mjs   Read-only running-stack check
```

The stack uses .NET 10, ASP.NET Core Minimal APIs, EF Core with Npgsql, PostgreSQL 17, React, Vite and TypeScript. Tests use xUnit, WebApplicationFactory, Testcontainers and FakeTimeProvider. The GitHub Actions workflow restores, builds and tests the backend; remote CI verification is tracked separately in TASKS.md.

## How SM-2 works

Each card tracks consecutive successful reviews, its previous interval, an ease factor and its next due time. New cards start with repetitions `0`, interval `0`, ease `2.5`, and are due immediately.

- **Again** resets repetitions to `0`, sets the interval to one day and leaves ease unchanged.
- **Hard / Good / Easy** count as success. The first success schedules one day; the second schedules six days.
- Later successes use `round(previous interval × previous ease)`, with midpoint rounding away from zero.
- After calculating a successful interval, update ease with the chosen quality `q`:

```text
difference = 5 - q
ease = max(1.3, previousEase + 0.1 - difference × (0.08 + 0.02 × difference))
nextDueAt = reviewTime + intervalDays
```

Example sequence, with each row starting from the previous row's result:

| Review | Repetitions | Interval | Ease |
| --- | --- | --- | --- |
| New card | 0 | 0 days | 2.50 |
| Good | 1 | 1 day | 2.50 |
| Good | 2 | 6 days | 2.50 |
| Hard | 3 | 15 days | 2.36 |
| Again | 0 | 1 day | 2.36 |

The Hard row still uses the **previous** ease of 2.50 to calculate `6 × 2.50 = 15`. Its reduced ease affects later intervals. Due dates always start from the actual review time, including late reviews.

These are the project's specified SM-2 rules, not a personalized prediction of memory. See [Sm2Scheduler.cs](src/Ordkort.Api/Scheduling/Sm2Scheduler.cs), the hand-calculated cases in [TASKS.md](TASKS.md#sm-2-test-cases), and [the design](docs/DESIGN.md).

## API overview

JSON uses camelCase. The frontend only calls the existing read and review endpoints.

| Method | Path | Result |
| --- | --- | --- |
| GET | `/api/decks` | Decks with current due counts |
| GET | `/api/decks/{deckId}` | One deck |
| GET | `/api/decks/{deckId}/cards?search=...` | Read-only card list/search |
| GET | `/api/decks/{deckId}/due?limit=20` | Due cards, oldest first |
| POST | `/api/cards/{id}/review` | Save a quality and return the new schedule |
| GET | `/api/stats` | `totalCards`, `dueCount`, `reviewedToday`, `streakDays` |
| GET | `/health` | Application liveness; not a continuous database probe |

A review request contains `{ "quality": 4 }`. Accepted values are `1`, `3`, `4`, `5`. Expected validation/not-found errors use ProblemDetails. Scalar and `/openapi/v1.json` are available only in Development.

Due cards satisfy `DueAt <= now`, including overdue cards, but excluding cards due later today. Card search matches infinitives and both meanings without case sensitivity; `%`, `_` and backslash are treated as literal search text.

## Develop and verify

For source development, install .NET 10 SDK and a Vite-compatible Node version (20.19+ in the 20 series, or 22.12+). This project has been checked with Node 26. See [frontend development setup](frontend/README.md) for the separate host API/Vite workflow. Stop Compose's `api` and `frontend` before using the same ports for host processes.

The host API reads `ConnectionStrings__Default`; it does not automatically load the root `.env`. Compose supplies that configuration for its API container. Host Vite reads `VITE_API_URL`, defaulting to `http://localhost:5000`; the Docker frontend build explicitly uses `http://localhost:5051`.

Backend checks, from the repository root with Docker running:

```bash
dotnet build --configuration Release --warnaserror
dotnet test --configuration Release
```

Testcontainers creates separate temporary PostgreSQL instances. The tests do not use or clear the local Compose database. On macOS, if a Docker socket bind error occurs:

```bash
TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE=/var/run/docker.sock dotnet test --configuration Release
```

Frontend checks:

```bash
cd frontend
npm ci
npm run build
npm run lint
```

With the Compose stack healthy, this optional Node check performs only read/OPTIONS requests:

```bash
node scripts/check-compose.mjs
```

It verifies the running services, built assets, API data, container connectivity and CORS. It does not replace browser checks for flipping, keyboard controls, retry actions and small-screen layout.

## Common local problems

| Symptom | Check |
| --- | --- |
| CORS error from `127.0.0.1` | Development explicitly allows HTTP origins `localhost:5173` and `127.0.0.1:5173`. Rebuild the API after policy changes. Other ports, HTTPS and external origins are not allowed. |
| Port already in use | Check `docker compose ps` and leftover host `dotnet run` / `npm run dev` processes. The local stack uses 5173, 5051 and 5433. |
| Password authentication fails | The password in `.env` must match the role already initialized in the database volume. Editing `.env` alone does not change an existing database role's password. |
| Source changes are not visible | Docker serves compiled output. Run `docker compose up -d --build --wait` after changing source. |
| API responds but data will not load | Inspect `docker compose logs api` and database status. `/health` checks application liveness; it does not prove the database is currently reachable. |
| Today's statistics differ from local midnight | Daily review totals and streaks use UTC dates. |

## C# and .NET learning focus

For a learner with Java experience, these are the main concepts illustrated by the code:

| Concept | Where to look | What to understand |
| --- | --- | --- |
| Encapsulation | [Card](src/Ordkort.Api/Models/Card.cs) | Scheduling state changes through a method rather than public setters. |
| Interfaces and composition | [ReviewService](src/Ordkort.Api/Services/ReviewService.cs) | The service receives `IScheduler`, DbContext and a clock through its constructor. |
| Immutable data | [Scheduling records](src/Ordkort.Api/Scheduling/CardState.cs) and DTOs | Records represent algorithm inputs/results and explicit HTTP contracts. |
| Async I/O | [CardService](src/Ordkort.Api/Services/CardService.cs) | Await database calls and propagate cancellation instead of blocking a request thread. |
| ORM and transactions | [AppDbContext](src/Ordkort.Api/Data/AppDbContext.cs) | EF maps entities/relationships and persists tracked changes. |
| Testing | [SM-2 tests](tests/Ordkort.Tests/Scheduling/Sm2SchedulerTests.cs) | Compare pure logic against hand-calculated cases; use HTTP tests and real PostgreSQL for integration behavior. |

A useful learning exercise is to explain one review end to end: browser request → endpoint → service → scheduler and entity → database save → response DTO.

## Vocabulary sources and limitations

The [original vocabulary PDF](docs/data/verblist.pdf) was supplied by the user, with metadata naming Anders Basby and the date 2012-01-25. Although its title says 500, it contains 515 distinct entries. `frequencyRank` stores source-list order, not a verified frequency ranking. Original forms, including documented suspected errors, are preserved.

Examples, usage and Chinese learning translations were prepared for this app and have not been fully reviewed by a Danish teacher. Notation is provided for 504 cards, sourced from dictionaries or labelled word-by-word components; the remaining 11 have recording links. There are 24 recording links overall. Source notation, compound abbreviations and component-by-component pronunciations are explained in [VERB_DATA.md](docs/VERB_DATA.md).

That document also records dictionary attribution and licenses. Wiktionary-derived material has separate CC BY-SA attribution; the supplied PDF did not include redistribution permission, which remains unconfirmed. No complete downloaded dictionary dump is bundled.

## Remaining verification and optional work

Real application screenshots and browser interaction/mobile checks are still pending because the browser connection was unavailable during verification. No screenshot or simulated UI image is included here. The running app can be viewed at the addresses above.

Pronunciation playback, optional Azure deployment and remote GitHub CI confirmation remain separate work. See [TASKS.md](TASKS.md) for current status; this README does not mark unperformed checks as complete.
