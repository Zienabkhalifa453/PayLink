using System.Net.Http.Json;
using PayLink.Modules.Notifications.Application;
using PayLink.Modules.Notifications.Domain;

namespace PayLink.Modules.Notifications.Infrastructure;

/// <summary>
/// The SMS and push provider over HTTP: POST sms/v1/messages {to, text} and POST push/v1/messages
/// {to, title, body}. Any 2xx means accepted; anything else, or no answer, is a failed attempt.
/// </summary>
internal sealed class HttpNotificationProvider(IHttpClientFactory httpClients) : INotificationProvider
{
    public const string ClientName = "notifications";

    public async Task SendAsync(Notification notification, CancellationToken cancellationToken)
    {
        var client = httpClients.CreateClient(ClientName);
        try
        {
            using var response = notification.Channel == NotificationChannel.Sms
                ? await client.PostAsJsonAsync("sms/v1/messages", new { to = notification.Recipient, text = notification.Text }, cancellationToken)
                : await client.PostAsJsonAsync(
                    "push/v1/messages", new { to = notification.Recipient, title = notification.Title, body = notification.Text }, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new NotificationProviderException(
                    $"{notification.Channel} provider answered {(int)response.StatusCode} {response.ReasonPhrase}");
            }
        }
        catch (HttpRequestException ex)
        {
            throw new NotificationProviderException($"{notification.Channel} provider unreachable: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new NotificationProviderException($"{notification.Channel} provider did not answer in time", ex);
        }
    }
}
