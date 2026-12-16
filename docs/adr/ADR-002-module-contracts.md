# ADR-002: Modules talk only through contracts and integration events

- **Status:** Accepted, 2026-11-25 (Phase 1); written down 2026-12-16
- **Note:** the rule was set in the Phase 1 skeleton (commit `03afb05`: `src/Modules/Directory.Build.props` and the
  first architecture tests), but this file was never written. The `PayLink.Contracts` project that holds the
  interfaces was added in Phase 2 (2026-12-14), with the test that keeps it free of module references.
- **Builds on:** ADR-001 (modular monolith)

## Context

In a modular monolith (ADR-001) every module runs in the same process, so nothing at run time stops one module
from creating another module's classes or using its `DbContext`. If that happens, a change inside one module
breaks others, and NFR-04 ("adding a biller, or ElectroCo v2, changes only Biller Integration and configuration")
cannot hold. Payments still needs other modules on every payment: the catalog, fees, fraud checks, the wallet
and the billers.

## Decision

**A module uses another module only through `src/PayLink.Contracts` or an integration event. It never references
another module's project, types or tables.**

- `PayLink.Contracts` holds the public interface of each module, one folder per owning module: interfaces, records
  (DTOs), enums and integration events. It references only the shared kernel, never a module. It has no business
  rules; a few records have small helpers (for example `FeeQuote.Total`, the `BillerAnswer.Confirmed(...)` factories).
- The owning module implements the interface and registers it in its own `AddModule`. The host loads every module
  (`ModuleCatalog`), so the caller gets the implementation through dependency injection without knowing its type.
- Calls in use today (updated 2026-12-16, end of Phase 2):

  | Contract | Implemented by | Used by |
  |---|---|---|
  | `IAccountDirectory` | Accounts | Payments (also finds an agent's customer by phone), Notifications |
  | `IWalletLedger` (hold, release, capture, reverse) | Accounts | Payments |
  | `ILedgerQueries` | Accounts | Payments (support search, daily totals) |
  | `IAuditTrail` | Accounts | Catalog, Configuration, Payments (Reversals) |
  | `INotificationLog` | Notifications | Payments (support search) |
  | `IBillerCatalog` | Catalog | Payments |
  | `IFeeCalculator` | Fees | Payments |
  | `IFraudCheck` | Fraud | Payments |
  | `IBillerGateway` | Biller Integration | Payments, Catalog, Reconciliation |
  | `IBillerResultSink` | Payments | Biller Integration (TopUpNet callbacks), Reconciliation (settlement-file results) |
  | `IPaymentRecords` | Payments | Reconciliation, Accounts (customer history) |

  `IBillerResultSink` goes "backwards" on purpose: Biller Integration hands an answer to Payments without
  knowing Payments, so the two modules never depend on each other.
  Accounts and Payments call each other (history needs payments; payments need the wallet), but only through
  these interfaces, so neither project references the other.
  The Configuration module (US-11.01) changes other modules' settings without any contract: it adds a configuration
  source that overrides their appsettings keys, and they read their options per request (`IOptionsSnapshot`).
- **Integration events** are for "this happened" messages where the publisher does not care who listens.
  Today there are two, both in `Contracts/Payments/PaymentEvents.cs`: `PaymentCompleted` and `PaymentFailed`.
  Payments publishes them; Notifications subscribes (`AddIntegrationEventHandler`) and sends the SMS and push.
- **The event path goes through the transactional outbox (ADR-004).** Payments saves the event in
  `payments_outbox_messages` in the same transaction as the payment's new state; a relay then hands it to
  `IIntegrationEventDispatcher`, which calls the handlers in this process. Handlers must accept the same event
  twice (delivery is at least once). The in-memory `IEventBus` still exists, but no event uses it today.
- Each module's tables are its own (ADR-001). Another module asks through a contract, never with SQL.

## Consequences

- **Good:** a module's internals (domain classes, `DbContext`, adapters) can change freely; only a contract
  change affects other modules, and that change is visible in review because it is in a separate project.
- **Good:** each module's unit-test project references only that module, so its tests build and run without
  any other module.
- **Good:** a module can move to its own process later: its contract becomes an HTTP API, and its events go
  through a broker (ADR-004 shows the plan).
- **Cost:** some extra types: a contract record next to the module's own domain class, and mapping between them.
- **Cost:** the contracts are shared by everyone. Changing a record in `PayLink.Contracts` rebuilds every module
  that uses it.
- **Limit:** the tests check project and assembly references. They do not check SQL text, so a query on another
  module's table prefix would only be caught in review.

## Alternatives considered

- **Modules reference each other's projects directly.** Rejected: any public class becomes part of the module's
  interface, and the dependency graph can grow cycles (Payments ↔ Biller Integration).
- **Each module ships its own small "contracts" project.** Rejected for now: twice as many projects for eight
  modules, for little gain while everything is built and deployed together. Can be done when a module is split out.
- **Only events, no direct calls.** Rejected: a payment needs answers right away (the fee, the fraud result, the
  hold). Asynchronous request/reply would add waiting and failure cases with no benefit inside one process.

## How it is verified

`tests/PayLink.ArchitectureTests/ModuleBoundaryTests.cs` loads the real host's `ModuleCatalog.All` and inspects the
compiled assemblies:

1. `Modules_do_not_reference_each_other`: no module assembly references an assembly whose name starts with
   `PayLink.Modules.`.
2. `Shared_kernel_does_not_reference_any_module`: `PayLink.SharedKernel` references no module.
3. `Contracts_do_not_reference_any_module`: `PayLink.Contracts` references no module.
4. `Every_module_has_its_own_assembly_and_unique_route_name`: one assembly per module, each named
   `PayLink.Modules.*`, and no two modules with the same `Name`.
5. `Catalog_contains_the_six_required_modules`: accounts, catalog, payments, biller-integration, fees and
   notifications are all in the catalog.

`src/Modules/Directory.Build.props` gives every module only the shared kernel and the contracts as project
references, so a module that adds a reference to another module builds, but test 1 fails in CI.

The event path is tested in `tests/PayLink.Api.IntegrationTests/Payments/OutboxTests.cs` (see ADR-004).
