# PayLink web console

A React app for trying the PayLink API by hand. It is a test and demo tool, not part of the graded backend.

Stack: React 19, TypeScript, Vite, Tailwind CSS 4, React Router, TanStack Query.

## Run it

1. Start the backend: the API on `http://localhost:5080` (Visual Studio, `dotnet run --project src/PayLink.Api`, or `docker compose up`) and the mock billers (`docker compose up -d mock-billers`).
2. Start the console:

   ```bash
   npm install   # once
   npm run dev   # http://localhost:5173
   ```

The Vite server forwards `/api`, `/health` and `/swagger` to the API, so the API needs no CORS settings.
To use another API address, create `web/.env.local` with `PAYLINK_API=http://localhost:55080`.

Other commands: `npm run typecheck`, `npm run build` (output in `dist/`), `npm run preview`.

## Accounts

| Role | How to get one |
| --- | --- |
| Customer | Register on the login page. |
| Admin | `01000000001` / `Admin#2026` (Development seed, quick-fill button on the login page). |
| Support | `01000000002` / `Support#2026` (Development seed). |
| Agent | An admin opens one under **New agent**. |

## Screens

| Role | Screens |
| --- | --- |
| Customer | Dashboard, Pay a bill (biller, details, quote, result with live status), Payments, Wallet (card top-up, ledger) |
| Agent | Dashboard, Cash top-up for a customer, Wallet (float) |
| Support | Customers (find, block, unblock, adjust), Payments by id, Biller catalog (read-only), Audit trail |
| Admin | Everything support has, plus verify customers, edit the catalog and open agent accounts |
| Everyone | Test scenarios, System status |

## Trying the hard cases

**Test scenarios** lists the numbers the mock billers react to. Each row has a **Try it** button that opens the payment form already filled:

- ElectroCo meter ending `912`: no answer within 10 s, so "being processed"; the late answer completes it (hard case #2).
- Endings `913`, `914` and `915`: Unknown, then the re-query settles it, or it stays Unknown.
- Ending `999`: refused, money returned.
- AquaCo `201` / `299`, and TopUpNet `0099` / `0098` / `0097` / `0096`: refusals, duplicate callbacks, conflicting callbacks, no callback.

Other checks:

- **Idempotency:** the result screen has **Send the same request again**. It sends the same Idempotency-Key, and the API must return the same payment.
- **Race lab:** sends 2–6 payments at the same moment, for hard case #4 and the velocity limit. The 6th sets a 10-minute VELOCITY block that staff see on the customer's card under **Customers**.
- **SMS and push (US-8.01/8.02):** each payment's page lists its messages, with attempts and the next retry. Register with a phone ending `0991` (SMS provider down: Undelivered after 4 attempts, hard case #5), `0992` (the first SMS fails, the retry works) or `0993` (push down).
- **Reconciliation (US-10.01, staff):** pay ElectroCo meters ending `915` (silent: Unknown), `916` (refused but billed, hard case #7), `917` (different amount in the file) or `918` (missing from the file), then open **Reconciliation** and run ElectroCo for today. A biller with no file waits until 06:00 UTC the next day, then shows FILE_MISSING. The mocks serve a file for every past day, so that case is shown by the integration tests, with a test biller that sends no files.
- **ElectroCo API v2 (US-5.05):** set `Billers:ElectroCo:ApiVersion` to `v2` (in `appsettings.Development.json` when the API runs from Visual Studio: the API reads it on each call, so no restart is needed; or `ELECTROCO_API_VERSION=v2` in `.env`, then `docker compose up -d api`). Payments look the same to the customer; ElectroCo now gets piasters in signed requests. Change `Billers:ElectroCo:SigningKey` to any other value of 16 or more characters: the next ElectroCo payment is refunded with BILLER_SIGNATURE_REJECTED, and the API logs an error. Set `v1` to switch back. See [ADR-005](../docs/adr/ADR-005-electroco-api-v2.md).

After pulling these changes, rebuild the mocks (`docker compose up -d --build mock-billers`) and restart the API, so the new tables and mock endpoints exist.

## Limits

The API has no "list my payments" endpoint yet. The Payments list is built from the ledger's payment ids plus the payments made in this browser (kept in `localStorage`).
