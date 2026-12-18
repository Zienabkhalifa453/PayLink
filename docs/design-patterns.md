# Design patterns in PayLink

Brief, Phase 2 item 3: for each pattern, the problem, the code before, the AI refactoring prompt and answer,
our critique of the answer, and the final code, plus a table mapping each pattern to the folders in the repository.

**How to read "code before".** The patterns were written by the AI (Claude Code) while the modules were being built,
so most of them have no older version in our history. For each pattern, "before" is the straightforward version
with no pattern, the one the brief's rules lead to if you write them as plain `if`/`switch` code. We wrote it to
compare the two, and we give the commit where the real pattern code first appeared.

**Prompt.** The prompts are the requests we gave Claude Code for each step, rewritten in the structured form from
brief section 5 (role, context, constraints, output). See the [prompt log](prompt-log.md) for the full list.

## Pattern map

| # | Pattern | Problem it solves | Folder / files |
|---|---|---|---|
| 1 | State | Only the legal payment transitions (§2.5) may happen | `src/Modules/PayLink.Modules.Payments/Domain/States/` (`PaymentState` + one class per state), `Domain/Payment.cs` |
| 2 | Strategy (+ Factory, Decorator) | Each biller category has its own fee rule; promotions change it for a time | `src/Modules/PayLink.Modules.Fees/Application/Strategies/` |
| 3 | Chain of Responsibility | Fraud checks run in a fixed order and the first failure decides (D-37) | `src/Modules/PayLink.Modules.Fraud/Domain/Rules/`, `Domain/FraudPolicy.cs` |
| 4 | Adapter | Every biller speaks a different protocol | `src/Modules/PayLink.Modules.BillerIntegration/Adapters/`, `Application/BillerGateway.cs` |
| 5 | Observer (publish/subscribe) + Transactional Outbox | Payments must tell other modules what happened without knowing them | `src/PayLink.Contracts/Payments/PaymentEvents.cs`, `src/PayLink.SharedKernel/Messaging/`, `Payments/Application/OutboxRelay.cs`, `Notifications/Application/PaymentNotificationHandler.cs` |

Also used, not described in detail here: Factory (`FeeStrategyFactory`), Decorator (`PromotionFeeDecorator`),
Facade / module contracts (`PayLink.Contracts`, ADR-002), Repository and Unit of Work (EF Core `DbContext` per module),
Options (`IOptionsSnapshot`, used by US-11.01).

---

## 1. State: the payment life cycle

**Problem.** A payment is always in one of 8 states, and §2.5 allows only some moves between them. For example,
FundsHeld can never go straight to Failed (D-09), and an Unknown payment is never refunded directly (D-13).
If any code can set `Status`, one forgotten check moves money in the wrong state.

**Before (no pattern).**

```csharp
public void Refund(DateTimeOffset now)
{
    if (Status == PaymentStatus.Failed)          // every method repeats a check like this,
        Status = PaymentStatus.Refunded;         // and a new state means editing every method
    else if (Status == PaymentStatus.Unknown)
        throw new InvalidOperationException("..."); // easy to forget in one of them
    else
        throw new InvalidOperationException("...");
}
```

**AI prompt.**
> Role: senior .NET developer. Context: PayLink payment life cycle, brief §2.5 table and decisions D-09 and D-13
> attached. Constraints: illegal transitions must be impossible to write by mistake; a biller's late answer must never
> crash the caller; keep the history of every change. Output: the classes and the tests for every allowed and
> forbidden transition.

**AI answer (summary).** An abstract `PaymentState` with a default that refuses every step, and one class per
state that overrides only the steps it allows. `Payment` hands each step to `PaymentState.Of(Status)`. PayLink's own
illegal steps throw `InvalidPaymentTransitionException`, while biller answers (`Confirm`, `Decline`) return
`TransitionResult.Conflict` instead of throwing. Introduced in the Phase 2 Payments commits (`git log -- src/Modules/PayLink.Modules.Payments/Domain/States`).

