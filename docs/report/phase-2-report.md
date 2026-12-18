# PayLink: Phase 2 report

Team PayLink · branch `feature/phase-2` · due 18 Dec 2026

This report covers what Phase 2 added to the Phase 1 design: the features, how we tested them, the design
patterns in the code and why we used them, the pipeline, and what is still open. The requirements are in
[requirements.md](../requirements.md), the decisions in [docs/adr](../adr), and the AI use in the
[prompt log](../prompt-log.md).

## 1. What was built

### 1.1 Steps of the Phase 2 plan

| Step | What | Where |
|---|---|---|
| 1-7 | Modules, ledger, catalog, payments, fees, fraud, web console | commits `41843ac` … `d150fa8` |
| 8 | Velocity block stored for 10 minutes after the 6th payment (D-14) | `971a3aa` red, `8f05aeb` green |
| 9 | SMS and push after a payment, with retries (US-8.01/8.02, hard case #5) | `cd3d624` red, `d0a024d` green |
| 10 | Nightly reconciliation with each biller's settlement file (US-10.01, hard case #7) | `c1e37c0` red, `0ab6efb` green |
| 11 | Broker evolution: transactional outbox ([ADR-004](../adr/ADR-004-transactional-outbox.md)) | `475e075` red, `4e88345` green |
| 12 | ElectroCo API v2: only the adapter changes ([ADR-005](../adr/ADR-005-electroco-api-v2.md)) | `ea7c1a6` red, `9d3ea6e` green |
| 13 | Deploy to a self-hosted staging machine, health check, automatic and manual rollback | `.github/workflows`, `deploy/`, [runbook §7](../devops/README.md) |

### 1.2 User stories finished at the end of Phase 2

Before closing Phase 2 we compared the code with every story in the requirements and found these not yet built.
Each was built test-first (a red commit with failing tests, then a green commit):

| Story | Priority | What it does | Endpoint |
|---|---|---|---|
| US-1.04 | Must | A customer's history: payments and top-ups, newest first, with failure reasons | `GET /api/accounts/me/history` |
| US-9.01 | Must | Support finds a payment by PayLink or biller reference: state changes with actor, ledger entries, messages, biller answers | `GET /api/payments/search?reference=` |
| US-7.01 | Must | An agent pays a registered customer's bill from the agent wallet and earns 0.40 × fee; the customer's limits apply (D-05, D-06) | `POST /api/payments/quotes` with `customerPhone` |
| — | (robustness) | A payment left Initiated or FundsHeld by a stopped process is rejected (money released) or sent on, after 120 s | follow-up worker |
| US-11.01 | Should | The Admin changes fees, limits and timeouts at runtime: versioned, audited, next request uses them, no redeploy | `/api/configuration` |
| US-10.02 | Could | Daily totals for the Admin: per biller, Cairo business day, Reversals and clawbacks as separate lines (D-39) | `GET /api/reports/daily-totals?date=` |
| US-9.03 | Could | Reversal of a Completed payment: customer asks, support approves or rejects; commission clawed back (D-11) | `POST /api/payments/{id}/reversal`, `/api/reversals` |

## 2. Testing

- **Integration tests** run the real API against MySQL 8.4 in a Testcontainers container, with the mock billers in
  memory. Each story's acceptance criteria are tests with the AC number in a comment (for example `// AC2`).
- **Unit tests** per module (Accounts, Fees, Fraud, Notifications, Payments, Reconciliation, SharedKernel).
- **Architecture tests** fail if one module project references another (ADR-002).
- **Lint**: `dotnet format --verify-no-changes`, warnings are errors.
- Results on 16 Dec 2026: 367 tests pass (section 6).

**Test-first, honestly.** Steps 1-7 were written code-first and tested afterwards. From step 8 on, and for every
story in 1.2, the failing tests were committed before the code (the "red" and "green" commits in the history).

## 3. Design patterns: where and why

| Pattern | Where | Why we used it |
|---|---|---|
| **State** | `Payments/Domain/States/PaymentState.cs` and one class per state | The payment life cycle (§2.3) has strict rules on which transition is allowed from which state (e.g. no FundsHeld → Failed, D-09). Each state class allows only its own transitions, so an illegal one cannot be written by mistake. |
| **Strategy** | `Fees/Application/Strategies/` (`FixedFeeStrategy`, `PercentageFeeStrategy`, `TieredFeeStrategy`) | Each biller category has its own fee rule; adding a rule is a new class, not a new `if`. |
| **Factory** | `FeeStrategyFactory` | Picks the strategy from configuration, so the caller never knows which rule applies. |
| **Decorator** | `PromotionFeeDecorator` | A promotion wraps any strategy for a time window without changing it. |
| **Chain of Responsibility** | `Fraud/Domain/Rules/` (`ManualBlockRule`, `VelocityRule`, `AmountRangeRule`, `DailyLimitRule`) | Fraud checks run in a fixed order and the first failing rule gives the error code; a new rule is added to the chain. |
| **Adapter** | `BillerIntegration/Adapters/` (`ElectroCoAdapter`, `AquaCoAdapter`, `TopUpNetAdapter`) | Every biller has a different API (REST, SOAP-like, callbacks). The adapter turns each into one `BillerAnswer`. Step 12 proved it: ElectroCo v2 changed only its adapter (ADR-005). |
| **Facade / module contract** | `PayLink.Contracts` (`IWalletLedger`, `IFeeCalculator`, `IFraudCheck`, …) | A module sees one small interface of another, never its tables or classes (ADR-002). |
| **Observer (publish/subscribe)** | `PaymentCompleted` / `PaymentFailed` events, handled by Notifications | Payments does not know who listens; a new listener needs no change in Payments. |
| **Transactional Outbox** | `payments_outbox_messages`, `OutboxRelay` (ADR-004) | The event is saved in the same transaction as the payment, so it is never lost when the process stops after the commit. |
| **Unit of Work / Repository** | EF Core `DbContext` per module | One `SaveChanges` per change keeps the ledger balanced (double entry) in one transaction. |
| **Options** | `IOptionsSnapshot<…>` in Fees, Fraud, Payments, Accounts | Settings are read per request, which is what lets US-11.01 change fees and limits without a redeploy. |

## 4. DevOps

- **CI** (GitHub Actions, `.github/workflows/ci.yml`): restore → lint → build → tests with coverage → coverage gate (≥ 70% lines, NFR-06) → Docker images →
  whole stack started with health checks.
- **CD (step 13)**: on a push to `main` or a `phase-*`/`final` tag, a self-hosted runner backs up the database,
  starts the new images, waits for `/health/ready`, and rolls back to the previous images if the check fails.
  A manual rollback workflow and a database restore script exist. The job is off until the repository variable
  `STAGING_DEPLOY` is `true` (runbook §7.1), so pushes never wait for a runner that is not there.
- Rehearsed locally with Docker (good deploy, broken image → automatic rollback, manual rollback, restore).
- **Run on a real GitHub runner** (18 Dec 2026): a self-hosted Windows runner on a team laptop, with the staging
  secrets in `~/.paylink-deploy/paylink-staging.env` (not in the repository). The CI run for the `final` tag
  (commit `3a8ec1e`) passed all three jobs; "Deploy to staging" took 49 s. Staging then answered `Healthy` on
  `/health/ready` (port 6080), with all three containers on image tag `3a8ec1e`. The automatic and manual
  rollback were rehearsed locally only, not through the runner.
- A second deploy of the **same** commit (the `final` tag pushed again) failed: the rebuilt image was not
  started, and `deploy.sh` recognised the new version only by its image name. Staging stayed healthy on the
  first build. `deploy/lib.sh` now compares image ids and recreates the containers when needed (prompt log P34).
- The runner only runs while it is started on that laptop. Because the repository is public, workflows from
  outside contributors' pull requests need approval before they run (Settings → Actions), so code from a fork
  never runs on the laptop.

## 5. Assumptions and open points

- **Reversal of an agent-paid payment** credits the customer whose bill it was (the story's "I get my money back"),
  and the agent's commission is clawed back even if the agent wallet then goes below zero. *To confirm with the team.*
- A Reversal is paid from PayLink's adjustments account (D-11 says "a PayLink account").
- A payment has at most one Reversal, even if the first was rejected.
- Daily totals count a payment on the Cairo day it reached its final state (Completed, Failed or Refunded);
  failures per biller are Failed and Refunded payments.
- `reversal.include_fee` is an appsettings option (`Payments:ReversalIncludeFee`), not yet one of the runtime
  configuration keys of US-11.01 (that screen handles money, rates and counts only).
- ADR-003 (MySQL instead of PostgreSQL): the "Why" is written (the team works with MySQL, nothing tied us to
  PostgreSQL, and only Accounts used the database when we switched).
- **Event-driven scope (step 11).** Notifications is event-driven through the transactional outbox; Reconciliation
  is a scheduled batch over the billers' daily settlement files, and its results still reach Notifications through
  Payments' outbox. There is no broker container and no service split in `docker compose`; ADR-004 explains why
  and what would change to add them.
- **Load test** ([loadtest/README.md](../../loadtest/README.md), k6 in Docker, one laptop). NFR-02 and NFR-03 pass,
  but only after a configuration change: the first run with ElectroCo down used up the database connection pool
  (100) and the outage spread to the other billers. A payment holds one connection while Fraud and the wallet hold
  take theirs. We raised the pool to 400 and MySQL's limit to 500; the lasting fix (not holding a connection while
  waiting for another) changes the payment flow and is left for later. After an outage, stuck and Unknown payments
  are recovered one at a time, slowly (about an hour for 2,000), with the money held.
- Seven early commits (`9c40954` … `d150fa8`) and `16c6c95` ("Add CI coverage gate and Phase 2 docs", written with
  Claude Code, prompt log P27-P29) do not name the AI tool in the subject, as brief §5 asks. We did not rewrite
  pushed history; this report records it.

## 6. Results

| Check | Result (16 Dec 2026) |
|---|---|
| Build (Release, warnings as errors) | 0 warnings, 0 errors |
| Lint (`dotnet format --verify-no-changes`) | clean |
| Tests | 367 passed, 0 failed: 155 integration, 207 unit, 5 architecture |
| Tests again, with coverage (18 Dec 2026) | 367 passed, 0 failed |
| Line coverage, all production code | **77.8%** (6,182 of 7,946 lines); branch coverage 80.2% |
| Line coverage, domain and application layers (NFR-06) | **95.3%** (1,056 of 1,107 lines), target ≥ 70% |
| Coverage gate in CI | The build fails below 70% line coverage of all production code (stricter than NFR-06) |
| Load test NFR-02 (18 Dec 2026): 100 payments/s for 60 s | **Pass.** 6,000 of 6,000 Completed, 0 dropped, 0 HTTP errors, 0 double charges, 0 negative balances |
| Load test NFR-03: ElectroCo down for the whole run | **Pass** (pool 400). AquaCo and TopUpNet 2,000 of 2,000 Completed each (100%, as with all billers up); ElectroCo's 2,001 payments Unknown with the money held. With the default pool of 100: **fail** (pool used up) |
