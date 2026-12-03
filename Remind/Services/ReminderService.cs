using Remind.Data;
using Remind.Domain;

namespace Remind.Services;

public sealed record CreateReminderDto(
    string? Title,
    string? Body,
    DeliveryChannel Channel,
    string? Target,
    DateTime DueAtUtc);

public sealed record ReminderDto(
    Guid Id,
    string Title,
    string? Body,
    DeliveryChannel Channel,
    string Target,
    DateTime DueAtUtc,
    ReminderState State,
    int Attempts,
    string? LastError,
    DateTime? DeliveredAtUtc)
{
    public static ReminderDto From(Reminder r) =>
        new(r.Id, r.Title, r.Body, r.Channel, r.Target, r.DueAtUtc, r.State, r.Attempts, r.LastError, r.DeliveredAtUtc);
}

public sealed class ReminderService
{
    private readonly IReminderRepository _repository;
    private readonly IClock _clock;
    private readonly ReminderValidator _validator;

    public ReminderService(IReminderRepository repository, IClock clock, ReminderValidator validator)
    {
        _repository = repository;
        _clock = clock;
        _validator = validator;
    }

    public async Task<ReminderDto> CreateAsync(string ownerId, CreateReminderDto dto, CancellationToken ct)
    {
        var dueAt = dto.DueAtUtc.ToUniversalTime();
        _validator.ValidateCreate(dto.Title, dto.Body, dto.Channel, dto.Target, dueAt, _clock.UtcNow);

        var reminder = new Reminder
        {
            OwnerId = ownerId,
            Title = dto.Title!.Trim(),
            Body = dto.Body,
            Channel = dto.Channel,
            Target = dto.Target!.Trim(),
            DueAtUtc = dueAt,
            CreatedAtUtc = _clock.UtcNow
        };

        await _repository.AddAsync(reminder, ct);
        return ReminderDto.From(reminder);
    }

    public async Task<IReadOnlyList<ReminderDto>> ListAsync(string ownerId, CancellationToken ct)
    {
        var reminders = await _repository.ListByOwnerAsync(ownerId, ct);
        return reminders.Select(ReminderDto.From).ToList();
    }

    public async Task<ReminderDto> GetAsync(string ownerId, Guid id, CancellationToken ct)
    {
        var reminder = await _repository.GetAsync(id, ct);
        if (reminder is null || reminder.OwnerId != ownerId)
        {
            throw new NotFoundException($"Reminder {id} was not found.");
        }

        return ReminderDto.From(reminder);
    }

    public async Task<ReminderDto> CancelAsync(string ownerId, Guid id, CancellationToken ct)
    {
        var reminder = await _repository.GetAsync(id, ct);
        if (reminder is null || reminder.OwnerId != ownerId)
        {
            throw new NotFoundException($"Reminder {id} was not found.");
        }

        if (!await _repository.TryTransitionAsync(id, ReminderState.Scheduled, ReminderState.Cancelled, ct))
        {
            throw new RequestValidationException($"A reminder in state {reminder.State} cannot be cancelled.");
        }

        var cancelled = await _repository.GetAsync(id, ct);
        return ReminderDto.From(cancelled ?? reminder);
    }

    public async Task<ReminderDto> SnoozeAsync(string ownerId, Guid id, DateTime untilUtc, CancellationToken ct)
    {
        var reminder = await _repository.GetAsync(id, ct);
        if (reminder is null || reminder.OwnerId != ownerId)
        {
            throw new NotFoundException($"Reminder {id} was not found.");
        }

        if (reminder.State != ReminderState.Scheduled)
        {
            throw new RequestValidationException($"A reminder in state {reminder.State} cannot be snoozed.");
        }

        var newDue = untilUtc.ToUniversalTime();
        _validator.ValidateDueAt(newDue, _clock.UtcNow);

        reminder.DueAtUtc = newDue;
        await _repository.UpdateAsync(reminder, ct);
        return ReminderDto.From(reminder);
    }
}
