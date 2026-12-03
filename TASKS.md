# TASKS.md — Ordkort

Work through these in order, one task per branch and pull request (see `AGENTS.md` → Workflow).
Each task: **plan → tests first (see them fail) → implement → tests green → review → squash merge**.
Tick the box when implementation and its required checks are complete; track merge state and live verification separately.

## Current status — 2026-12-03

- Application and infrastructure work through **T6.1s** is merged into `main` (`60f9b1d`). Frontend and backend OIDC deployment is complete, as confirmed by the project owner.
- Latest main CI: [successful build and tests](https://github.com/bowl1/ordkort/actions/runs/46996895426). Local Release build has zero warnings/errors and **160 tests pass**.
- Portfolio documentation (T6.2/T6.2a–c), screenshots and the C# backend overview are consolidated on `feat/t6.2c-readme-cloud-intro`; not yet merged into main.
- Database Entra support is implemented. The owner reported successful SQL role grants and ownership transaction; final `managedIdentity`/`entraOnly` runtime verification has not been recorded.
- Three owner-provided screenshots (decks, review and statistics) are included under README Features. Frontend interaction/mobile checks remain open; screenshots do not prove those behaviors. No new UI test package is planned.

Per-task test counts and statements about cloud operations below describe the checks performed when that task was implemented, not the current deployment state. Branch names are historical implementation references; the merge status above is authoritative.

## Remaining verification

- [ ] **Database Entra cutover:** confirm the deployed backend uses `Database__Authentication=ManagedIdentity` and a password-free connection string; restart and verify reads/review writes, then disable password authentication (`entraOnly`) and repeat. Keep GitHub `DATABASE_AUTH_STAGE` consistent. Do not mark complete based on `/health` alone.
- [ ] **Migration cleanup:** after successful cutover, remove the temporary workstation-IP firewall rule; separately retire the obsolete database secret, Key Vault read assignment and legacy role membership if no longer used. Retain the database and vault.
- [ ] **Frontend acceptance:** record browser checks for deck loading/retry, search, flip/review buttons and keys, failed-save recovery, statistics and a narrow/mobile viewport (T5.1–T5.3).
- [x] **Portfolio media:** three owner-provided application screenshots are included in README Features (T6.2).


---

## Milestone 1 — Project setup and decks

- [x] **T1.1 Scaffold the solution**
  - **Status:** verified and integrated into local `main` from `feat/t1.1-scaffold`. Build: zero warnings; tests: 5 passed; local `/health`, `/scalar`, and OpenAPI: HTTP 200.
  - Create `Ordkort.sln`, `src/Ordkort.Api` (ASP.NET Core, Minimal API), `tests/Ordkort.Tests` (xUnit), add packages from `AGENTS.md`.
  - `docker-compose.yml` (postgres:17) and `.env.example`. OpenAPI + Scalar in Development.
  - Add `GET /health` returning 200.
  - **Tests first:** `ApiFactory` (WebApplicationFactory) + test `GetHealth_ReturnsOk`.
  - **Done when:** `dotnet build` has no warnings, `dotnet test` green, `/scalar` opens locally.

- [x] **T1.2 CI pipeline**
  - **Status:** merged into main; GitHub CI on main commit `60f9b1d` completes successfully. PR #2 also has successful Build and test checks, satisfying the original PR criterion. Current backend suite contains 160 tests.
  - `.github/workflows/ci.yml`: on push and pull request → restore, build, test (Testcontainers works on `ubuntu-latest`).
  - **Done when:** the PR for this task shows a green check.

- [x] **T1.3 Data model and first migration**
  - **Status:** integrated into local `main` from `feat/t1.3-data-model`; tests first failed to compile because models/context did not exist, then all 11 tests passed against PostgreSQL 17. Release build: zero warnings; migration matches the model.
  - `Entity` base class, `Deck`, `Card`, `ReviewLog`, `AppDbContext`, indexes from `docs/DESIGN.md`, initial migration.
  - `Card` follows the OOP rules in `AGENTS.md` (`private set`, `Card.CreateNew`, private EF constructor). `ApplySchedule` comes in T2.2.
  - **Tests first:** `PostgresFixture` (Testcontainers); `Migrations_ApplyToEmptyDatabase`; `Card_DuplicateInfinitiveInSameDeck_Throws`.
  - **Done when:** migration applies to a fresh database; tests green.

- [x] **T1.4 Deck endpoints**
  - **Current scope:** T4.3 retains GET only; original CRUD completion details below are historical.
  - **Status:** squash-merged into local `main` from `feat/t1.4-deck-endpoints`; 16 new API tests first failed against missing routes, then all 27 tests passed against PostgreSQL. Release build: zero warnings. Real HTTP CRUD, Scalar HTML, and OpenAPI routes verified.
  - `GET/POST /api/decks`, `GET/PUT/DELETE /api/decks/{deckId}` with DTO records and ProblemDetails.
  - **Tests first:** create → 201 with Location; get existing → 200; get missing → 404; empty name → 400; delete → 204 then 404.
  - **Done when:** all deck endpoints work in Scalar; tests green.

## Milestone 2 — SM-2 scheduling (pure logic, no database)

- [x] **T2.1 Scheduler**
  - **Status:** squash-merged into local `main` from `feat/t2.1-sm2-scheduler`; tests first failed to compile before scheduling types existed. All 39 tests pass, including the 8 specification rows, due date, midpoint rounding, repeated Hard minimum, and singleton registration. Release build: zero warnings.
  - `ReviewQuality` enum, `CardState` and `ScheduleResult` records, `IScheduler`, `Sm2Scheduler`. Register `IScheduler` in DI.
  - **Tests first:** one test per row of the SM-2 test-case table below, plus the due-date test. Write them before `Sm2Scheduler` exists.
  - **Done when:** every row passes; `Sm2Scheduler` has no dependency on EF Core or `TimeProvider`.

- [x] **T2.2 Card behaviour**
  - **Status:** squash-merged into local `main` from `feat/t2.2-card-behaviour`; tests first failed to compile because ApplySchedule/IsDue were missing, then all 44 tests passed. New tests cover import-time due status, all four schedule fields, and one second before/at/after due time. Release build: zero warnings.
  - `Card.ApplySchedule(ScheduleResult)` and `Card.IsDue(DateTimeOffset now)`.
  - **Tests first:** `CardTests` — new card is due at import time; after `ApplySchedule` the four scheduling fields match the result; `IsDue` is false one second before `DueAt` and true at `DueAt`.
  - **Done when:** tests green; scheduling fields cannot be set from outside `Card`.

## Milestone 3 — Cards and the review flow

- [x] **T3.1 Card endpoints**
  - **Current scope:** T4.3 retains listing/search only; original write operations and their tests were retired with the approved scope change.
  - **Status:** squash-merged into local `main` from `feat/t3.1-card-endpoints`; 27 new API cases first produced 23 missing-route failures and 4 passing not-found checks. All 71 tests now pass against PostgreSQL; Release build: zero warnings. Covers create/list/search/update/delete, duplicate constraints, validation, and preservation of review progress.
  - `GET/POST /api/decks/{deckId}/cards` (`?search=` on infinitive and meanings), `PUT/DELETE /api/cards/{id}`.
  - **Tests first:** create → 201; duplicate infinitive in same deck → 409; same infinitive in another deck → 201; search finds by Danish and by English; unknown deck → 404.

- [x] **T3.2 Due cards**
  - **Status:** squash-merged into local `main` from `feat/t3.2-due-cards`; 12 new cases first produced 11 missing-route failures and 1 passing not-found check. All 83 tests now pass against PostgreSQL; Release build: zero warnings. Covers deck isolation, due-time boundaries, ordering/ties, default/explicit limits, invalid limits, and advancing FakeTimeProvider.
  - `GET /api/decks/{deckId}/due?limit=20` — cards with `DueAt <= now`, oldest first.
  - **Tests first (FakeTimeProvider):** returns only due cards; ordered by `DueAt`; respects `limit`; a card becomes due after time is advanced.

- [x] **T3.3 Submit a review**
  - **Status:** squash-merged into local `main` from `feat/t3.3-submit-review`; tests first failed to compile because ReviewService did not exist. All 100 tests now pass against PostgreSQL; Release build: zero warnings. Covers four valid ratings, invalid/malformed requests, missing cards, review logs, due-list progression, IScheduler delegation, one save, and rollback on log failure.
  - `POST /api/cards/{id}/review` with `{ "quality": 4 }`. `ReviewService` loads the card, calls `IScheduler`, calls `card.ApplySchedule`, writes a `ReviewLog`, saves once.
  - **Tests first:** valid review → 200 with new interval and due date; `ReviewLog` row written with `IntervalAfter`/`EaseAfter`; quality 2 or 6 → 400; unknown card → 404; after a "Good" the card is no longer in the due list.

## Milestone 4 — Seed data and statistics

- [x] **T4.1 Import verbs**
  - **Status:** squash-merged into local `main` from `feat/t4.1-import-verbs`; tests first failed to compile before SeedData existed. All 115 tests pass against PostgreSQL; Release build and local publish: zero warnings. Bundled PDF data contains 515 entries (source order, not frequency rank), imported into 6 decks. Published-app smoke test verified migration, first import, repeat startup, and preservation of review progress. Source/translation notes and original-form issues recorded in `docs/VERB_DATA.md`. PDF redistribution permission remains unconfirmed.
  - Read `Data/verbs.json` at startup after migrations; 100 verbs per deck; validate entries.
  - **Tests first:** import into empty database creates the expected decks and cards; running it twice creates no duplicates; an invalid entry is skipped and the rest are imported.

- [x] **T4.1a Vocabulary learning content**
  - **Status:** implemented on `feat/t4.1a-verb-learning-content`. Tests first failed for missing learning fields/enricher; the custom-translation pairing test also failed before its fix. All 127 tests pass against PostgreSQL; Release build: zero warnings, zero errors. Publish includes all 515 enriched entries. Original lexical fields verified unchanged; 504 entries have dictionary IPA, 11 have recording fallback, all 515 have speech text. Playback UI remains a frontend task.
  - Add a Danish example, Chinese translation, common usage, dictionary pronunciation/audio where available, and Danish speech text for all 515 entries.
  - Add nullable learning fields and a migration; expose them through card DTOs and imports.
  - Backfill only empty learning fields on matching source rank/infinitive; preserve existing content, original forms, and review progress. Legacy custom-content protection remains for compatibility, not as an editing feature.
  - **Tests first:** complete bundled data; import and API round-trip; idempotent/non-destructive backfill; legacy migration upgrade; pronunciation language and valid audio URLs.
  - **Done when:** all 515 entries enriched; build has no warnings; all tests pass; sources and API/model changes documented.

- [x] **T4.1b Code comments**
  - **Status:** completed on `feat/t4.1b-code-comments`, based on the existing T4.1a branch. Added concise Chinese comments throughout handwritten application/test code; retained existing scheduler and DTO explanations. Verified C# changes contain comments only. Build: zero warnings/errors; all 127 tests passed.
  - Add short Chinese comments explaining application/test responsibilities and key .NET patterns.
  - Keep existing clear comments; exclude generated migration code; change no executable code.
  - **Validation:** existing tests and warning-free build; no new behaviour tests needed for comments only.

- [x] **T4.2 Stats endpoint**
  - **Status:** implemented on `feat/t4.2-stats`, based on the current T4.1b branch. All 12 new API tests first failed with 404 before implementation. All 139 tests now pass against PostgreSQL, including statistics with a Europe/Copenhagen session time zone; Release build: zero warnings/errors. Covers empty data, cross-deck counts, due boundaries, repeated reviews, UTC midnight, streak gaps and future-log exclusion.
  - `GET /api/stats` (fields as in `docs/DESIGN.md`).
  - **Tests first (FakeTimeProvider):** total cards, currently due cards, UTC daily review-log counts, and UTC streak match seeded data; cover midnight, repeated reviews, missing days and future logs.
  - **Contract:** all four fields retained; daily counts and streak use UTC, and an unfinished today can continue yesterday's streak.

- [x] **T4.3 Fixed vocabulary only**
  - **Status:** completed on `feat/t4.3-fixed-vocabulary`, based on T4.2. Seven rejection/OpenAPI tests failed before removal and now pass. Retired 33 cases tied to removed write operations, retained read/search/learning-field coverage with direct database setup, and added 7 fixed-vocabulary cases: all 113 tests pass. Release build has zero warnings/errors. No schema migration, data reset, vocabulary edits or packages added.
  - Remove deck/card create, update and delete routes, request DTOs, service writes and duplicate-response mapping.
  - Retain fixed vocabulary content, read/search/due queries, reviews, statistics, existing data and review progress.
  - Replace retired write-operation tests with rejection/data-preservation and OpenAPI tests; keep query coverage with database-only setup.
  - Update API design and frontend scope; no data reset, schema changes or new packages.

## Milestone 5 — Frontend (React + Vite + TypeScript)

Frontend has no test framework yet (do not add one without asking). Check each task with `npm run build`, `npm run lint` and by clicking through it.

- [ ] **T5.1 Scaffold and deck list** — Vite app in `frontend/`, typed API client using `VITE_API_URL`, page listing decks with due counts.
  - **Status:** implementation integrated into main from `feat/t5.1-deck-list`; browser acceptance remains pending. CORS tests first produced 3 expected failures and 4 passing denial cases. All 120 backend tests pass; Release build has zero warnings/errors. Frontend build and template Oxlint pass. Isolated HTTP smoke check verified Vite serving, alternate API configuration, CORS and 6 decks / 515 due cards. Recorded browser acceptance is missing: visual/mobile/click-through checks are still pending, so the task remains unchecked.
  - Loading, empty and retry states implemented; frontend has no editing operations or extra UI/state/router/test packages. See frontend/README.md for run instructions and manual checks.
- [ ] **T5.2 Review screen** — show infinitive → flip to see forms, meanings and example → buttons Again/Hard/Good/Easy (keys 1–4) → next card; "done for today" state.
  - **Status:** implemented on `feat/t5.2-review-screen`. Frontend build/lint and warning-free backend build pass; all 120 backend tests pass. No backend API/model changes or new packages. Isolated smoke check invoked the actual frontend API module: 20 + 1 + 0 due-card batches, all four ratings, 21 saved reviews and refreshed deck count, plus HTTP error and request cancellation checks.
  - Includes synchronous duplicate-submit guard, keyboard mapping, focus handling, failed-save resynchronization without automatic POST retry, batch continuation and count refresh on return. Recorded browser acceptance is still missing; flip/keyboard/click-through/mobile checks remain pending, so the task stays unchecked.
- [ ] **T5.3 Card list and stats** — search fixed cards in a deck and show statistics; no editing.
  - **Status:** implemented on `feat/t5.3-cards-stats-english`. All frontend UI copy/metadata is English; Danish and Chinese learning data and Chinese code comments are retained. Frontend build/lint and zero-warning Release backend build pass; all 120 backend tests pass. Actual frontend API-module smoke check covered Danish/English/Chinese searches, literal wildcards, no matches, deck isolation, statistics, HTTP errors and cancellation without writing learning data.
  - CardList has submitted-query search, Clear, count/empty/error states and native details; StatsScreen shows four server statistics and refresh. No new packages or API/model changes. Frontend Docker image rebuilt/deployed; served English HTML/bundle and Compose connectivity verified. Recorded browser acceptance is missing: interaction/mobile/error-retry checks remain pending, so the task stays unchecked.

- [x] **T5.3a Loopback CORS fix**
  - **Status:** completed on `fix/t5.3a-loopback-cors`. New IP-origin GET/preflight cases first failed (3 failed, 10 passed). All 126 tests now pass; Release build has zero warnings/errors. API image rebuilt/replaced and healthy; real GET and JSON POST preflight responses return the matching allow-origin for both loopback names. Other origins remain denied. Verification used only GET/OPTIONS, without submitting reviews or resetting data.
  - Allow both explicit HTTP 5173 origins (localhost and 127.0.0.1) in Development; preserve other restrictions.
  - **Tests first:** GET and GET/JSON POST preflight for the IP origin fail before implementation; other ports/schemes and Production remain denied.
  - Update configuration notes and Compose smoke check; rebuild only API, then verify real response headers without submitting reviews.

## Milestone 6 — Ship it

- [x] **T6.1a Local Compose startup**
  - **Status:** completed on `feat/t6.1a-compose-local`. Integration check first failed because api was absent. Images built successfully; three services are healthy. Existing decks/cards/reviews/migration fingerprints match before switching and after restart. A separate fresh project verified 2 migrations, 6 decks and 515 cards, then its disposable volume was removed. All 120 backend tests pass; Release build has zero warnings/errors; frontend build/lint pass. Actual local stack remains running. No new NuGet/npm packages or schema changes.
  - API and frontend multi-stage Dockerfiles, build-context ignore rules, all three Compose services with health-based dependencies.
  - One command starts the stack on loopback ports 5173 / 5051 / 5433; reuse the existing database volume and private password.
  - **Tests first:** read-only Compose integration check fails when api/frontend services are missing. Verify build, connected services, static files, vocabulary and data preservation across switching/restart; run existing backend/frontend checks.

- [x] **T6.1b Combined application publish** (historical; retired by T6.1l)
  - Build React into the ASP.NET Core publish directory's wwwroot; use same-origin API requests in production.
  - Add a repeatable local publish script without new packages; preserve separate Compose development services.
  - **Tests first:** production page/static asset requests initially return 404 (3 failed, 5 passed); verify API/documentation/missing assets retain 404 ProblemDetails.
  - **Status:** completed on `feat/t6.1b-combined-publish`. All 134 tests pass, including 8 new production hosting cases; Release build has zero warnings/errors; frontend build/lint pass. Real published-app HTTP smoke verifies HTML, assets, same-origin configuration, page fallback and original API 404/405. Output is artifacts/publish; see docs/PUBLISH.md. No Azure resources created or existing learning data written.

- [ ] **T6.1 Cloud deployment verification** — React on Static Web Apps, API on App Service, managed PostgreSQL and Bicep. Application/OIDC deployment is complete; final database Entra cutover and post-restart read/write verification remain pending. Combined frontend/backend hosting and local upload scripts are retired.

- [x] **T6.1c App Service Bicep templates**
  - Define Linux App Service/.NET 10, managed PostgreSQL 17, database, HTTPS, TLS connection and outbound-IP firewall rules.
  - Add non-secret parameter examples, short Chinese comments and CLI deployment instructions; synchronize the approved App Service design.
  - **Tests first:** scripts/check-infra.mjs fails because main.bicep is absent; then compile main/module/parameters and check production, secure password, HTTPS/TLS, database and firewall contracts. Existing 134 tests pass before implementation.
  - **Status:** completed on `feat/t6.1c-app-service-bicep`. Bicep main/module/parameter compilation and deployment-contract checks pass without compiler/linter warnings; Release build has zero warnings/errors; all 134 application tests pass. Generated JSON is ignored; temporary validation parameters are deleted. No cloud login, resource creation or app upload performed; subscription what-if and live connectivity remain part of the future deployment task.
- [x] **T6.1d Bicep learning comments**
  - Add detailed Chinese explanations of parameters, resources, App Service Plan/runtime, PostgreSQL, secure configuration, dependencies and firewall loops.
  - Comments only in all three Bicep/parameter files; no new tests or deployment changes.
  - **Status:** completed on `feat/t6.1d-bicep-comments`. Source code excluding comments is unchanged, and compiled ARM JSON (including nested module) matches exactly. Bicep compilation and infrastructure checks pass; Release build has zero warnings/errors; all 134 tests pass. No cloud deployment performed.

- [x] **T6.1e Key Vault connection secret** (historical; superseded by T6.1r after Entra cutover)
  - Add Key Vault with RBAC/soft delete/purge protection; use App Service system-assigned identity and Secrets User role.
  - Move the connection string to a secret and keep only a Key Vault reference in application settings; preserve C# configuration and TLS.
  - **Tests first:** added checks fail on the original direct connection string; verify secure input, vault, identity, read-only role/scope, secret/reference and deployment dependencies. Existing 134 tests pass before implementation.
  - **Status:** completed on `feat/t6.1e-key-vault`. Bicep compilation and secret/reference/identity/RBAC/dependency checks pass without compiler warnings. Release build: zero warnings/errors; all 134 application tests pass. No packages, API/model changes, cloud login or resource deployment. Live reference resolution and RBAC propagation remain deployment checks; F1 changes remain separate.

- [x] **T6.1f Free App Service plan**
  - Restrict App Service SKU to F1 in template and parameter example; use Free tier, disable Always On, omit dedicated instance capacity.
  - Preserve Key Vault, PostgreSQL, HTTPS and health path; document shared CPU limits, cold starts and separate database/secret costs.
  - **Tests first:** added configuration checks fail with B1 != F1 before template changes; verify template defaults/allowed values, Free tier, capacity, Always On and compiled example parameters.
  - **Status:** completed on `feat/t6.1f-free-app-service`. New checks first failed on B1 != F1, then Bicep/template-parameter/configuration checks passed with no compiler warnings. Release build: zero warnings/errors; all 134 application tests pass. No cloud login, resource updates or new packages. Subscription quota and live deployment remain unverified.

- [x] **T6.1g Deployment shell script** (retired by T6.1k)
  - Add a Bash 3.2-compatible script for updating existing deployments: code-only by default, optional --infra preview/apply, explicit confirmation and subscription binding.
  - Reuse the publish script, keep passwords out of command arguments, stop on errors and clean temporary ZIPs; include Chinese comments and usage instructions.
  - **Tests first:** mock-based check initially fails because deploy-azure.sh is absent; verify code-only/full modes, cancellation, preview/apply/build/upload failures, empty password, subscription override, help and invalid flags. No live Azure operations.
  - **Status:** completed on `feat/t6.1g-deploy-script`. Bash syntax and 12 mocked workflow checks pass; Release build has zero warnings/errors; all 134 application tests pass. No cloud commands executed by this task, no new packages. User reports cloud deployment already completed; scripts target the existing deployment and live execution remains untested.

- [x] **T6.1h Deployment script learning comments** (retired with script by T6.1k)
  - Explain Bash options, parameter handling, variable defaults, cleanup traps, subscription selection, password input and deployment flow with Chinese comments.
  - Comments only; executable lines verified unchanged. Bash syntax and 12 mocked workflow checks pass without Azure access.
  - **Status:** completed on `feat/t6.1h-deploy-comments`. Executable script lines verified unchanged; Bash syntax and 12 mocked workflow checks pass. Release build: zero warnings/errors; all 134 application tests pass. No new behavior tests needed and no Azure operations executed.

- [x] **T6.1i Static Web Apps frontend**
  - Host React in Static Web Apps Free and deploy main through GitHub Actions; keep .NET API, PostgreSQL and Key Vault separate.
  - Add exact configurable production CORS, static navigation config, Bicep frontend/output settings and API-only packaging; preserve local workflows and add Chinese comments.
  - **Tests first:** production CORS tests initially show 8 failures/18 passes; infrastructure check fails for missing staticSites; deployment mock fails because API-only flag is absent. Existing tests retained.
  - **Status:** completed on `feat/t6.1i-static-web-apps`. Release build: zero warnings/errors; all 148 application tests pass. Infrastructure compile check, mocked deployment checks, Bash syntax, frontend build/lint pass; API-only package contains no wwwroot and frontend dist includes staticwebapp.config.json. No cloud writes, push, GitHub setup or new packages; production CORS rule change explicitly approved. Initial SWA migration is complete; OIDC publishing is recorded under T6.1j and supersedes the earlier token-Secret/local-script instructions.

- [x] **T6.1j Frontend/backend OIDC deployment**
  - Use azure/login OIDC in both workflows; backend publishes tested API-only ZIP; frontend obtains/masks its SWA upload token at runtime instead of a stored Secret.
  - Add a deployment managed identity, exact repository/main federated credential and resource-scoped roles; preserve website runtime identity and current region choices.
  - **Tests first:** workflow check fails for missing id-token permission; infrastructure check fails for missing managed identity. Existing 148 app tests pass; new checks validate subject/audience/roles and no stored credentials.
  - **Status:** completed locally on `feat/t6.1j-oidc-deployment`. Workflow assertions, Bicep compilation and scoped identity/role checks pass; Release build has zero warnings/errors; all 148 application tests pass; frontend build/lint pass. No cloud writes, push, identity bootstrap or new npm/NuGet packages. The owner subsequently confirmed frontend/backend OIDC deployment complete; database authentication is a separate T6.1r migration.

- [x] **T6.1k GitHub-only application deployment**
  - Remove the explicitly retired local API upload script and its dedicated mocked tests; retain both OIDC workflows, local build tooling, Bicep initialization and Compose.
  - Replace manual upload instructions and architecture references with GitHub workflow triggers; keep historical task entries marked retired.
  - **Validation:** existing OIDC workflow checks and warning-free build/full application tests; no new business behavior or replacement tests for the retired script.
  - **Status:** implemented on `feat/t6.1k-github-only-deployment`; OIDC workflow checks pass, Release build has zero warnings/errors, and all 148 application tests pass. No cloud changes or deployment execution.

- [x] **T6.1l Remove combined frontend hosting**
  - Remove API static files/page fallback and combined publish mode; simplify workflow command and documentation.
  - **Tests first:** page and asset checks fail with 200 instead of 404 under the old implementation; retain unknown-route checks.
  - **Status:** implemented on `feat/t6.1l-remove-combined-hosting`; Release build has zero warnings/errors, all 148 tests and OIDC workflow checks pass. Backend publish verified with API/vocabulary and no wwwroot. No cloud operations.

- [x] **T6.1m PR infrastructure preview**
  - Separate PR OIDC identity with resource-group read + what-if/validate actions; no deployment or data-plane permissions.
  - Compile infrastructure PRs; same-repository PRs run ProviderNoRbac what-if and update one resource-only review comment. Forks compile only.
  - **Tests first:** workflow check initially fails for missing workflow. Add real comment-script mocks for create/update/failure and escaping; extend Bicep permission/federation checks.
  - **Status:** implemented on `feat/t6.1m-pr-infra-preview`; workflow/comment mocks, Bicep compilation and scoped-role checks pass; Release build has zero warnings/errors and all 148 application tests pass. Initial implementation was local-only. PR #2 subsequently completed compile, preview and comment jobs successfully; the initial Client ID/subject failures are resolved. Future previews remain dependent on their own runtime results.

- [x] **T6.1n Fix immutable OIDC subjects**
  - Match GitHub's observed owner/repository permanent IDs in both main and PR federation subjects; preserve identities, scopes and roles.
  - **Tests first:** compiled-template check fails for missing ID parameters, then verifies both subjects use the shared ID prefix.
  - **Status:** implemented on `fix/t6.1n-immutable-oidc-subject`; compiled Bicep/parameter checks and both workflow checks pass; Release build has zero warnings/errors and all 148 application tests pass. No cloud changes during implementation. Subsequent owner confirmation establishes main OIDC publishing works; PR preview has its own identity and runtime result.

- [x] **T6.1o Preserve existing SWA region**
  - Commit the existing eastus2 template/docs changes and explicitly set the same region in deployment parameters; do not recreate or rename resources.
  - **Tests first:** compiled parameter check fails because staticWebAppLocation is missing; check both template default and actual parameter value.
  - **Status:** implemented on `fix/t6.1o-swa-region`; Bicep/parameter compilation and both workflow checks pass; Release build has zero warnings/errors and all 148 application tests pass. No Azure resource changes.

- [x] **T6.1p Validate CORS before starting the HTTP pipeline**
  - Validate final production origin immediately after Build, before database initialization and CORS option creation; preserve all allowed origins/methods/headers.
  - **Tests first:** invalid-origin tests assert exact error message and verify CORS options were not constructed. Old implementation fails all three timing assertions; fixed implementation passes.
  - **Status:** completed on `fix/t6.1p-cors-startup-validation`. Root cause: validation inside the deferred AddCors callback threw during app.Run, whose finally disposed the host while WebApplicationFactory could still be resolving services, so CI intermittently saw ObjectDisposedException. Validating before Build was rejected because test configuration is only merged at Build. Release build has zero warnings/errors; all 148 tests pass (invalid-origin tests 15/15 repeated runs). No new packages or cloud changes.

- [x] **T6.1q Custom frontend domain in CORS**
  - The custom domain learn-danish.bowen-dev.dk was added in the Portal only; production CORS still allowed the default SWA hostname, so the browser blocked API calls.
  - Add Bicep parameter frontendCustomDomain and conditional staticSites/customDomains (cname-delegation); set Cors__FrontendOrigin and frontendUrl from the custom domain, falling back to the default hostname. Single exact origin kept; no C# change.
  - **Tests first:** infrastructure check fails because the CORS origin does not reference frontendCustomDomain; then verifies parameter default/value, conditional domain resource and output.
  - **Status:** completed on `fix/t6.1q-custom-domain-cors`. Infrastructure, OIDC and preview workflow checks pass; Release build has zero warnings/errors and all 148 tests pass. Read-only what-if against Azure: no deletes or recreations; Cors__FrontendOrigin becomes https://learn-danish.bowen-dev.dk. Bicep apply (needs the database password) not executed.

- [x] **T6.1r Managed identity PostgreSQL authentication**
  - Azure.Identity + shared NpgsqlDataSource; password-free managed identity with valid-token callbacks; keep local Password mode.
  - Bicep Entra admin and prepare/managedIdentity/entraOnly stages; no password parameter or new Key Vault secret. Retain vault/data and exact OIDC/CORS scopes.
  - SQL principal mapping + scoped ownership/grants for current startup migrations; update preview Variables and migration documentation.
  - **Tests first:** new .NET tests fail for missing DatabaseConnection/SQL; compiled infrastructure contract fails for old password parameter. Validate token/config/cancellation and real PostgreSQL grants, migration, sequence writes, data retention and idempotence.
  - **Status:** implemented on `feat/t6.1r-entra-database`; Release build has zero warnings/errors; all 160 application tests and Bicep/workflow checks pass. Owner subsequently reported successful Entra role grants and ownership SQL. Final three-stage cutover, password-disable verification and token lifecycle remain in Remaining verification.

- [x] **T6.1s Serialize PostgreSQL management updates**
  - Order server → Entra administrator → database → firewall module; serialize firewall rule writes with batchSize(1). Preserve names, exact IPs and authentication stages.
  - **Tests first:** compiled-template check fails because firewall lacks the administrator dependency; verify dependencies and serial loop batch size.
  - **Status:** implemented on `fix/t6.1s-serialize-postgres-firewall`; Bicep compilation/dependency/serial-loop checks and workflow checks pass; Release build has zero warnings/errors and all 160 application tests pass. No cloud writes.

- [x] **T6.2a Concise portfolio README**
  - Summarize final features, design, Azure authentication/deployment, local usage and validation; link operational details instead of repeating migration history.
  - **Validation:** documentation links and consistency checks; existing build/tests. No behavior changes or new tests.
  - **Status:** updated on `feat/t6.2a-portfolio-readme`; local links checked, Release build has zero warnings/errors and all 160 application tests pass. Screenshots remain outside this documentation-only task.

- [x] **T6.2b Task status reconciliation**
  - Reconcile merged code, successful main CI and owner-reported deployment/SQL progress; distinguish historical implementation checks from current verification.
  - Preserve incomplete browser checks, final database cutover and media work; leave the SM-2 specification unchanged.
  - **Status:** updated on `feat/t6.2b-task-status`; task IDs/open items and unchanged SM-2 cases checked; all 160 existing tests pass. No new behavior or tests.

- [x] **T6.2c Backend and cloud portfolio introduction**
  - Update only the README opening to highlight C#/.NET application design and Azure/Bicep/OIDC/PR previews, with managed-identity database support.
  - **Validation:** opening wording matches the implementation; existing build/tests, no new behavior tests.
  - **Status:** updated on `feat/t6.2c-readme-cloud-intro`; Release build has zero warnings/errors and all 160 existing tests pass. No runtime or deployment changes.

- [x] **T6.2 Portfolio screenshot/GIF**
  - Concise README text, architecture, run/test instructions and SM-2 summary are complete under T6.2a.
  - Owner provided three screenshots in screenshots/: decks (demo1.png), statistics (demo2.png) and review (demo3.png). Images inspected and linked below README Features with descriptive alt text. No generated or edited screenshots; interaction/mobile acceptance remains a separate open item.
  - **Validation:** image references and ordering checked; existing tests run. Recent three documentation commits and this screenshot update consolidated at the owner’s request.

---

## SM-2 test cases

These expected values are the specification for T2.1. Calculated by hand from the rules in `AGENTS.md`.
The interval uses the ease factor **before** this review; the ease factor is updated afterwards.

| # | Scenario | Before (reps, interval, ease) | Answer | Expected (reps, interval, ease) |
|---|---|---|---|---|
| 1 | New card, first correct answer | 0, 0, 2.5 | Good (4) | 1, 1, 2.5 |
| 2 | Second correct answer | 1, 1, 2.5 | Good (4) | 2, 6, 2.5 |
| 3 | Third correct answer | 2, 6, 2.5 | Good (4) | 3, 15, 2.5 |
| 4 | Easy answer raises ease | 2, 6, 2.5 | Easy (5) | 3, 15, 2.6 |
| 5 | Hard answer lowers ease | 2, 6, 2.5 | Hard (3) | 3, 15, 2.36 |
| 6 | Wrong answer resets | 3, 15, 2.5 | Again (1) | 0, 1, 2.5 |
| 7 | New card, wrong answer | 0, 0, 2.5 | Again (1) | 0, 1, 2.5 |
| 8 | Ease cannot go below 1.3 | 2, 6, 1.35 | Hard (3) | 3, 8, 1.3 |

Working for the less obvious rows:

- Row 4: ease = 2.5 + 0.1 − 0 = **2.6**.
- Row 5: ease = 2.5 + 0.1 − 2 × (0.08 + 0.04) = **2.36**.
- Row 8: interval = round(6 × 1.35 = 8.1) = **8**; ease = 1.35 + 0.1 − 0.24 = 1.21 → floor **1.3**.

**Due date test:** now = `2026-01-01T09:00:00Z`, row 3 → `DueAt` = `2026-01-16T09:00:00Z` (now + 15 days).
