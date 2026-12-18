# ADR-004: Payment events go through a transactional outbox; a message broker can come later

- **Status:** Accepted, 2026-12-15 (Phase 2, step 11)
- **Changes:** how `PaymentCompleted` and `PaymentFailed` leave the Payments module (they used the in-memory queue)

## Context

Modules talk through events (Observer / publish-subscribe): when a payment reaches a final result, Payments
publishes `PaymentCompleted` or `PaymentFailed`, and Notifications sends the SMS and push message (US-8.01).
Until step 11 the event went through an **in-memory queue** (`IEventBus` → `InProcessEventQueue` → background
dispatcher). Publishing happened **after** the payment's transaction committed. Two crashes lost the event:

1. The API stops between the commit and the publish: the payment is Completed, but no event exists anywhere.
2. The API stops while the event waits in the queue: the queue lives only in memory.

In both cases the customer never gets the receipt (US-8.01), and nothing shows that it was lost. A third
problem: a handler that failed was logged and skipped, never tried again.

## Decision

**Transactional outbox in the Payments module**, delivered in-process for now.

- `BillerResultHandler` adds an `OutboxMessage` row (`payments_outbox_messages`) in the **same transaction**
  as the payment's new state. The payment change and its event are saved together, or not at all.
- After the commit it wakes the **relay** (`OutboxSignal`); the relay also polls every
  `Payments:OutboxPollMilliseconds` (1000), so a row left by a crash is found after a restart.
- The relay (`OutboxRelay` / `OutboxSender`) reads unsent rows **oldest first**, hands each event to
  `IIntegrationEventDispatcher`, and marks the row sent **only when every handler has finished**.
  A handler that throws leaves the row unsent; it is tried again in the next round.
- After `Payments:OutboxMaxAttempts` (10) failed attempts a row is **parked**: logged as an error, skipped,
  kept in the table with its last error (in the database only; there is no support screen for it yet).
  One bad row never holds up the rows behind it.
- Rows are claimed with `SELECT … FOR UPDATE SKIP LOCKED` in a `READ COMMITTED` transaction: two API instances
  never send the same row at the same time, and new payments can keep adding rows meanwhile (no gap locks).
- Events are stored as JSON with a version-free type name (`IntegrationEventSerializer`). Reading accepts only
  integration-event types from assemblies already loaded, so a row cannot make the API create arbitrary types.

**Delivery is at least once.** A crash after the handlers ran but before the row was marked sends the event
again. Consumers must ignore an `EventId` they have already handled: Notifications has a unique index on
(event id, channel), so the customer still gets one SMS. This is tested.

`IEventBus` and the in-memory queue stay for events where a loss would not matter; no such event exists today.

## Why not a message broker (RabbitMQ) now

PayLink is a modular monolith: publisher and consumers run in the **same process**, so a broker would add a
container, a client library, connection handling and a second place where messages live, and it would
**still need the outbox**. Publishing to a broker after the commit has the same gap as publishing to the
in-memory queue (crash 1 above). The outbox is the part that removes message loss; the broker only changes
where the messages go after it.

When a module moves to its own process, or the 100 payments/s target (§3.3) needs consumers on other
machines, only the relay's last step changes:

| Today (step 11) | With a broker |
|---|---|
| Relay → `IIntegrationEventDispatcher` → handlers in this process | Relay → publish to a RabbitMQ exchange with publisher confirms → mark the row sent |
| — | A consumer service in each subscriber reads its queue → `IIntegrationEventDispatcher` → ack |
| Handlers retried by the relay | Handlers retried by the queue (redelivery, then a dead-letter queue) |

Modules, events, handlers and the outbox table stay as they are.

## Notifications and Reconciliation: what is event-driven, and what is not

Phase 2 step 11 asks to "move from the in-process event bus to a real message broker, **or at least an outbox
design written up in an ADR**". We chose the second option, on purpose. What runs in `docker compose` today
(services `db`, `mock-billers`, `api`):

