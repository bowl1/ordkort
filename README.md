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

## Run everything with Docker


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

## Azure deployment

The cloud setup splits the frontend and the API into two services. All resources are defined in [infra/main.bicep](infra/main.bicep).

```mermaid
flowchart LR
    Dev["GitHub repository"] -->|"Actions: OIDC + build + deploy"| SWA["Static Web Apps (Free)<br/>React build"]
    Dev -->|"Actions: OIDC<br/>API-only ZIP"| App
    User["Browser"] -->|"HTTPS: page"| SWA
    User -->|"HTTPS: /api, CORS exact origin"| App["App Service F1<br/>.NET 10 API"]
    App -->|"Managed identity + Entra token<br/>SSL VerifyFull + firewall"| PG[("PostgreSQL Flexible Server<br/>Standard_B1ms")]
```

| Part | Service | How it is deployed |
| --- | --- | --- |
| Frontend | Azure Static Web Apps (Free) | `.github/workflows/frontend-deploy.yml` builds `frontend/` on pushes to `main` and uploads `dist` |
| API | Azure App Service, Linux F1 | `.github/workflows/backend-deploy.yml` tests/builds the API and deploys an API-only ZIP using OIDC |
| Database | Azure Database for PostgreSQL Flexible Server 17 | Bicep; firewall rules allow only the App Service outbound IPs |
| Database authentication | App Service managed identity + Microsoft Entra | No database password in the final cloud configuration; Key Vault is retained during migration |

- The browser calls the API directly at `VITE_API_URL`. The API runs in Production and allows CORS only from the frontend's exact HTTPS origin, `https://learn-danish.bowen-dev.dk` (`Cors__FrontendOrigin`, set by Bicep from `frontendCustomDomain`; falls back to the Static Web App default hostname when no custom domain is configured).
- No secrets are stored in the repository: cloud database access uses managed identity after the staged migration, and both workflows authenticate with OIDC; the Static Web Apps upload token is fetched and masked at runtime rather than stored as a GitHub Secret.
- Startup applies migrations and imports the vocabulary, the same as locally.
- F1 is a free shared tier with a daily CPU quota; the API may cold-start after idle time.

Setup steps, migration order and troubleshooting are in [infra/README.md](infra/README.md).





Cloud database authentication uses `Database__Authentication=ManagedIdentity` and a password-free connection string. Local Docker and tests retain password authentication. Existing Azure deployments must follow **prepare → managedIdentity → entraOnly**, including SQL identity mapping and table ownership transfer, before disabling passwords; see [migration instructions](infra/README.md#数据库无密码迁移t61r). The template defaults to the final `entraOnly` stage, so explicitly export `ORDKORT_DB_AUTH_STAGE=prepare` for the first migration deployment. No cloud migration is performed by tests or application deployment workflows.
