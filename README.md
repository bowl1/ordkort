# Ordkort

A Danish vocabulary trainer for 515 verbs, built with **C# / .NET 10, EF Core, PostgreSQL and React**, featuring a testable SM-2 scheduler and transactional review updates.

Hosted on **Azure** with **Bicep infrastructure as code, GitHub Actions OIDC deployments and PR infrastructure previews**, plus **Azure managed identity and Microsoft Entra ID** support for password-free PostgreSQL access.

**Live app** : https://learn-danish.bowen-dev.dk

## Features

- Six fixed vocabulary decks with Danish verb forms, English/Chinese meanings, examples and usage notes.
- Searchable cards and flip-card reviews with Again, Hard, Good and Easy ratings.
- Due-card scheduling, daily review counts and study streaks.

**Decks**

<img src="screenshots/demo1.png" alt="Deck list with due-card counts" width="600">

**Review**

<img src="screenshots/demo3.png" alt="Verb review with forms, examples and rating buttons" width="600">

**Statistics**

<img src="screenshots/demo2.png" alt="Learning statistics with due cards, review count and study streak" width="600">

## Architecture

```mermaid
flowchart LR
    Browser[React / TypeScript] --> Frontend[Azure Static Web Apps]
    Browser --> API[ASP.NET Core Minimal APIs]
    API --> Services[Application services]
    Services --> Scheduler[Pure SM-2 scheduler]
    Services --> EF[EF Core / Npgsql]
    EF --> DB[(Azure PostgreSQL)]
```

### C# backend design

The API follows **Endpoints → Services → EF Core**, keeping HTTP handling, application behavior and persistence separate.

| C# / .NET concept | Application in this project |
| --- | --- |
| Minimal APIs and DTO records | Endpoints validate requests and return DTOs/ProblemDetails instead of EF entities. |
| Object-oriented design | `Deck`, `Card` and `ReviewLog` share an `Entity` base class. Private setters and `Card.ApplySchedule` protect scheduling state. |
| Interfaces and dependency injection | `ReviewService` receives `AppDbContext`, `IScheduler` and `TimeProvider` through its constructor. The scheduler is independent of database and clock access. |
| Async database access | EF Core queries and saves use `async`/`await` and pass `CancellationToken` through. |
| Transactions | One `SaveChangesAsync` commits the card update and review log together, or rolls both back. |
| Testability | xUnit covers pure scheduling rules; FakeTimeProvider controls time; Testcontainers runs API and persistence tests against PostgreSQL. |

A review follows one complete request flow:

```text
Validate rating → Load card → Calculate schedule → Apply card state
                → Save card and review log in one transaction → Return response DTO
```

Start with [ReviewEndpoints](src/Ordkort.Api/Endpoints/ReviewEndpoints.cs), [ReviewService](src/Ordkort.Api/Services/ReviewService.cs), [Card](src/Ordkort.Api/Models/Card.cs) and [Sm2Scheduler](src/Ordkort.Api/Scheduling/Sm2Scheduler.cs). EF Core migrations and idempotent imports initialize vocabulary while preserving existing progress.

## Azure and CI/CD

| Concern | Implementation |
| --- | --- |
| Frontend | React + Vite build hosted on Azure Static Web Apps Free |
| Backend | .NET 10 API hosted on Azure App Service F1 |
| Database authentication | App Service managed identity obtains Microsoft Entra tokens; no database password in the final cloud configuration |
| Network | TLS certificate verification, PostgreSQL firewall rules and one exact frontend CORS origin |
| Deployment | GitHub Actions tests/builds and publishes from `main`, authenticating to Azure through OIDC |
| Infrastructure review | Bicep defines resources; same-repository infrastructure PRs receive a what-if summary from a separate read/preview identity |


## Run locally

Requires Docker. Source development and tests also require the .NET 10 SDK and Node.js. Set `POSTGRES_PASSWORD` in an uncommitted `.env` file, then run:

```bash
docker compose up -d --build --wait
```

- Frontend: <http://localhost:5173>
- API: <http://localhost:5051/api/decks>
- Development API documentation: <http://localhost:5051/scalar>

Compose starts PostgreSQL, the API and an Nginx frontend. The database uses a persistent volume; `docker compose down` retains it.

## Tests

```bash
dotnet build -c Release --warnaserror
dotnet test -c Release            # Docker must be running
cd frontend
npm ci
npm run lint
npm run build
```

The backend suite contains **160 tests**, covering SM-2 calculations, card behavior, transactions, API validation, CORS, imports and database permissions. Integration tests use real PostgreSQL through Testcontainers; fake time controls scheduling tests. Cloud managed identity requires separate Azure verification.

## SM-2 scheduling

New cards are due immediately. Again resets the interval to one day. Successful reviews schedule one day, then six days, then `round(previous interval × previous ease)`. Quality adjusts the ease factor, with a minimum of 1.3. The next due date is calculated from the actual review time.

The scheduler implements [the project's documented SM-2 rules](docs/DESIGN.md) with hand-calculated test cases.

## Repository

```text
src/Ordkort.Api/       Minimal APIs, services, domain models, scheduler and EF Core
frontend/              React, TypeScript and Vite
tests/Ordkort.Tests/   Unit and PostgreSQL integration tests
infra/                 Bicep, database authorization SQL and deployment guide
.github/workflows/     CI, application deployment and infrastructure previews
```
