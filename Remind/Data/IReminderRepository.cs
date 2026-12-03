using Remind.Domain;

namespace Remind.Data;

public interface IReminderRepository
{
    Task AddAsync(Reminder reminder, CancellationToken ct);
    Task<Reminder?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Reminder>> ListByOwnerAsync(string ownerId, CancellationToken ct);
    Task<IReadOnlyList<Reminder>> FindDueAsync(DateTime utcNow, int limit, CancellationToken ct);
    Task<bool> TryTransitionAsync(Guid id, ReminderState from, ReminderState to, CancellationToken ct);
    Task UpdateAsync(Reminder reminder, CancellationToken ct);
}
