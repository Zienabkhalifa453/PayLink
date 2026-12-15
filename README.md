# PayLink

Bill-payment and wallet backend: customers pay electricity, water, mobile and internet bills from a digital wallet.
Built with **.NET 8**, **MySQL 8.4**, **Docker Compose** and **GitHub Actions**.

<!-- Replace OWNER/REPO with your GitHub repository path. -->
[![CI](https://github.com/OWNER/REPO/actions/workflows/ci.yml/badge.svg)](https://github.com/OWNER/REPO/actions/workflows/ci.yml)

## Run it (two commands)

Requires Docker Desktop (or Docker Engine with the Compose plugin).

```bash
git clone <repository-url> paylink && cd paylink
docker compose up --build
```

Then open:

| What | URL |
|---|---|
| API docs (Swagger UI) | http://localhost:5080/swagger |
| API liveness | http://localhost:5080/health/live |
| API readiness (database) | http://localhost:5080/health/ready |
| Loaded modules | http://localhost:5080/api/system/info |
| Mock billers | http://localhost:5090 |

Stop with `Ctrl+C`; remove containers and data with `docker compose down -v`.
No `.env` file is needed. To change ports or passwords, copy `.env.example` to `.env`.

## Develop without Docker

Requires the .NET 8 SDK (or newer) and a MySQL 8.4 database. The easiest is to run only the database in Docker:
`docker compose up -d db` (MySQL on `localhost:3307`, database and user `paylink`, password `paylink_dev`: local development only).
Port 3307 keeps it clear of a MySQL already installed on 3306. Database tests start their own MySQL with Testcontainers, so Docker must be running.

```bash
dotnet build PayLink.sln                                   # build (warnings are errors)
dotnet test PayLink.sln                                    # run all tests
dotnet format PayLink.sln --verify-no-changes              # lint, same check as CI
dotnet run --project src/PayLink.Api                       # API on http://localhost:5080
dotnet run --project mocks/PayLink.MockBillers --urls http://localhost:5090
```

Tests with coverage (same as CI):

```bash
dotnet test PayLink.sln --settings coverage.runsettings --collect "XPlat Code Coverage" --results-directory TestResults
```

## Web console (React)

`web/` is a React app for trying the whole system by hand: customers, agents, support and admins. It needs Node.js 20 or newer and an API on `http://localhost:5080`.

```bash
cd web
npm install        # once
npm run dev        # http://localhost:5173
```

See [web/README.md](web/README.md) for the screens and the test scenarios.

## Architecture

A **modular monolith**: one deployable API, split into modules that each own their code, tests and data,
and talk to each other only through public interfaces. Architecture tests fail the build if one module references another.

| Module | Responsibility |
|---|---|
| Accounts and Wallet | Customers, agents, verification levels, wallets, ledger, holds, top-ups, refunds |
| Biller Catalog | Billers, services, input fields, min/max amounts |
| Payment Processing | Payment life cycle, idempotency, orchestration |
| Biller Integration | One adapter per biller; timeout, retry, callbacks |
| Fees and Commissions | Fixed, percentage, tiered and promotional fees; agent commission |
| Notifications | SMS, email, push with retry |
| Fraud Checks | Daily limit, velocity, blocked accounts (chain of rules) |
| Reconciliation | Nightly settlement-file comparison and difference report |

## Documentation

- [DevOps foundation: layout, pipeline, branch rules, team workflow](docs/devops/README.md)
- Requirements: `docs/requirements.md`
- Design diagrams: `docs/design/`
- Architecture decisions: `docs/adr/`:
  [ADR-003: MySQL instead of PostgreSQL](docs/adr/ADR-003-mysql-database.md),
  [ADR-004: transactional outbox for payment events](docs/adr/ADR-004-transactional-outbox.md),
  [ADR-005: ElectroCo API v2 inside its adapter](docs/adr/ADR-005-electroco-api-v2.md)
- AI prompt log: `docs/prompt-log.md`
