# AGENTS.md — Ordkort

Ordkort is a Danish vocabulary trainer for the most common Danish verbs, using spaced repetition (SM-2).
It is a portfolio project: code must be clean, readable and easy to explain in an interview.

**Source of truth:** `docs/DESIGN.md` (data model, API, SM-2 rules, tests).
**Task list:** `TASKS.md` (small tasks, done criteria, SM-2 test cases).
**Current product scope:** fixed bundled vocabulary. Deck/card endpoints are read-only; do not add user creation, editing or deletion. Review submission is the only business write endpoint.
If a task conflicts with `docs/DESIGN.md`, stop and ask. If you change the API or data model, update `docs/DESIGN.md` in the same change.

## Workflow (follow for every task)

1. **One task at a time.** Work on exactly one task from `TASKS.md`, on its own branch:
   `feat/<task-id>-<short-name>` (e.g. `feat/t2.1-sm2-scheduler`), `fix/...` for bug fixes.
2. **Plan first, then wait.** Before writing code, reply with a short plan: files you will add or change,
   the tests you will write, and any open questions. Wait for confirmation before implementing.
3. **Tests first.** Write the tests for the task, run `dotnet test`, and confirm the new tests fail
   (or do not compile) for the expected reason. Then write the implementation until all tests pass.
4. **Stay in scope.** Do only what the task asks. No drive-by refactors, renames or formatting changes
   in unrelated files. If you notice something else worth fixing, list it under "Open items".
5. **Small commits.** Use Conventional Commits: `feat:`, `fix:`, `test:`, `refactor:`, `docs:`, `chore:`.
6. **Finish with a summary:** what changed, files touched, how to run/test it, open items.
   Tick the task's checkbox in `TASKS.md`.

### Before saying a task is done (PR checklist)

- [ ] `dotnet build` has no warnings; `dotnet test` is green
- [ ] New behaviour is covered by tests written before the implementation
- [ ] No secrets, no `DateTime.Now`, no EF entities returned from endpoints
- [ ] `docs/DESIGN.md` updated if the API or data model changed
- [ ] Frontend tasks: `npm run build` and `npm run lint` pass

## Stack

- Backend: .NET 10, ASP.NET Core Minimal APIs, C#
- Data: Entity Framework Core + PostgreSQL (`Npgsql.EntityFrameworkCore.PostgreSQL`), migrations in `src/Ordkort.Api/Data/Migrations`
- API docs: `Microsoft.AspNetCore.OpenApi` + `Scalar.AspNetCore` (UI at `/scalar`, Development only)
- Tests: xUnit, `Microsoft.AspNetCore.Mvc.Testing` (WebApplicationFactory), `Testcontainers.PostgreSql`, `Microsoft.Extensions.TimeProvider.Testing`
- Frontend: React + Vite + TypeScript in `frontend/`
- CI: GitHub Actions (`.github/workflows/ci.yml`)

Do not add other NuGet or npm packages without asking first.

## Repository layout

```
Ordkort/
├── Ordkort.sln
├── AGENTS.md
├── TASKS.md
├── docker-compose.yml          # local PostgreSQL
├── .env.example                # copy to .env (not committed)
├── docs/DESIGN.md
├── src/Ordkort.Api/
│   ├── Program.cs              # startup, DI, endpoint registration
│   ├── Endpoints/              # DeckEndpoints, CardEndpoints, ReviewEndpoints, StatsEndpoints
│   ├── Scheduling/             # ReviewQuality, CardState, ScheduleResult, IScheduler, Sm2Scheduler
│   ├── Services/               # ReviewService, StatsService
│   ├── Data/                   # AppDbContext, SeedData, verbs.json, Migrations/
│   ├── Models/                 # Entity (base), Deck, Card, ReviewLog
│   └── Dtos/                   # request/response records
├── tests/Ordkort.Tests/
│   ├── Scheduling/             # Sm2SchedulerTests (pure unit tests)
│   ├── Models/                 # CardTests
│   ├── Infrastructure/         # PostgresFixture, ApiFactory
│   └── Api/                    # endpoint tests
├── frontend/
└── README.md
```

## Commands

```bash
# one-time
dotnet tool install --global dotnet-ef
cp .env.example .env

# all services (database, API, static frontend)
docker compose up -d --build --wait

# source development: release application ports, retain the database
docker compose stop api frontend
docker compose up -d postgres

# backend
dotnet ef database update --project src/Ordkort.Api
dotnet run --project src/Ordkort.Api -- --urls http://localhost:5051

# tests (Docker must be running: Testcontainers starts its own PostgreSQL)
dotnet test

# frontend
cd frontend && npm install && npm run dev
```

## Configuration

