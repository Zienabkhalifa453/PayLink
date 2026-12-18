# PayLink

Bill-payment and wallet backend: customers pay electricity, water and mobile top-up bills from a digital wallet, themselves or at an agent.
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
and talk to each other only through public interfaces. Architecture tests fail in CI if one module references another ([ADR-002](docs/adr/ADR-002-module-contracts.md)).

| Module | Responsibility |
|---|---|
| Accounts and Wallet | Customers, agents and staff, verification levels, blocks, wallets with an append-only ledger, holds (released when a payment fails, captured when it completes), top-ups, adjustments, audit trail, payment history |
| Biller Catalog | Billers, services, input fields, min/max amounts, enabled or disabled |
| Payment Processing | Payment life cycle, quotes, idempotency, orchestration, agent payments, re-queries of Unknown payments, recovery of stalled payments, outbox for payment events, support search, Reversals, daily totals |
| Biller Integration | One adapter per biller (ElectroCo, AquaCo, TopUpNet); live timeout, late answers, callbacks, status inquiries, settlement files |
| Fees and Commissions | Fixed, percentage, tiered and promotional fees; agent commission |
| Notifications | SMS and push after a payment's final result, with retries |
| Fraud Checks | Blocked accounts, velocity, amount range, daily limit (chain of rules) |
| Reconciliation | Nightly comparison with each biller's settlement file: resolves Unknown payments, reports differences |
| Configuration | Admin changes fees, limits and timeouts at runtime: versioned, audited, applied to the next request without a redeploy |

## Documentation

- [DevOps foundation: layout, pipeline, branch rules, team workflow](docs/devops/README.md)
- [Requirements (Phase 1)](docs/requirements.md)
- [Design diagrams (Phase 1)](docs/design/README.md)
- Architecture decisions: `docs/adr/`:
  [ADR-001: modular monolith](docs/adr/ADR-001-modular-monolith.md),
  [ADR-002: modules talk only through contracts and events](docs/adr/ADR-002-module-contracts.md),
  [ADR-003: MySQL instead of PostgreSQL](docs/adr/ADR-003-mysql-database.md),
  [ADR-004: transactional outbox for payment events](docs/adr/ADR-004-transactional-outbox.md),
  [ADR-005: ElectroCo API v2 inside its adapter](docs/adr/ADR-005-electroco-api-v2.md)
- [Quality analysis: performance, availability, modifiability](docs/adr/quality-analysis.md)
- [Design patterns: problem, before, AI prompt, critique, final code](docs/design-patterns.md)
- [Deployment comparison: local vs two cloud options](docs/devops/deployment-comparison.md)
- [Load test: 100 payments/s, and one biller down (k6, NFR-02/NFR-03)](loadtest/README.md)
- AI prompt log: `docs/prompt-log.md`
