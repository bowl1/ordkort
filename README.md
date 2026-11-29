# Ordkort

A flashcard app for learning the 500 most common Danish verbs, with spaced repetition (SM-2).

> 🚧 Work in progress — see [TASKS.md](TASKS.md) for progress.

<!-- Screenshot or GIF of the review screen goes here -->

## Features

- 500 common Danish verbs with all forms (infinitive, present, past, past participle), English and Chinese meanings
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

Requirements: .NET 10 SDK, Docker, Node.js 20+

The API provides `/health`, development API documentation, the initial EF Core data model and migration, deck CRUD endpoints at `/api/decks`, card CRUD/search endpoints, and due-card queries at `/api/decks/{deckId}/due?limit=20`. Reviews can be submitted to `POST /api/cards/{id}/review` with `{ "quality": 4 }`; the API applies SM-2 and records the review atomically. The frontend is planned in milestone 5.

Run the current scaffold:

```bash
dotnet run --project src/Ordkort.Api
# http://localhost:5000/health
# http://localhost:5000/scalar
```

To create the local database, copy `.env.example` to `.env`, replace its password placeholder, then run:

```bash
docker compose up -d
# Set this to match your local .env password; the API does not load .env automatically.
export ConnectionStrings__Default='Host=localhost;Port=5432;Database=ordkort;Username=ordkort;Password=YOUR_LOCAL_PASSWORD'
dotnet tool install --global dotnet-ef --version 10.0.15
dotnet ef database update --project src/Ordkort.Api
dotnet run --project src/Ordkort.Api      # API docs at /scalar
```

The React frontend will be added in milestone 5.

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

<!-- Source and license of the verb list -->