- Connection string key: `ConnectionStrings:Default` (env var `ConnectionStrings__Default`).
- docker-compose: image `postgres:17`, host port `5433` (container port `5432`), database `ordkort`, user `ordkort`, password from `.env` (`POSTGRES_PASSWORD`).
- Never commit secrets. `.env` is in `.gitignore`; only `.env.example` with placeholder values is committed.
- Frontend reads the API base URL from `VITE_API_URL` (default `http://localhost:5000`).
- Compose serves the frontend at `http://localhost:5173` and API at `http://localhost:5051`; the container connection uses `postgres:5432`. See README for manual source-development connection setup.
- CORS: Development allows only `http://localhost:5173` and `http://127.0.0.1:5173`. Production permits only the exact HTTPS origin configured by `Cors:FrontendOrigin` (`Cors__FrontendOrigin`), populated by Bicep from `frontendCustomDomain` when set (currently `learn-danish.bowen-dev.dk`), otherwise from the Static Web App default hostname. Exactly one origin: when a custom domain is set, the default hostname cannot call the API. Without that setting, production cross-origin access is denied. No wildcard origins or cross-origin credentials; GET/POST and Content-Type only. Preview domains or multiple origins require an explicit design change.

## Object-oriented design (keep to this)

- **`Entity`** — abstract base class with `Id` and `CreatedAt`. `Deck`, `Card` and `ReviewLog` inherit from it. No deeper inheritance.
- **`Card` protects its own state.** Scheduling properties (`EaseFactor`, `IntervalDays`, `Repetitions`, `DueAt`)
  have `private set`. They change only through `card.ApplySchedule(ScheduleResult result)`.
  `card.IsDue(DateTimeOffset now)` answers whether it should be reviewed. A factory `Card.CreateNew(...)`
  sets the new-card defaults. Keep a private parameterless constructor for EF Core.
- **`ReviewQuality`** — enum: `Again = 1`, `Hard = 3`, `Good = 4`, `Easy = 5`. Map the API's integer to it at the endpoint; invalid values are 400.
- **`CardState`** and **`ScheduleResult`** — immutable `record` types (value objects).
- **`IScheduler`** — interface: `ScheduleResult Schedule(CardState state, ReviewQuality quality, DateTimeOffset now)`.
  **`Sm2Scheduler`** implements it. It is pure: no database, no clock, no I/O. Registered in DI as a singleton.
  `ReviewService` depends on `IScheduler`, not on `Sm2Scheduler`.
- Prefer composition over inheritance; services receive their dependencies through constructor injection.

## Code conventions

- Nullable reference types enabled; no warnings left behind.
- DTOs are `record` types; never return EF entities from endpoints.
- Endpoints stay thin: validate input, call a service, map to DTO. No business logic in endpoints.
- All "current time" comes from an injected `TimeProvider`. Never call `DateTime.Now`, `DateTime.UtcNow` or `DateTimeOffset.Now` directly.
- Use `DateTimeOffset` for timestamps, stored in UTC.
- Database access is `async` with `CancellationToken` passed through.
- Errors use ProblemDetails: 400 invalid input, 404 not found, 405 unsupported method on a read-only path.
- JSON uses camelCase (ASP.NET Core default).
- Keep files small and names descriptive. Comment *why*, not *what*.
- Frontend interface text is English. Preserve Danish vocabulary and Chinese learning translations; keep necessary code comments short and in Chinese.

## SM-2 rules (must match docs/DESIGN.md)

- Quality values: Again = 1, Hard = 3, Good = 4, Easy = 5.
- q < 3 (Again): repetitions = 0, interval = 1 day, ease factor unchanged.
- q ≥ 3: interval = 1 (first success), 6 (second), then round(previous interval × **previous** ease factor,
  `MidpointRounding.AwayFromZero`); repetitions + 1;
  then ease = max(1.3, ease + 0.1 − (5 − q)(0.08 + 0.02(5 − q))).
- DueAt = now + interval days. New cards: ease 2.5, interval 0, repetitions 0, DueAt = import time.
- The expected values for each case are listed in `TASKS.md` → "SM-2 test cases". Tests must use exactly those.

## Testing rules

- Every change keeps `dotnet test` green. Run it before you finish a task.
- `Sm2Scheduler`: one unit test per row of the SM-2 test-case table (use `[Theory]` where it helps). Compare ease factors with `precision: 2`.
- `ReviewService` and API tests run against a real PostgreSQL via Testcontainers; reset data between tests.
- Use `FakeTimeProvider` to control time; advance it to test due dates.
- Test names: `Method_Scenario_ExpectedResult`.
- Do not delete or weaken an existing test to make a change pass. If a test seems wrong, say so and ask.

## Seed data

- `src/Ordkort.Api/Data/verbs.json`: array of `{ rank, infinitive, present, past, pastParticiple, en, zh }`.
- On startup: apply migrations, then import verbs if no decks exist, 100 verbs per deck ("Common verbs 1–100", …).
- Skip infinitives that already exist; log and skip invalid entries. Import must be idempotent.
- Do not invent or edit verb data. If `verbs.json` is missing, use a 5-verb sample and say so.

## Keep it simple

- Prefer simple, conventional .NET patterns over clever abstractions.
- No CQRS, MediatR, AutoMapper, repositories over EF, or extra class libraries.
