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

T1.1 provides the API scaffold, `/health`, and development API documentation. Database migrations, vocabulary endpoints, and the frontend are planned in later tasks.

Run the current scaffold:

```bash
dotnet run --project src/Ordkort.Api
# http://localhost:5000/health
# http://localhost:5000/scalar
```

Planned full setup (available as later tasks are completed):

```bash
cp .env.example .env
docker compose up -d
dotnet tool install --global dotnet-ef
dotnet ef database update --project src/Ordkort.Api
dotnet run --project src/Ordkort.Api      # API docs at /scalar

cd frontend && npm install && npm run dev
```

Run the tests (T1.1 tests need no database; later integration tests require Docker):

```bash
dotnet test
```

## How SM-2 works

<!-- Short explanation with the formula and an example -->

## What I learned

<!-- Fill in at the end -->

## Word list

<!-- Source and license of the verb list -->
