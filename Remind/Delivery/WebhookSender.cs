using System.Net.Http.Json;
using Remind.Domain;

namespace Remind.Delivery;

public sealed class WebhookSender
{
    private const int MaxErrorBodyLength = 200;

    private readonly HttpClient _client;
    private readonly ILogger<WebhookSender> _logger;

    public WebhookSender(ILogger<WebhookSender> logger, HttpMessageHandler? handler = null)
    {
        _logger = logger;

        // One shared client: creating one per send exhausts sockets under load.
        _client = handler is null
            ? new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
            : new HttpClient(handler, disposeHandler: false);
        _client.Timeout = TimeSpan.FromSeconds(10);
    }

    public async Task SendAsync(Reminder reminder, CancellationToken ct)
    {
        using var content = JsonContent.Create(new { id = reminder.Id, title = reminder.Title, body = reminder.Body });

        try
        {
            using var response = await _client.PostAsync(reminder.Target, content, ct);
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            var status = (int)response.StatusCode;
            if (status >= 500 || status == 408 || status == 429)
            {
                throw new TransientDeliveryException($"Webhook returned {status}");
            }

            var responseBody = await response.Content.ReadAsStringAsync(ct);
            throw new PermanentDeliveryException($"Webhook returned {status}: {Truncate(responseBody)}");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("Webhook delivery to {Url} failed: {Error}", reminder.Target, ex.Message);
            throw new TransientDeliveryException("Webhook endpoint unreachable", ex);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Not a shutdown: the HttpClient timeout fired.
            throw new TransientDeliveryException("Webhook timed out");
        }
    }

    private static string Truncate(string value) =>
        value.Length <= MaxErrorBodyLength ? value : value[..MaxErrorBodyLength];
}
