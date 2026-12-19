# ADR-0003 — Course-Required Stack: Microsoft SQL Server, NUnit and Moq

Date: 2026-12-12. Status: Accepted. Related decision: DEC-003.

Status note (2026-12-18): `InitialCreate` remains the first SQL Server migration; three later migrations build on it (`TranscriptWords`, `SectionFromProposal`, `SourceOriginalColumns`, all 2026-12-13).

## Context

The AppDev course sets the stack for this project: MVC only, with C# and .NET, and these tools for Windows students: Visual Studio 2026, **Microsoft SQL Server** with SQL Server Management Studio, and **NUnit & Moq** for testing and mocking. The app was built on SQLite and xUnit ([FRD §5.1](../frd.md#51-minimal-architecture-and-free-dependencies) said "EF Core with SQLite"), which does not meet that list. An earlier attempt at this switch (Dec 6–8) was set aside unfinished. A TypeScript Render Workflows experiment added to the repository on 2026-12-12 also broke "MVC only, no other languages".

## Decision

- **Database:** Microsoft SQL Server through `Microsoft.EntityFrameworkCore.SqlServer`.
  - By default the app uses the local SQL Server Express instance (`.\SQLEXPRESS`, Windows sign-in), with a database named after the private-storage root (`roughcut_<hash>`), so it opens in SSMS. `ConnectionStrings:RoughCut` points the app at another server, such as Azure SQL Database in cloud mode.
  - The migrations are one fresh SQL Server `InitialCreate`. The SQLite migration history is retired.
  - Media stays in private storage (`App_Data/` by default). Nothing goes under `wwwroot`.
- **One writer at a time:** SQLite serialized all writers (`BEGIN IMMEDIATE`), and the app's rules depend on that: one active job per input, approval bound to one revision, and deletion blocking later writes. SQL Server locks rows instead.
  - Every transaction the app opens takes one exclusive application lock (`sp_getapplock`, `WriteLock`), so writers still run one at a time.
  - Every save runs in a transaction, even one EF Core would send bare (`AutoTransactionBehavior.Always`). Bulk `ExecuteUpdate`/`ExecuteDelete` calls go through `ApplicationDbContext.WriteAsync`. `WriteGuard` refuses any write sent outside a transaction, so new code cannot skip the lock unnoticed.
  - Every connection waits up to 5 seconds for a locked row (`SET LOCK_TIMEOUT`, `LockTimeout`).
  - The concurrency tests (`AtomicityTests`, `AuditRegressionTests`, `DatabaseConcurrencyTests`) prove this on SQL Server.
- **Tests:** NUnit 4 for every test. Moq where a real interface exists (`IJobHandler`); no interfaces are invented only to be mocked.
  - Each test gets its own SQL Server database, dropped afterwards.
  - Fixtures are instance-per-test-case and run in parallel by fixture.
  - On a machine without SQL Server Express (CI), `ROUGHCUT_SQLSERVER` names the server that holds the test databases.
- **Hosting:** Render cannot host SQL Server, so `render.yaml` is removed. The hosted copy runs on Azure for Students: App Service (Linux F1) plus Azure SQL Database ([deploy.md](../deploy.md)). Hosting stays opt-in ([ADR-0002](ADR-0002-opt-in-cloud-hosting.md)).
- **One language:** the TypeScript `workflows/` folder is removed. Background work stays in the C# `JobWorker`.
- **Existing data:** the owner's local SQLite database was copied once into SQL Server, with every table's row count checked. The `roughcut.db` file is kept untouched as a backup.

## Alternatives

- **Keeping SQLite:** simplest, but it is not SQL Server and SSMS cannot open it.
- **Serializable isolation with deadlock retries at each write site:** more code at 16 sites, and new deadlock paths. The single application lock keeps SQLite's proven write semantics in one place.
- **Keeping xUnit with NUnit-style helpers:** does not meet the course tool list.
- **Keeping Render:** it would need an outside SQL Server anyway.

## Consequences

- Tests need a SQL Server instance: SQL Server Express locally, a container on CI. The full suite takes about four minutes.
- Writers still queue, as they did on SQLite. Reads outside a transaction never wait for the write lock.
- A connection string or password for a hosted database lives only in host settings, never in the repository.

Reversal: supersede this ADR with a new Accepted record. Switching providers again means new migrations, a one-off data copy, and re-proving the concurrency tests on the new engine.
