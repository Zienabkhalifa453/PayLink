using PayLink.Modules.Notifications.Domain;

namespace PayLink.Modules.Notifications.Application;

/// <summary>The "Notifications" section of appsettings.json (D-38, FR-24).</summary>
public sealed class NotificationsOptions
{
    public const string SectionName = "Notifications";

    /// <summary>notifications.retry.max_retries: retries after the first attempt.</summary>
    public int MaxRetries { get; set; } = 3;

    /// <summary>notifications.retry.backoff_base_seconds: the wait before retry 1; it doubles for each retry after that.</summary>
    public int BackoffBaseSeconds { get; set; } = 30;

    /// <summary>How often the retry worker looks for due messages; 0 turns it off (the tests run rounds themselves).</summary>
    public int PollSeconds { get; set; } = 5;

    /// <summary>The SMS and push provider. Locally and in CI it is the mock in PayLink.MockBillers.</summary>
    public string ProviderBaseUrl { get; set; } = "http://localhost:5090";

    public RetryPolicy RetryPolicy => new(MaxRetries, BackoffBaseSeconds);
}
