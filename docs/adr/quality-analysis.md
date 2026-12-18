# Quality analysis: performance, availability and modifiability

Brief, Phase 2 item 4: a one-page analysis of performance, availability and modifiability for our architecture
choice. That choice is a modular monolith ([ADR-001](ADR-001-modular-monolith.md)) whose modules talk through
contracts and events ([ADR-002](ADR-002-module-contracts.md)), with a transactional outbox
([ADR-004](ADR-004-transactional-outbox.md)). Targets come from brief §3.3 and our NFRs in
[requirements.md](../requirements.md).

| Quality | Target (our NFR) | What in the design helps | What limits it | Evidence today |
|---|---|---|---|---|
| **Performance** | NFR-02: ≥ 100 payments/s for 60 s against the mock billers, 0 double charges | One process, so module calls are in-memory method calls, not network hops. Notifications run after the payment's transaction (outbox), so a slow SMS provider never slows a payment. Indexed lookups on payment reference, customer + date and biller reference. | One MySQL database for all modules. Each payment locks its payer row and wallet row (`SELECT … FOR UPDATE`), so payments by the *same* customer run one at a time (on purpose, for correctness). A live biller can take up to 10 s, and the payment waits for it. | **Not measured yet.** The mock billers are ready for a load test, but no run is recorded. To do before the `final` tag: run it and add the numbers here. |
| **Availability** | NFR-03: one biller's outage does not stop payments to the others | Each biller is behind its own adapter with a 10 s timeout. A timeout makes the payment *Unknown* with the money still held, not a crash, and other billers keep working. Unknown payments are re-queried after 1, 5 and 15 min, and stalled ones are recovered after 120 s. Docker restarts the containers (`restart: unless-stopped`). `/health/live` and `/health/ready` let the deploy roll back a bad version automatically. | Everything runs in **one API process and one database**, so if either is down the whole system is down (a single point of failure). There's no second instance yet. Events wait in the outbox while the API is down: they are delayed, not lost. | Hard-case tests #2 (ElectroCo answers after 12 s → Unknown) and #5 (SMS provider down → payment still completes) pass in CI. The rollback was rehearsed locally, not on a real runner. The NFR-03 load test with one biller down has not been run. |
| **Modifiability** | NFR-04: adding a biller, or ElectroCo v2, changes only Biller Integration + configuration | 9 modules, each with its own tables and a small contract in `PayLink.Contracts`. Architecture tests fail if one module references another. Patterns put each expected change in one place: a new biller is a new adapter, a new fee rule a new strategy, a new fraud check a new link in the chain, a new listener a new event handler. | One codebase and one deployment, so every change, even a small one, redeploys everything. A change to a shared contract touches both sides. | ElectroCo v2 changed 7 files, all in its adapter, its options and its tests (ADR-005). Hard-case test #8 (new biller) and 5 architecture tests pass in CI. |

**Trade-off summary.** We chose a modular monolith because it gives the best performance and the simplest
operations for a team of three, and the module boundaries keep it modifiable. What we accept in return is
availability: one process and one database are a single point of failure. If PayLink had real traffic, the next
step would be a second API instance behind a load balancer and a database replica. Both are possible because the
modules already share nothing but contracts and events.