| Module | How it is triggered | Why |
|---|---|---|
| **Notifications** | **Event-driven.** It subscribes to `PaymentCompleted` and `PaymentFailed`, delivered from the outbox, at least once. It knows nothing about Payments' tables or classes. | A message belongs to something that *happened* to a payment, so an event is the natural trigger. Its own retries (30/60/120 s, US-8.02) run on its own timer, so a slow SMS provider never slows a payment. |
| **Reconciliation** | **Scheduled batch**, not event-driven: `ReconciliationWorker` checks every `Reconciliation:PollMinutes` (15) for days to reconcile; staff (support, admin) can also start a run (`POST /api/reconciliation/runs`). | Its input is not an event, it is the biller's **settlement file for a whole day**, ready the next morning (`FileDueTime` 06:00, D-13, D-17). Reacting to each `PaymentCompleted` would compare a payment against a file that does not exist yet. A day-by-day job is what the business process is. |

Reconciliation still takes part in the event flow: when it settles an Unknown payment, it reports the result
through `IBillerResultSink` like any biller answer, so Payments saves the new state **and** its outbox event in
one transaction, and Notifications tells the customer. No module calls Notifications directly.

**What we did not do, and why.**

- **No broker container (RabbitMQ) in `docker compose`.** Every publisher and consumer runs in the `api`
  process, so a broker adds a container, a client library and a second store of messages without removing
  any failure. The outbox already gives what a broker would: no lost event after a crash (tested), retries,
  and duplicates ignored by the consumer. A broker *without* the outbox would lose events (crash 1 above).
- **No service split.** Moving Notifications or Reconciliation to their own containers means separate
  deployments, their own databases and network failures between them, for a team of three and one demo machine.
  ADR-001 keeps PayLink a modular monolith until a module needs to scale on its own.

**When we would add the broker:** when a module moves to its own container, or the throughput target needs
consumers on other machines. Then only the relay's last step changes (table above), and Notifications moves
first because it is already only an event consumer. Reconciliation would move as its own scheduled container;
it needs no queue, only access to the billers' files and to the Payments contract.

## Consequences

- **Good:** no lost receipts after a crash; failed handlers are retried; parked rows keep their error;
  safe with several API instances; the broker move is a contained change.
- **Cost:** one more table and background service in Payments; delivery waits for the commit and the relay
  (milliseconds with the signal, at most `OutboxPollMilliseconds` without it).
- **Head-of-line waiting:** the relay sends rows one after another, so a slow handler delays the events behind
  it. Handlers keep this short with their own timeouts (the SMS client gives up after 10 s, then retries on
  its own schedule, US-8.02). A broker with one queue per consumer would remove it.
- Only Payments publishes events today. A module that starts publishing gets its own outbox table and relay
  in its own schema, the same way (modules do not share tables).

## Alternatives considered

- **Keep the in-memory queue:** simplest, but it loses events on every crash (see Context). Rejected.
- **RabbitMQ without an outbox:** still loses the event between the commit and the publish. Rejected.
- **RabbitMQ with the outbox now:** correct, but extra moving parts for no gain while everything runs in one
  process. Postponed; the table above is the plan.
- **Change data capture (reading the MySQL binlog, e.g. Debezium):** no polling, but heavy infrastructure for
  a course project. Rejected.

## How it is verified

- `tests/PayLink.Modules.Payments.Tests/OutboxMessageTests.cs`: the row keeps the event, marks sending,
  counts failures, parks after the last attempt.
- `tests/PayLink.SharedKernel.Tests/IntegrationEventSerializerTests.cs`: an event comes back with the same id;
  unknown types, non-event types and damaged JSON are refused.
- `tests/PayLink.SharedKernel.Tests/IntegrationEventDispatcherTests.cs`: dispatching waits for every handler and
  reports the ones that failed.
- `tests/PayLink.Api.IntegrationTests/Payments/OutboxTests.cs`, against MySQL: a payment's event is saved and
  sent; a row left by a "crash" is sent by the relay; a row sent twice still gives one SMS; a damaged row does
  not hold up the next one.
