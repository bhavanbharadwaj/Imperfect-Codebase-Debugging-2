using Remind.Domain;

namespace Remind.Data;

public sealed class InMemoryReminderRepository : IReminderRepository
{
    private readonly Dictionary<Guid, Reminder> _items = new();
    private readonly object _gate = new();

    public Task AddAsync(Reminder reminder, CancellationToken ct)
    {
        lock (_gate)
        {
            _items[reminder.Id] = reminder;
        }

        return Task.CompletedTask;
    }

    public Task<Reminder?> GetAsync(Guid id, CancellationToken ct)
    {
        lock (_gate)
        {
            return Task.FromResult(_items.GetValueOrDefault(id));
        }
    }

    public Task<IReadOnlyList<Reminder>> ListByOwnerAsync(string ownerId, CancellationToken ct)
    {
        lock (_gate)
        {
            IReadOnlyList<Reminder> result = _items.Values
                .Where(r => r.OwnerId == ownerId)
                .OrderBy(r => r.DueAtUtc)
                .ToList();
            return Task.FromResult(result);
        }
    }

    public Task<IReadOnlyList<Reminder>> FindDueAsync(DateTime utcNow, int limit, CancellationToken ct)
    {
        lock (_gate)
        {
            IReadOnlyList<Reminder> result = _items.Values
                .Where(r => r.State == ReminderState.Scheduled && r.DueAtUtc <= utcNow)
                .OrderBy(r => r.DueAtUtc)
                .Take(limit)
                .ToList();
            return Task.FromResult(result);
        }
    }

    public Task<bool> TryTransitionAsync(Guid id, ReminderState from, ReminderState to, CancellationToken ct)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(id, out var reminder) || reminder.State != from)
            {
                return Task.FromResult(false);
            }

            reminder.State = to;
            return Task.FromResult(true);
        }
    }

    public Task UpdateAsync(Reminder reminder, CancellationToken ct)
    {
        lock (_gate)
        {
            _items[reminder.Id] = reminder;
        }

        return Task.CompletedTask;
    }
}