**Our critique.**
- Good: "refuse by default" is the right choice. `UnknownState` does not override `Refund`, so D-13 holds without a single line of code.
- Good: separating "our bug" (throw) from "the biller's late answer" (Conflict) matches the hard cases: a duplicate callback must not crash the API.
- Weak: `Payment.MoveTo(...)` is `internal`, so any class in the Payments project can call it and skip the state rules. Making it `private` and giving the states a narrower way in would close that gap.
- Weak: `PaymentState.Of(...)` is a `switch` that has to be edited when a state is added. That is acceptable, because the life cycle is fixed by the brief and rarely changes.
- Unnecessary: none of the states hold data, so the singletons (`Instance`) are fine. The AI's comment explains this, which helps a reader.

**Final code.** `src/Modules/PayLink.Modules.Payments/Domain/States/PaymentState.cs`:

```csharp
internal abstract class PaymentState
{
    public abstract PaymentStatus Status { get; }
    public virtual void HoldFunds(Payment payment, DateTimeOffset now) => throw Refuse("hold funds");
    public virtual void Refund(Payment payment, DateTimeOffset now) => throw Refuse("be refunded");
    public virtual TransitionResult Confirm(Payment payment, string? billerReference, DateTimeOffset now) =>
        TransitionResult.Conflict;
    // ...
}

internal sealed class FundsHeldState : PaymentState      // no FundsHeld -> Failed (D-09)
{
    public override void SendToBiller(Payment payment, DateTimeOffset now) =>
        payment.MoveTo(PaymentStatus.SentToBiller, now, null);
}
```

---

## 2. Strategy (with Factory and Decorator): fees

**Problem.** §2.6 has three fee rules: fixed (electricity and water, 2.50 EGP), percentage with a minimum (mobile, 1.5%, at least
1 EGP), and tiered bands (internet, 2 EGP up to 200 and 4 EGP above). A promotion makes one biller free for a time window. The rules and the promotion are set by
the admin at runtime (US-11.01).

**Before (no pattern).**

```csharp
decimal Fee(BillerCategory category, string billerCode, decimal amount, DateTimeOffset now)
{
    if (promotion != null && billerCode == promotion.BillerCode && now >= promotion.Start && now < promotion.End)
        return 0;
    switch (category)
    {
        case BillerCategory.Electricity:
        case BillerCategory.Water:       return 2.50m;
        case BillerCategory.Mobile:      return Math.Max(amount * 0.015m, 1.00m);
        case BillerCategory.Internet:    return amount <= 200 ? 2m : 4m;
        default: throw new InvalidOperationException();
    }
}   // a new rule or a second promotion means editing this method and retesting all of it
```

**AI prompt.**
> Role: .NET developer. Context: brief §2.6 fee rules and D-04 (rounding, promotion window start inclusive, end
> exclusive). Constraints: a new fee rule must be a new class; the rules come from configuration that the admin can
> change at runtime; a promotion must not change the normal rules. Output: interface, classes, factory, unit tests
> for each rule and for the promotion edges.

**AI answer (summary).** `IFeeStrategy` with `FixedFeeStrategy`, `PercentageFeeStrategy` and `TieredFeeStrategy`.
`FeeStrategyFactory` reads `FeesOptions` and builds the right one. `PromotionFeeDecorator` wraps any strategy and
returns 0 inside the window.

**Our critique.**
- Good: the Decorator keeps promotions out of every fee rule, and it reads the clock on each call, so a promotion starts and ends without a restart.
- Good: the factory checks that the last tier has no upper limit, so every amount gets a fee.
- Weak: the factory still has a `switch` on `FeeRuleType`. The pattern moved the switch into one place, it didn't remove it. A new rule type is a new class *plus* one line in the factory.
- Risky: the factory does not check that tiers are in ascending order. `TieredFeeStrategy` takes the *first* band that fits, so a misordered admin setting would charge the wrong fee without any error. This needs a validation and a test.
- Limit: only one promotion at a time (`options.Promotion` is a single value). That is enough for the brief, but worth knowing.

**Final code.** `src/Modules/PayLink.Modules.Fees/Application/Strategies/`:

```csharp
internal interface IFeeStrategy { decimal Calculate(decimal amount); }

internal sealed class PromotionFeeDecorator(IFeeStrategy inner, PromotionOptions promotion, TimeProvider clock) : IFeeStrategy
{
    public decimal Calculate(decimal amount)
    {
        var now = clock.GetUtcNow();
        return now >= promotion.Start && now < promotion.End ? 0m : inner.Calculate(amount);
    }
}
```

