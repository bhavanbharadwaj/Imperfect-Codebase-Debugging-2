using Remind.Domain;

namespace Remind.Delivery;

public interface IReminderSender
{
    Task SendAsync(Reminder reminder, CancellationToken ct);
}

public sealed class SenderOptions
{
    public int EmailDelayMilliseconds { get; set; } = 20;
    public double EmailFailureRate { get; set; }
}

public sealed class CompositeSender : IReminderSender
{
    private readonly EmailSender _email;
    private readonly WebhookSender _webhook;

    public CompositeSender(EmailSender email, WebhookSender webhook)
    {
        _email = email;
        _webhook = webhook;
    }

    public Task SendAsync(Reminder reminder, CancellationToken ct) => reminder.Channel switch
    {
        DeliveryChannel.Email => _email.SendAsync(reminder, ct),
        DeliveryChannel.Webhook => _webhook.SendAsync(reminder, ct),
        _ => throw new PermanentDeliveryException($"Unsupported channel {reminder.Channel}")
    };
}

/// <summary>Stand-in for an SMTP provider.</summary>
public sealed class EmailSender
{
    private readonly SenderOptions _options;
    private readonly ILogger<EmailSender> _logger;

    public EmailSender(SenderOptions options, ILogger<EmailSender> logger)
    {
        _options = options;
        _logger = logger;
    }

    public async Task SendAsync(Reminder reminder, CancellationToken ct)
    {
        await Task.Delay(_options.EmailDelayMilliseconds, ct);

        if (_options.EmailFailureRate > 0 && Random.Shared.NextDouble() < _options.EmailFailureRate)
        {
            throw new TransientDeliveryException("Mail server busy");
        }

        _logger.LogDebug("Email accepted for reminder {ReminderId}", reminder.Id);
    }
}
