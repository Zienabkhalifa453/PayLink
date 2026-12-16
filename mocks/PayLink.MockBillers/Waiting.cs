namespace PayLink.MockBillers;

internal static class Waiting
{
    /// <summary>Waits, but stops quietly when the caller hangs up (PayLink gave up waiting).</summary>
    public static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken requestAborted)
    {
        try
        {
            await Task.Delay(delay, requestAborted);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
