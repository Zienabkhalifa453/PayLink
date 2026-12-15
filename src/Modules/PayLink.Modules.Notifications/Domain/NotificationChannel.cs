namespace PayLink.Modules.Notifications.Domain;

/// <summary>How a message reaches the customer (D-15: SMS and push after every final result).</summary>
public enum NotificationChannel
{
    Sms,
    Push,
}

/// <summary>D-38: Pending until sent; Undelivered after the last retry fails.</summary>
public enum NotificationStatus
{
    Pending,
    Delivered,
    Undelivered,
}

/// <summary>notifications.retry.max_retries and notifications.retry.backoff_base_seconds (D-38).</summary>
public sealed record RetryPolicy(int MaxRetries, int BackoffBaseSeconds);

/// <summary>What the customer reads: the push title and the text of both messages.</summary>
public sealed record NotificationMessage(string Title, string Text);
