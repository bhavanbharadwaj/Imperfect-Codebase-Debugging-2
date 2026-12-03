using Remind.Data;
using Remind.Messaging;
using Remind.Services;

namespace Remind.Workers;

public sealed class WorkerOptions
{
    public int ScanSeconds { get; set; } = 5;
    public int BatchSize { get; set; } = 100;
    public int Consumers { get; set; } = 2;
    public int MaxAttempts { get; set; } = 3;
    public int BackoffSeconds { get; set; } = 30;
}

public sealed class DueScanner : BackgroundService
{
    private readonly IReminderRepository _repository;
    private readonly DeliveryQueue _queue;
    private readonly IClock _clock;
    private readonly WorkerOptions _options;
    private readonly ILogger<DueScanner> _logger;

    public DueScanner(
        IReminderRepository repository,
        DeliveryQueue queue,
        IClock clock,
        WorkerOptions options,
        ILogger<DueScanner> logger)
    {
        _repository = repository;
        _queue = queue;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.ScanSeconds));
        try
        {
            do
            {
                try
                {
                    var queued = await ScanOnceAsync(stoppingToken);
                    if (queued > 0)
                    {
                        _logger.LogInformation("Queued {Count} due reminders", queued);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Scan failed");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async Task<int> ScanOnceAsync(CancellationToken ct)
    {
        var due = await _repository.FindDueAsync(_clock.UtcNow, _options.BatchSize, ct);
        var queued = 0;

        foreach (var reminder in due)
        {
            if (!await _repository.TryTransitionAsync(reminder.Id, Domain.ReminderState.Scheduled, Domain.ReminderState.Queued, ct))
            {
                continue;
            }

            try
            {
                await _queue.EnqueueAsync(reminder.Id, ct);
            }
            catch
            {
                // Enqueue failed (e.g. shutdown while the channel is full): release the claim so it is not stuck in Queued.
                await _repository.TryTransitionAsync(reminder.Id, Domain.ReminderState.Queued, Domain.ReminderState.Scheduled, CancellationToken.None);
                throw;
            }

            queued++;
        }

        return queued;
    }
}
