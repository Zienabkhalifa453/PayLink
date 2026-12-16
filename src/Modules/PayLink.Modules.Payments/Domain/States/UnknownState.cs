namespace PayLink.Modules.Payments.Domain.States;

/// <summary>
/// The biller did not answer in time, so nobody knows whether it has the money. The hold stays.
/// Only a late confirmation or refusal (re-query, callback, settlement file) moves it on.
/// It is never refunded directly (§2.5, D-13): <see cref="PaymentState.Refund"/> is not overridden here.
/// </summary>
internal sealed class UnknownState : AwaitingBillerState
{
    public static readonly UnknownState Instance = new();

    private UnknownState()
    {
    }

    public override PaymentStatus Status => PaymentStatus.Unknown;
}
