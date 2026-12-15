# ADR-005: ElectroCo API v2 is handled inside its adapter, switched by configuration

- **Status:** Accepted, 2026-12-15 (Phase 2, step 12)
- **Requirements:** US-5.05, D-27, NFR-04 (a biller's change stays inside its adapter)

## Context

ElectroCo published API v2. Compared with v1:

| | v1 | v2 |
|---|---|---|
| Path | `/electroco/api/v1` | `/electroco/api/v2` |
| Amounts | pounds, decimal (`350.00`) | whole piasters, integer (`35000`), fields `amountDuePiasters` and `amountPiasters` |
| Security | none | every request signed: `X-ElectroCo-Timestamp` (unix seconds) and `X-ElectroCo-Signature: sha256=<hex HMAC-SHA256>` of `{timestamp}.{METHOD}.{path and query}.{body}`, with a key ElectroCo issues |
| Bad signature | n/a | `401 {"code":"INVALID_SIGNATURE"}`; ElectroCo records nothing |

Both versions run side by side for a while, and PayLink must be able to go back to v1 if v2 misbehaves.

## Decision

- One setting, `billers.electroco.api_version` (`Billers:ElectroCo:ApiVersion`, `v1` or `v2`), picks the version.
  The adapter reads it on **every call** (`IOptionsMonitor`), so the switch needs no code change and no other
  setting. Start-up refuses any other value, and refuses `v2` without a signing key of at least 16 characters.
- `ElectroCoAdapter` does all of v2: the path, pounds ↔ piasters at the edge (a fraction of a piaster is
  refused, never rounded away), and the signature. The rest of PayLink still works in pounds and never knows the version.
- The signing key (`Billers:ElectroCo:SigningKey`) is empty in `appsettings.json`. It comes from an environment
  secret (`ELECTROCO_SIGNING_KEY` in docker compose). Only `appsettings.Development.json` has a local value.
- A rejected signature:
  - on a **payment** is a refusal, because ElectroCo checks the signature before it looks at the payment. It is
    mapped like any biller error code (`INVALID_SIGNATURE` → `BILLER_SIGNATURE_REJECTED`), so the payment goes
    Failed → Refunded, and it is **logged as an error** with the payment reference.
  - on a **bill inquiry** gives no Quote (`BILLER_UNAVAILABLE`, D-35).
  - on a **status inquiry** is "no answer": PayLink asks again later.
  - on a **settlement file** counts as "no file yet": the run waits (D-17).

## Change report (US-5.05 AC3)

The step 12 **green** commit (the one that made the v2 tests pass) changes only these files:

| File | What changed |
|---|---|
| `src/Modules/PayLink.Modules.BillerIntegration/Adapters/ElectroCoAdapter.cs` | v2 path, piasters, signing, 401 handling |
| `src/Modules/PayLink.Modules.BillerIntegration/BillersOptions.cs` | `ElectroCoOptions`: `ApiVersion`, `V2BasePath`, `SigningKey` |
| `src/Modules/PayLink.Modules.BillerIntegration/BillerIntegrationModule.cs` | start-up checks of the ElectroCo settings |
| `src/PayLink.Api/appsettings.json`, `appsettings.Development.json` | the new keys and the `INVALID_SIGNATURE` mapping |
| `docker-compose.yml`, `.env.example` | `ELECTROCO_API_VERSION`, `ELECTROCO_SIGNING_KEY` |

Payments, Accounts, Fees, Fraud, Notifications, Reconciliation, the contracts and the database are untouched:
no migration and no other module's file. To see it in the history:

```bash
git log --stat --grep "step 12 green"
```

The step 12 **red** commit holds the tests and the test tools: ElectroCo v2 in the mock billers
(`mocks/PayLink.MockBillers/ElectroCoV2Api.cs`), settings changed while the API runs, and captured logs.

## Consequences

- Switching back is the same one setting (AC4). Payments made on v2 stay valid: ElectroCo keeps one record
  per reference, whichever version took it.
- While `v1` is on, the signing key is not needed; ElectroCo will retire v1, and then `v1` code can be deleted
  from the adapter, again without touching anything else.
- The key is shared with ElectroCo. Changing it means changing the environment secret at the same time as
  ElectroCo does. A wrong key fails payments safely (refunded), but every ElectroCo payment fails until it is fixed.
  The error log line says to check `Billers:ElectroCo:SigningKey`.

## Alternatives considered

- **A second adapter (`ElectroCoV2Adapter`)** chosen by configuration. Rejected: both would register the same
  biller code, so the switch would move into the module's registration code. Most of the logic (scenarios, answers,
  error mapping) is the same in both versions.
- **Converting piasters in Payments or Reconciliation.** Rejected: that is the change leaking out of the adapter,
  which is what NFR-04 forbids.

## How it is verified

`tests/PayLink.Api.IntegrationTests/Billers/ElectroCoV2Tests.cs`, against the mock ElectroCo v2:

1. v2: ElectroCo receives 35000 piasters in a signed request; the payment is Completed; Sara sees 350.00 (AC1).
2. Wrong key: the payment goes Failed → Refunded, ElectroCo has no record, and an error is logged (AC2).
3. Wrong key: a bill inquiry gives no Quote.
4. Back to v1: the payment completes, and ElectroCo receives 350.00 on v1 (AC4).
5. v2 status inquiry finds a payment whose answer was lost (meter ending 913).
6. v2 settlement file in piasters is read in pounds; meter 917's 1.00 difference is still found.
7. Wrong key: the settlement file is not read; the run waits.
