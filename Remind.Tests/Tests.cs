using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Remind.Data;
using Remind.Delivery;
using Remind.Domain;
using Remind.Messaging;
using Remind.Services;
using Remind.Workers;
using Xunit;

namespace Remind.Tests;

public sealed class ReminderServiceTests
{
    private static readonly DateTime Start = new(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);

    private readonly FakeClock _clock = new(Start);
    private readonly InMemoryReminderRepository _repository = new();
    private readonly ReminderService _service;

    public ReminderServiceTests()
    {
        _service = new ReminderService(_repository, _clock, new ReminderValidator());
    }

    private static CreateReminderDto Dto(DateTime due, string title = "Renew licence",
        DeliveryChannel channel = DeliveryChannel.Email, string target = "ana@example.com") =>
        new(title, "details", channel, target, due);

    [Fact]
    public async Task Create_returns_scheduled_reminder()
    {
        var created = await _service.CreateAsync("ana", Dto(Start.AddHours(1)), default);

        Assert.Equal(ReminderState.Scheduled, created.State);
        Assert.Equal(Start.AddHours(1), created.DueAtUtc);
    }

    [Fact]
    public async Task Create_rejects_blank_title()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            _service.CreateAsync("ana", Dto(Start.AddHours(1), title: " "), default));
    }

    [Fact]
    public async Task Create_rejects_past_due_time()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            _service.CreateAsync("ana", Dto(Start.AddMinutes(-1)), default));
    }

    [Fact]
    public async Task Create_rejects_non_http_webhook_target()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            _service.CreateAsync("ana", Dto(Start.AddHours(1), channel: DeliveryChannel.Webhook, target: "ftp://files.example.com/x"), default));
    }

    [Fact]
    public async Task Create_accepts_https_webhook_target()
    {
        var created = await _service.CreateAsync("ana",
            Dto(Start.AddHours(1), channel: DeliveryChannel.Webhook, target: "https://hooks.example.com/abc"), default);

        Assert.Equal(DeliveryChannel.Webhook, created.Channel);
    }

    [Fact]
    public async Task List_returns_only_callers_reminders_in_due_order()
    {
        await _service.CreateAsync("ana", Dto(Start.AddHours(3), "later"), default);
        await _service.CreateAsync("ana", Dto(Start.AddHours(1), "sooner"), default);
        await _service.CreateAsync("ben", Dto(Start.AddHours(2), "not mine"), default);

        var list = await _service.ListAsync("ana", default);

        Assert.Equal(new[] { "sooner", "later" }, list.Select(r => r.Title));
    }

    [Fact]
    public async Task Get_of_another_users_reminder_is_not_found()
    {
        var created = await _service.CreateAsync("ana", Dto(Start.AddHours(1)), default);

        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetAsync("ben", created.Id, default));
    }

    [Fact]
    public async Task Cancel_moves_scheduled_reminder_to_cancelled()
    {
        var created = await _service.CreateAsync("ana", Dto(Start.AddHours(1)), default);

        var cancelled = await _service.CancelAsync("ana", created.Id, default);

        Assert.Equal(ReminderState.Cancelled, cancelled.State);
    }

    [Fact]
    public async Task Snooze_moves_due_time()
    {
        var created = await _service.CreateAsync("ana", Dto(Start.AddHours(1)), default);

        var snoozed = await _service.SnoozeAsync("ana", created.Id, Start.AddHours(5), default);

        Assert.Equal(Start.AddHours(5), snoozed.DueAtUtc);
    }

    [Fact]
    public async Task Snooze_of_unknown_reminder_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.SnoozeAsync("ana", Guid.NewGuid(), Start.AddHours(5), default));
    }

    [Fact]
    public async Task Snooze_of_another_users_reminder_is_not_found()
    {
        var created = await _service.CreateAsync("ana", Dto(Start.AddHours(1)), default);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.SnoozeAsync("ben", created.Id, Start.AddHours(5), default));
    }

    [Fact]
    public async Task Create_rejects_email_without_domain()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            _service.CreateAsync("ana", Dto(Start.AddHours(1), target: "ana@"), default));
    }

    [Fact]
    public async Task FindDue_applies_limit_after_filtering()
    {
        for (var i = 0; i < 2; i++)
        {
            await _repository.AddAsync(new Reminder
            {
                OwnerId = "ana", Title = "old", Channel = DeliveryChannel.Email, Target = "ana@example.com",
                DueAtUtc = Start.AddDays(-10 + i), State = ReminderState.Delivered, CreatedAtUtc = Start.AddDays(-11)
            }, default);
        }

        await _repository.AddAsync(new Reminder
        {
            OwnerId = "ana", Title = "due", Channel = DeliveryChannel.Email, Target = "ana@example.com",
            DueAtUtc = Start.AddMinutes(-1), CreatedAtUtc = Start.AddDays(-1)
        }, default);

        var due = await _repository.FindDueAsync(Start, 2, default);

        Assert.Single(due);
    }
}

public sealed class WorkerTests
{
    private static readonly DateTime Start = new(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc);