---

## 3. Chain of Responsibility: fraud checks

**Problem.** Before money is held, four checks run in the order of decision D-37: manual block, then velocity
(more than 5 payments within a minute blocks the payer for 10 minutes, D-14), then the single-payment amount range, then the daily limit. The first one
that fails gives the error code. Rules get added over time.

**Before (no pattern).**

```csharp
Result Check(FraudCheckContext c)
{
    if (c.IsBlocked) return Result.Failure("ACCOUNT_BLOCKED");
    if (c.PaymentsLastMinute >= 5) return Result.Failure("VELOCITY_BLOCKED");
    if (c.Amount < min) return Result.Failure("AMOUNT_BELOW_MIN");
    if (c.Amount > max) return Result.Failure("AMOUNT_ABOVE_MAX");
    if (c.TodayTotal + c.Amount > daily) return Result.Failure("DAILY_LIMIT_EXCEEDED");
    return Result.Success();
}   // one growing method; each rule cannot be tested alone
```

**AI prompt.**
> Role: .NET developer. Context: FR-18, FR-19, FR-21 and D-37 (order of checks). Constraints: the order must be
> explicit in one place; the first failure wins; each rule testable alone; a new rule must not change the others.
> Output: the rule classes, the place where the order is defined, and tests for each rule and for the order.

**AI answer (summary).** An abstract `FraudRule` with `Then(next)` and `Evaluate`, which stops at the first
failure. There are four rule classes. `FraudPolicy` builds the chain in D-37 order and is created per request
from `IOptionsSnapshot`, so the limits the admin changes apply on the next payment.

**Our critique.**
- Good: the order is written once, in `FraudPolicy`, with a comment pointing to D-37. Each rule has its own unit tests.
- Good: building the chain per request (scoped) is what makes US-11.01 (change limits at runtime) work.
- Weak: `Then()` silently replaces an existing link if it is called twice on the same rule. That isn't a problem today, because the chain is built in one place.
- Question for the discussion: the order lives in code, not in configuration. We think that is right, because changing the order changes which error the customer sees, so it should go through review and tests.

**Final code.** `src/Modules/PayLink.Modules.Fraud/`:

```csharp
internal abstract class FraudRule
{
    private FraudRule? _next;
    public FraudRule Then(FraudRule next) { _next = next; return next; }
    public Result Evaluate(FraudCheckContext context)
    {
        var result = Check(context);
        return result.IsFailure || _next is null ? result : _next.Evaluate(context);
    }
    protected abstract Result Check(FraudCheckContext context);
}

// FraudPolicy: the order of these links is D-37
_chain = new ManualBlockRule();
_chain.Then(new VelocityRule(options.Velocity))
      .Then(new AmountRangeRule(options.PaymentAmount))
      .Then(new DailyLimitRule(options.DailyLimits));
```

---

## 4. Adapter: billers

**Problem.** ElectroCo has a REST API, AquaCo a SOAP-like XML API, and TopUpNet answers later through a signed
callback. Each one has its own field names, error codes and settlement file format. Payments must not know any
of this, and adding a biller must need "only a new integration and configuration" (hard case #8).

**Before (no pattern).**

```csharp
if (biller == "electroco")      { /* build JSON, POST, read "status" */ }
else if (biller == "aquaco")    { /* build XML, POST, read <Result> */ }
else if (biller == "topupnet")  { /* POST, then wait for a callback */ }
// in the payment code itself: every biller change touches Payments
```

**AI prompt.**
> Role: .NET integration developer. Context: brief §2.4 biller table, hard cases #3 (timeout) and #8 (new
> biller), and the change request (ElectroCo v2). Constraints: Payments sees one interface; timeouts are handled
> once, not per biller; a new biller is a new class plus configuration. Output: interface, three adapters,
> gateway, contract tests against the mock billers.

**AI answer (summary).** An `IBillerAdapter` with inquiry, pay, status query and settlement file methods, one
adapter per biller, and `BillerGateway`, which picks the adapter by biller code and handles timeouts and connection
errors in one place. Callbacks get their own interface, `IBillerCallbackReader`.

