# ADR-003: Use MySQL 8.4 instead of PostgreSQL 16

- **Status:** Accepted, 2026-12-14 (Phase 2)
- **Replaces:** the Phase 1 constraint "PostgreSQL 16" (README, DevOps doc, prompt log)

## Context

Phase 1 fixed PostgreSQL 16 as the database. In Phase 2, after the Accounts and Wallet module was built
on PostgreSQL, the team decided to move to MySQL.

**Why:**

1. **The team already works with MySQL.** MySQL Server 8.0 is installed and running on our development
   machine (as a Windows service on port 3306), and it is the database the team knows best. On PostgreSQL
   we had to set up an extra tool (pgAdmin) just to look at our own tables.
   This is also why the stack uses host port **3307**: 3306 is taken by that MySQL.
2. **Nothing tied us to PostgreSQL.** Phase 1 listed PostgreSQL 16 as a stack constraint (README, Phase 1
   report, prompt-log constraints), but no document gives a reason for it, so no requirement depended on it.
3. **It was the cheapest moment to switch.** Only the Accounts module stored data (see below). Later, with
   Payments, the ledger and Reconciliation on the database, the same switch would have touched every module.

We knew what we gave up (the PostgreSQL features in the table below, and transactional DDL) and accepted it.

Only the Accounts module stores data so far, and only its `Infrastructure` folder talks to the database,
so the business rules, fees, fraud checks and payment states do not change.

## Decision

- MySQL **8.4 LTS** (`mysql:8.4`) in docker-compose, in CI and in the database tests (Testcontainers).
- EF Core provider **Pomelo.EntityFrameworkCore.MySql 8.0.3**, the most widely used EF Core provider for MySQL;
  it supports what we use (snake_case names, computed columns, column collations). EF Core packages moved to 8.0.13, which Pomelo needs.
- **MySqlConnector 2.6.2** (versions before 2.6.1 have advisory GHSA-473q-m89c-ghf8).
- Host port **3307**, so a MySQL already installed on a developer's machine (3306) does not clash.

## What PostgreSQL did for us, and how MySQL does it now

| Need | PostgreSQL 16 | MySQL 8.4 |
|---|---|---|
| Each module owns its tables | `accounts` schema | MySQL has no schemas inside a database: table prefix `accounts_` (Pomelo schema translation), own `accounts_ef_migrations_history` |
| At most one active block per user | Partial unique index `WHERE lifted_at IS NULL` | Stored generated column `active_user_id` (= `user_id` while active, else NULL) with a unique index |
| Ledger and audit are append-only (UPDATE, DELETE) | One row trigger per table | Two triggers per table (one per event), `SIGNAL SQLSTATE '45000'` with `LEDGER_IMMUTABLE` / `AUDIT_IMMUTABLE` |
| Ledger and audit cannot be emptied (TRUNCATE) | Statement trigger | TRUNCATE fires no trigger in MySQL. It needs the DROP privilege, so the app user does not get it (`docker/mysql/init/01-app-user-privileges.sh`) |
| Migrations create triggers as the app user | Allowed | With binary logging on, only SUPER may create triggers: server option `--log-bin-trust-function-creators=ON` |
| A balance read after the wallet lock is current (hard case #4) | READ COMMITTED (default) | Default is REPEATABLE READ, whose snapshot can be older than the lock: ledger transactions start as READ COMMITTED (`Ledger.BeginAsync`) |
| `abc` and `ABC` are different idempotency keys | Text is case-sensitive | Default collation is case-insensitive: the key column uses `utf8mb4_0900_bin` |
| Duplicate detected (phone, idempotency key) | SQLSTATE `23505` | Error `1062` (`MySqlErrorCode.DuplicateKeyEntry`) |

## Consequences

- **Lost: transactional DDL.** A PostgreSQL migration that fails rolls back completely; in MySQL every
  `CREATE`/`ALTER` commits at once, so a migration that fails halfway leaves some tables created.
  Mitigation: small migrations, and every migration runs in CI against a real MySQL (Testcontainers) before it reaches a server.
- The app user cannot `DROP` tables. A future migration that drops a table must be run by an administrator.
- `DateTimeOffset` is stored as `datetime(6)` in UTC; the offset is not kept. All PayLink times are UTC already.
- GUIDs are stored as `char(36)`.

## Alternatives considered

- **Stay on PostgreSQL.** Fewer workarounds (TRUNCATE triggers, partial indexes, transactional DDL); not chosen:
  the team works with MySQL, and every workaround is covered by a test (see *How it is verified*).
- **Oracle's MySql.EntityFrameworkCore provider.** Pomelo is more widely used and supports the EF Core features above.

## How it is verified

- `WalletLedgerTests` (real MySQL): ten concurrent 300.00 holds on 1,000.00 give exactly three successes;
  UPDATE and DELETE on the ledger and audit tables fail with `LEDGER_IMMUTABLE` / `AUDIT_IMMUTABLE`; TRUNCATE is denied.
- `AccountsApiTests`: idempotency keys that differ only in case are different keys; a second active block is refused.
- CI's Docker job starts the full stack and checks `/health/ready` (a `SELECT 1` on MySQL).
