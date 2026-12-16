# ADR-001: One deployable API split into modules (modular monolith)

- **Status:** Accepted, 2026-11-25 (Phase 1); written down 2026-12-16
- **Note:** the decision was made and built in the Phase 1 skeleton (commit `03afb05`), but this file was never
  written. It records the decision as it was made, and how the code follows it today.

## Context

PayLink has eight areas of work from the requirements (§3.1): Accounts and Wallet, Biller Catalog, Payment
Processing, Biller Integration, Fees and Commissions, Notifications, Fraud Checks and Reconciliation.
They change for different reasons: a new biller changes only Biller Integration (NFR-04), a fee change only Fees.

The team is a small student team with a fixed deadline and one CI pipeline on GitHub Actions.
Every extra service means another container, another deploy, another place to look for logs, and network calls
that can fail between parts of one payment.

## Decision

**One deployable API (`src/PayLink.Api`), split into modules.**

- **Layout**
  - `src/Modules/PayLink.Modules.*`: one project per module (eight today).
  - `src/PayLink.SharedKernel`: what every module needs and no module owns: `IModule`, `Result`/`Error`, `Money`,
    the integration-event types and dispatcher, authentication and roles.
  - `src/PayLink.Contracts`: the public interface of each module (see ADR-002).
  - `src/PayLink.Api`: the host. `ModuleCatalog.All` lists the modules; the host calls each module's
    `AddModule` (services) and `MapEndpoints` (routes). Adding a module is a new project plus one line there.
- **Each module owns its code.** `src/Modules/Directory.Build.props` gives every module ASP.NET Core, the shared
  kernel and the contracts, and nothing else. A module's internal types are visible only to its own `.Tests` project.
- **Each module owns its tests.** Unit tests live in `tests/PayLink.Modules.<Module>.Tests` (Accounts, Fees, Fraud,
  Notifications, Payments, Reconciliation). Catalog and Biller Integration are tested through the API in
  `tests/PayLink.Api.IntegrationTests` (folders `Catalog/` and `Billers/`).
- **Each module owns its tables.** One MySQL database (connection string `ConnectionStrings:PayLink`), but every
  module that stores data has its own EF Core `DbContext`, its own migrations and its own migration history:

  | Module | Table prefix | Migration history table |
  |---|---|---|
  | Accounts and Wallet | `accounts_` | `accounts_ef_migrations_history` |
  | Biller Catalog | `catalog_` | `catalog_ef_migrations_history` |
  | Payment Processing | `payments_` | `payments_ef_migrations_history` |
  | Fraud Checks | `fraud_` | `fraud_ef_migrations_history` |
  | Notifications | `notifications_` | `notifications_ef_migrations_history` |
  | Reconciliation | `reconciliation_` | `reconciliation_ef_migrations_history` |

  Fees and Biller Integration store nothing: fees come from configuration, and Biller Integration hands every
  answer to Payments. A module never reads or writes another module's tables; it asks the owning module through
  its contract. The first version, on PostgreSQL, used one schema per module; ADR-003 turned the schemas into
  table prefixes when the database moved to MySQL.
- At start-up each module migrates its own tables (`Database:MigrateOnStartup`, a hosted service per module).

## Why not microservices

| | Modular monolith (chosen) | Microservices |
|---|---|---|
| Deploy | One API image; `docker compose up` starts the database, the mock billers and the API | One image, pipeline and configuration per service |
| Database | One MySQL server, one database, tables split by prefix | One database per service, or a shared one that breaks the split |
| A call between modules | An in-process method call through an interface | A network call that can time out or fail |
| Transactions | Each module uses a normal database transaction on its own tables (wallet ledger, payment with its outbox row, ADR-004) | The same, plus retries and compensation for every network hop |
| Events | In-process handlers, fed by the outbox (ADR-004) | A message broker from day one |
| Debugging | One process, one log, one debugger | Logs and traces spread over several processes |

The marks are for the backend (requirements §3.4): business rules, the hard cases, tests and CI, not the number
of services. For a student team, every hour spent on service plumbing is an hour not spent on those.

The split stays possible: a module already has its own tables, its own migrations and a public interface. To move
one to its own process, its contract becomes an HTTP API or messages, and the outbox relay publishes to a broker
instead of calling handlers in-process (ADR-004 shows the plan for that step).

## Consequences

- **Good:** one build, one image, one deploy; one database server to run in Docker, CI and the Testcontainers tests;
  calls between modules are fast and cannot be lost on a network.
- **Good:** module boundaries are checked by tests (ADR-002), so the structure does not decay into one big project.
- **Cost:** one process. A crash or a memory leak in one module stops all of them, and the API scales only as a
  whole (more copies of the whole API, not of one module).
- **Cost:** all modules use the same database user. The database does not stop a module from reading another
  module's tables; only code review does (the architecture tests check project references, not SQL).
- **Cost:** a payment touches several modules (Payments, Accounts, Fees, Fraud, Biller Integration), but each
  module commits its own transaction. They are kept consistent by calls that are safe to repeat (for example,
  every `IWalletLedger` call is idempotent per payment), not by one transaction across modules.
- All modules share one release: a change to one module redeploys all of them.

## Alternatives considered

- **Microservices (one service per module).** Rejected for this project: eight services, eight pipelines and a
  broker are too much for the team and time, and the benefits (independent scaling and deploys) are not needed at
  the course's load. See the table above.
- **One project with folders (a "plain" monolith).** Rejected: nothing would stop one area from using another's
  internals, and NFR-04 ("adding a biller changes only Biller Integration") could not be checked automatically.
- **One shared `DbContext` for all tables.** Rejected: any module could query any table, and one migration history
  would tie every module's schema changes together.

## How it is verified

- `tests/PayLink.ArchitectureTests/ModuleBoundaryTests.cs` (details in ADR-002): no module references another,
  every module is its own assembly with a unique name, and the six required modules are in `ModuleCatalog`.
- `GET /api/system/info` lists the modules the host loaded.
- The database tests (`MySqlApiFactory`: Testcontainers, a real MySQL 8.4) start the API on an empty database,
  so every module migrates its own tables, each with its own migration history. CI runs them in the build-test job.
