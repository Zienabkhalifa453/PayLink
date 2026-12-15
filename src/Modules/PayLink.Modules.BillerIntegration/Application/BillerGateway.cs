using System.Net.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.Modules.BillerIntegration.Adapters;
using PayLink.SharedKernel.Results;

namespace PayLink.Modules.BillerIntegration.Application;

/// <summary>
/// <see cref="IBillerGateway"/>: picks the adapter for a biller and applies the rules that are the same for
/// every biller, so adapters only translate protocols:
/// <list type="bullet">
/// <item>the live timeout, billers.timeout.live_seconds (§2.6);</item>
/// <item>a refused connection means the biller never got the payment (D-09); any other failure is "no answer";</item>
/// <item>after the timeout, a late answer is still delivered (D-32).</item>
/// </list>
/// One biller being slow or down only affects its own calls (NFR-03).
/// </summary>
internal sealed partial class BillerGateway : IBillerGateway
{
    private static readonly Error _unavailable = Error.Unavailable("BILLER_UNAVAILABLE", "The biller did not answer. Please try again later.");

    private readonly Dictionary<string, IBillerAdapter> _adapters;
    private readonly IOptionsMonitor<BillersOptions> _options;
    private readonly ILogger<BillerGateway> _logger;

    public BillerGateway(IEnumerable<IBillerAdapter> adapters, IOptionsMonitor<BillersOptions> options, ILogger<BillerGateway> logger)
    {
        _adapters = adapters.ToDictionary(a => a.BillerCode, StringComparer.OrdinalIgnoreCase);
        _options = options;
        _logger = logger;
    }

    private TimeSpan LiveTimeout => TimeSpan.FromSeconds(_options.CurrentValue.LiveTimeoutSeconds);

    public bool HasIntegration(string billerCode) => _adapters.ContainsKey(billerCode);

    public async Task<Result<decimal>> InquireAsync(string billerCode, string accountNumber, CancellationToken cancellationToken = default)
    {
        if (!_adapters.TryGetValue(billerCode, out var adapter))
        {
            return Missing(billerCode);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(LiveTimeout);
        try
        {
            return await adapter.InquireAsync(accountNumber, timeout.Token);
        }
        catch (Exception ex) when (IsNoAnswer(ex, cancellationToken))
        {
            LogNoAnswer(_logger, billerCode, "bill inquiry", ex.GetType().Name);
            return _unavailable; // D-35: no Quote without the biller's answer.
        }
    }

    public async Task<BillerAnswer> SendPaymentAsync(
        BillerPayment payment, Func<BillerAnswer, Task> onLateAnswer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(onLateAnswer);
        if (!_adapters.TryGetValue(payment.BillerCode, out var adapter))
        {
            return BillerAnswer.Refused("BILLER_INTEGRATION_MISSING", Missing(payment.BillerCode).Message);
        }

        // Not tied to the caller's token: the call must outlive the HTTP request that started it,
        // so that a late answer can still arrive after the customer has been told "Unknown".
        var listening = new CancellationTokenSource(LiveTimeout + TimeSpan.FromSeconds(_options.CurrentValue.LateAnswerWaitSeconds));
        var call = PayAsync(adapter, payment, listening.Token);

        if (await Task.WhenAny(call, Task.Delay(LiveTimeout, CancellationToken.None)) == call)
        {
            listening.Dispose();
            return await call;
        }

        LogNoAnswer(_logger, payment.BillerCode, $"payment {payment.Reference}", "live timeout");
        _ = DeliverLateAnswerAsync(call, payment, onLateAnswer, listening);
        return BillerAnswer.NoAnswer;
    }

    public async Task<BillerAnswer> QueryStatusAsync(string billerCode, string reference, CancellationToken cancellationToken = default)
    {
        if (!_adapters.TryGetValue(billerCode, out var adapter))
        {
            return BillerAnswer.NoAnswer;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(LiveTimeout);
        try
        {
            return await adapter.QueryStatusAsync(reference, timeout.Token);
        }
        catch (Exception ex) when (IsNoAnswer(ex, cancellationToken))
        {
            // Not even a refused connection proves anything here: the payment itself may have reached the biller.
            LogNoAnswer(_logger, billerCode, $"status inquiry {reference}", ex.GetType().Name);
            return BillerAnswer.NoAnswer;
        }
    }

    public async Task<Result<SettlementFile>> GetSettlementAsync(string billerCode, DateOnly date, CancellationToken cancellationToken = default)
    {
        if (!_adapters.TryGetValue(billerCode, out var adapter))
        {
            return Missing(billerCode);
        }

        // A file can be long: its own, longer timeout instead of the live one.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.CurrentValue.SettlementTimeoutSeconds));
        try
        {
            return await adapter.GetSettlementAsync(date, timeout.Token);
        }
        catch (Exception ex) when (IsNoAnswer(ex, cancellationToken) || ex is System.Text.Json.JsonException)
        {
            LogNoAnswer(_logger, billerCode, $"settlement file {BillerErrors.Day(date)}", ex.GetType().Name);
            return _unavailable;
        }
    }

    private async Task<BillerAnswer> PayAsync(IBillerAdapter adapter, BillerPayment payment, CancellationToken cancellationToken)
    {
        try
        {
            return await adapter.PayAsync(payment, cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            // The request never left PayLink, so the biller definitely did not take it (D-09: "Biller refuses").
            LogNoAnswer(_logger, payment.BillerCode, $"payment {payment.Reference}", "connection refused");
            return BillerAnswer.Refused("BILLER_UNREACHABLE", "The biller could not be reached. Your money was returned.");
        }
        catch (Exception ex) when (IsNoAnswer(ex, CancellationToken.None))
        {
            return BillerAnswer.NoAnswer;
        }
    }

    private async Task DeliverLateAnswerAsync(
        Task<BillerAnswer> call, BillerPayment payment, Func<BillerAnswer, Task> onLateAnswer, CancellationTokenSource listening)
    {
        try
        {
            var answer = await call;
            if (answer.Kind != BillerAnswerKind.NoAnswer)
            {
                LogLateAnswer(_logger, payment.BillerCode, payment.Reference, answer.Kind);
                await onLateAnswer(answer);
            }
        }
#pragma warning disable CA1031 // A background continuation must log, not crash the process.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogLateAnswerFailed(_logger, ex, payment.Reference);
        }
        finally
        {
            listening.Dispose();
        }
    }

    private static bool IsNoAnswer(Exception ex, CancellationToken callerToken) =>
        ex is HttpRequestException or TimeoutException
        || (ex is OperationCanceledException && !callerToken.IsCancellationRequested);

    private static Error Missing(string billerCode) =>
        new("BILLER_INTEGRATION_MISSING", $"PayLink has no integration for biller '{billerCode}'.");

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Biller} gave no answer to {Operation} ({Cause}).")]
    private static partial void LogNoAnswer(ILogger logger, string biller, string operation, string cause);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Biller} answered payment {Reference} after the timeout: {Answer} (D-32).")]
    private static partial void LogLateAnswer(ILogger logger, string biller, string reference, BillerAnswerKind answer);

    [LoggerMessage(Level = LogLevel.Error, Message = "The late answer for payment {Reference} could not be applied.")]
    private static partial void LogLateAnswerFailed(ILogger logger, Exception exception, string reference);
}
