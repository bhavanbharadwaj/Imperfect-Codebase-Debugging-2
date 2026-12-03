using System.Net.Http.Json;
using Remind.Domain;

namespace Remind.Delivery;

public sealed class WebhookSender
{
    private readonly HttpMessageHandler? _handler;
    private readonly ILogger<WebhookSender> _logger;

    public WebhookSender(ILogger<WebhookSender> logger, HttpMessageHandler? handler = null)
    {
        _logger = logger;
        _handler = handler;
    }

    public async Task SendAsync(Reminder reminder, CancellationToken ct)
    {
        using var client = _handler is null ? new HttpClient() : new HttpClient(_handler, disposeHandler: false);
        using var content = JsonContent.Create(new { id = reminder.Id, title = reminder.Title, body = reminder.Body });

        try
        {
            using var response = await client.PostAsync(reminder.Target, content);
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            var status = (int)response.StatusCode;
            var responseBody = await response.Content.ReadAsStringAsync();
            if (status >= 500)
            {
                throw new TransientDeliveryException($"Webhook returned {status}");
            }

            throw new PermanentDeliveryException($"Webhook returned {status}: {responseBody}");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("Webhook delivery to {Url} failed: {Error}", reminder.Target, ex.Message);
            throw new TransientDeliveryException("Webhook endpoint unreachable", ex);
        }
    }
}
