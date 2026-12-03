using Remind.Data;
using Remind.Delivery;
using Remind.Domain;
using Remind.Messaging;
using Remind.Services;

namespace Remind.Workers;

public sealed class DeliveryWorker : BackgroundService
{
    private readonly DeliveryQueue _queue;
    private readonly IReminderRepository _repository;
    private readonly IReminderSender _sender;
    private readonly IClock _clock;
    private readonly WorkerOptions _options;
    private readonly ILogger<DeliveryWorker> _logger;

    public DeliveryWorker(
        DeliveryQueue queue,
        IReminderRepository repository,
        IReminderSender sender,
        IClock clock,
        WorkerOptions options,
        ILogger<DeliveryWorker> logger)
    {
        _queue = queue;
        _repository = repository;
        _sender = sender;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var consumers = Enumerable.Range(0, Math.Max(1, _options.Consumers))
            .Select(_ => ConsumeAsync(stoppingToken));
        return Task.WhenAll(consumers);
    }

    private async Task ConsumeAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var reminderId in _queue.ReadAllAsync(ct))
            {
                try
                {
                    await HandleAsync(reminderId, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // One bad reminder must not kill this consumer loop.
                    _logger.LogError(ex, "Unexpected error handling reminder {ReminderId}", reminderId);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Host is shutting down.
        }
    }

    public async Task HandleAsync(Guid reminderId, CancellationToken ct)
    {
        var reminder = await _repository.GetAsync(reminderId, ct);
        if (reminder is null || reminder.State != ReminderState.Queued)
        {
            return;
        }

        reminder.Attempts++;
        try
        {
            await _sender.SendAsync(reminder, ct);

            reminder.State = ReminderState.Delivered;
            reminder.DeliveredAtUtc = _clock.UtcNow;
            reminder.LastError = null;
            await _repository.UpdateAsync(reminder, ct);
            _logger.LogInformation("Delivered reminder {ReminderId} via {Channel}", reminder.Id, reminder.Channel);
        }
        catch (TransientDeliveryException ex) when (reminder.Attempts < _options.MaxAttempts)
        {
            reminder.State = ReminderState.Scheduled;
            reminder.DueAtUtc = _clock.UtcNow.AddSeconds(_options.BackoffSeconds * reminder.Attempts);
            reminder.LastError = ex.Message;
            await _repository.UpdateAsync(reminder, ct);
            _logger.LogWarning("Reminder {ReminderId} will be retried (attempt {Attempt})", reminder.Id, reminder.Attempts);
        }
        catch (DeliveryException ex)
        {
            reminder.State = ReminderState.Failed;
            reminder.LastError = ex.Message;
            await _repository.UpdateAsync(reminder, ct);
            _logger.LogError(ex, "Reminder {ReminderId} failed permanently", reminder.Id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            reminder.State = ReminderState.Failed;
            reminder.LastError = ex.Message;
            await _repository.UpdateAsync(reminder, ct);
            _logger.LogError(ex, "Reminder {ReminderId} failed unexpectedly", reminder.Id);
        }
    }
}