    private readonly FakeClock _clock = new(Start);
    private readonly InMemoryReminderRepository _repository = new();
    private readonly DeliveryQueue _queue = new();
    private readonly RecordingSender _sender = new();
    private readonly WorkerOptions _options = new() { Consumers = 1, MaxAttempts = 3, BackoffSeconds = 30 };

    private async Task<Reminder> SeedAsync(DateTime due, ReminderState state = ReminderState.Scheduled, string title = "t")
    {
        var reminder = new Reminder
        {
            OwnerId = "ana", Title = title, Channel = DeliveryChannel.Email, Target = "ana@example.com",
            DueAtUtc = due, State = state, CreatedAtUtc = Start.AddDays(-1)
        };
        await _repository.AddAsync(reminder, default);
        return reminder;
    }

    private DueScanner Scanner() =>
        new(_repository, _queue, _clock, _options, NullLogger<DueScanner>.Instance);

    private DeliveryWorker Worker() =>
        new(_queue, _repository, _sender, _clock, _options, NullLogger<DeliveryWorker>.Instance);

    [Fact]
    public async Task Scanner_queues_due_reminders_once()
    {
        var reminder = await SeedAsync(Start.AddMinutes(-1));

        var first = await Scanner().ScanOnceAsync(default);
        var second = await Scanner().ScanOnceAsync(default);

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal(ReminderState.Queued, reminder.State);
        Assert.Equal(1, _queue.Count);
    }

    [Fact]
    public async Task Scanner_ignores_future_reminders()
    {
        await SeedAsync(Start.AddMinutes(10));

        Assert.Equal(0, await Scanner().ScanOnceAsync(default));
    }

    [Fact]
    public async Task Queued_reminder_is_delivered()
    {
        var reminder = await SeedAsync(Start.AddMinutes(-1), ReminderState.Queued);

        await Worker().HandleAsync(reminder.Id, default);

        Assert.Equal(ReminderState.Delivered, reminder.State);
        Assert.Equal(new[] { reminder.Id }, _sender.Sent);
    }

    [Fact]
    public async Task Transient_failure_is_rescheduled_with_backoff()
    {
        var reminder = await SeedAsync(Start.AddMinutes(-1), ReminderState.Queued);
        _sender.FailWith = _ => new TransientDeliveryException("busy");

        await Worker().HandleAsync(reminder.Id, default);

        Assert.Equal(ReminderState.Scheduled, reminder.State);
        Assert.Equal(Start.AddSeconds(30), reminder.DueAtUtc);
    }

    [Fact]
    public async Task Permanent_failure_marks_reminder_failed()
    {
        var reminder = await SeedAsync(Start.AddMinutes(-1), ReminderState.Queued);
        _sender.FailWith = _ => new PermanentDeliveryException("rejected");

        await Worker().HandleAsync(reminder.Id, default);

        Assert.Equal(ReminderState.Failed, reminder.State);
        Assert.Equal("rejected", reminder.LastError);
    }

    [Fact]
    public async Task Unexpected_sender_error_marks_reminder_failed()
    {
        var reminder = await SeedAsync(Start.AddMinutes(-1), ReminderState.Queued);
        _sender.FailWith = _ => new InvalidOperationException("boom");

        await Worker().HandleAsync(reminder.Id, default);

        Assert.Equal(ReminderState.Failed, reminder.State);
        Assert.Equal("boom", reminder.LastError);
    }

    [Fact]
    public async Task Worker_delivers_queued_reminders_end_to_end()
    {
        var reminder = await SeedAsync(Start.AddMinutes(-1));
        await Scanner().ScanOnceAsync(default);
        var worker = Worker();

        await worker.StartAsync(default);
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (reminder.State != ReminderState.Delivered && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.Equal(ReminderState.Delivered, reminder.State);
    }
}

public sealed class WebhookSenderTests
{
    private static Reminder Hook() => new()
    {
        OwnerId = "ana", Title = "t", Channel = DeliveryChannel.Webhook,
        Target = "https://hooks.example.com/abc", CreatedAtUtc = DateTime.UtcNow
    };

    private static WebhookSender Sender(HttpStatusCode status) =>
        new(NullLogger<WebhookSender>.Instance, new StubHandler(_ => new HttpResponseMessage(status)));

    [Fact]
    public async Task Success_response_completes()
    {
        await Sender(HttpStatusCode.OK).SendAsync(Hook(), default);
    }

    [Fact]
    public async Task Too_many_requests_is_transient()
    {
        await Assert.ThrowsAsync<TransientDeliveryException>(() => Sender(HttpStatusCode.TooManyRequests).SendAsync(Hook(), default));
    }

    [Fact]
    public async Task Server_error_is_transient()
    {
        await Assert.ThrowsAsync<TransientDeliveryException>(() => Sender(HttpStatusCode.BadGateway).SendAsync(Hook(), default));
    }

    [Fact]
    public async Task Client_error_is_permanent()
    {
        await Assert.ThrowsAsync<PermanentDeliveryException>(() => Sender(HttpStatusCode.BadRequest).SendAsync(Hook(), default));
    }
}