**Our critique.**
- Good: proven by the change request. ElectroCo v2 changed 7 files, all inside the ElectroCo adapter, its options and its tests (ADR-005, prompt log P11).
- Good: the gateway builds a dictionary from the adapters, so two adapters with the same code fail at startup instead of at payment time.
- Weak: the interface is fairly wide. Every adapter must implement all four methods, including the settlement file, even for a biller that might not need one (interface segregation). A small split, for example a separate settlement reader, would be cleaner.
- Precise wording for the discussion: a new biller is a new adapter class, its configuration and **one registration line** in `BillerIntegrationModule`. Payments, Fees and the rest do not change.

**Final code.** `src/Modules/PayLink.Modules.BillerIntegration/Adapters/IBillerAdapter.cs`:

```csharp
public interface IBillerAdapter
{
    string BillerCode { get; }
    Task<Result<decimal>> InquireAsync(string accountNumber, CancellationToken cancellationToken);
    Task<BillerAnswer> PayAsync(BillerPayment payment, CancellationToken cancellationToken);
    Task<BillerAnswer> QueryStatusAsync(string reference, CancellationToken cancellationToken);
    Task<Result<SettlementFile>> GetSettlementAsync(DateOnly date, CancellationToken cancellationToken);
}
// registration: services.AddSingleton<IBillerAdapter, ElectroCoAdapter>();
```

---

## 5. Observer (publish/subscribe) with a Transactional Outbox: notifications

**Problem.** After a payment completes or fails, the customer gets an SMS and a push message (FR-22), and
reconciliation and reports need to know too. Payments must not call these modules directly (ADR-002), and an
event must not be lost if the process stops right after the payment is saved (hard case #5).

**Before (no pattern).**

```csharp
payment.Complete(...);
await db.SaveChangesAsync();
await smsSender.SendAsync(...);   // Payments now depends on Notifications;
await pushSender.SendAsync(...);  // if the process stops here, the message is lost;
                                  // if SMS is slow, the payment request is slow
```

**AI prompt.**
> Role: software architect. Context: ADR-002 (modules talk through contracts and events) and brief Phase 2 item 4
> (evolve Notifications and Reconciliation to an event-driven style). Constraints: an event must never be lost
> when the process stops after the commit; a duplicate event must not send a second SMS; it must run in our docker
> compose. Output: an ADR comparing options, red tests first, then the code.

**AI answer (summary).** Payments publishes `PaymentCompleted` and `PaymentFailed` (in `PayLink.Contracts`).
The event is stored in `payments_outbox_messages` in the same transaction as the payment, and `OutboxRelay` delivers
it at least once to the handlers. `PaymentNotificationHandler` skips an event it has already handled.
ADR-004 explains why we chose an outbox over a separate broker container (prompt log P10).

**Our critique.**
- Good: saving the event in the same transaction fixes the real risk, a message lost after the commit.
- Good: "at least once" plus idempotent handlers. The handler checks `EventId`, and there is also a unique index on `(EventId, Channel)`, so even two deliveries at the same moment cannot send twice.
- Trade-off to defend: the brief asks for a message broker or event bus, *or an equivalent*. Ours is an in-process event bus with an outbox, not a separate broker. ADR-004 argues it is equivalent for our size. A grader may still prefer a real broker (for example RabbitMQ) in docker compose, so this is our biggest design risk.
- Limit: the relay runs inside the API process. If the API is down, no messages go out until it restarts, but none are lost, because they wait in the outbox.

**Final code.** `src/Modules/PayLink.Modules.Notifications/Application/PaymentNotificationHandler.cs`:

```csharp
internal sealed partial class PaymentNotificationHandler(...)
    : IIntegrationEventHandler<PaymentCompleted>, IIntegrationEventHandler<PaymentFailed>
{
    private async Task NotifyAsync(IIntegrationEvent integrationEvent, ...)
    {
        if (await db.Notifications.AnyAsync(n => n.EventId == integrationEvent.EventId, cancellationToken))
            return;   // the same event twice sends nothing new
        ...
    }
}
```
