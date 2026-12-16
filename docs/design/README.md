# Design diagrams (Phase 1)

These files come from the Phase 1 design pack, branch `MennaShawkat-Design_Pack` (uploaded 2026-11-25).
They are copied here unchanged, with their original names. Each `.mmd` file is the Mermaid source; the `.pdf`
with the same name is the rendered diagram.

| Diagram | Files | What it shows |
|---|---|---|
| Use case | [Use Case.mmd](Use%20Case.mmd) | The actors (customer, agent, admin, support, billers, notification provider, scheduler) and the 30 use cases inside PayLink, each tagged with its FR number. |
| Domain classes | [Domin Class.mmd](Domin%20Class.mmd), [Domin Class.pdf](Domin%20Class.pdf) | The classes of each module (Accounts and Wallet, Biller Catalog, Payment Processing, Biller Integration, Fees and Commissions, Notifications, Fraud Checks, Reconciliation, cross-cutting audit and configuration) with the patterns: payment State, fee Strategy and promotion Decorator, fraud Chain of Responsibility, biller adapters with a factory, notification observers. |
| Domain classes: change log | [Domin Class_ Error Correction.pdf](Domin%20Class_%20Error%20Correction.pdf) | The corrections made to the class-diagram prompt before the final version, for example exact multiplicities, the Decorator link, one current state per payment, optional settlement matching, explicit types and ledger-entry ownership. |
| Entity relationship | [ER Diagram.mmd](ER%20Diagram.mmd), [ER Diagram.pdf](ER%20Diagram.pdf) | The tables and keys: users, customers, agents, wallets, ledger entries, holds, billers, services, input fields, payments, idempotency records, attempts, callbacks, fees, commissions, notifications, settlement files and records, reconciliation reports, audit logs, configuration values. |
| Payment states | [State_Diagram.mmd](State_Diagram.mmd), [State_Diagram.pdf](State_Diagram.pdf) | The payment life cycle: Initiated, FundsHeld, SentToBiller, Completed, Failed, Unknown, Rejected, Refunded, and what moves a payment between them (Unknown is re-queried after 1, 5 and 15 minutes, then waits for reconciliation). |
| Sequence: pay a bill | [Sequence Diagram_pay a bill.mmd](Sequence%20Diagram_pay%20a%20bill.mmd), [Sequence Diagram_pay a bill.pdf](Sequence%20Diagram_pay%20a%20bill.pdf) | Sara pays a 350.00 EGP ElectroCo bill: inquiry, fee (2.50), idempotency check, fraud checks, hold, call to the biller, and the three outcomes (confirmed, refused, no answer within 10 s). |
| Sequence: refund a failed payment | [Sequence Diagram refund a failed.mmd](Sequence%20Diagram%20refund%20a%20failed.mmd), [Sequence Diagram refund a failed.pdf](Sequence%20Diagram%20refund%20a%20failed.pdf) | A biller refusal or a reconciliation result moves the payment to Failed, the hold is released (two ledger entries), the payment becomes Refunded, and the customer gets an SMS and a push; a second trigger refunds nothing. |

## Where the code differs from these diagrams

The diagrams are the Phase 1 design. The Phase 2 code follows them in most places; these are the known differences:

- **No email.** The class diagram has an `EmailNotifier`; the code sends SMS and push only (`NotificationChannel`: `Sms`, `Push`).
- **No NetCo.** The class diagram has a `NetCoAdapter`; NetCo is out of scope (requirements D-29). The adapters are ElectroCo, AquaCo and TopUpNet.
- **Tables per module.** The ER diagram is one set of tables. In the code each module owns its tables, with a prefix
  per module (`accounts_`, `payments_`, ...) and its own migrations (ADR-001, ADR-003). Fees and fee strategies
  come from configuration, not from tables.
- **No message on a rejection.** The pay-a-bill sequence sends an SMS and push when a fraud check rejects a payment.
  The code returns the reason to the caller and sends messages only after Completed or Failed (US-8.01).
