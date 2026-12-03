namespace Remind.Domain;

public enum DeliveryChannel
{
    Email,
    Webhook
}

public enum ReminderState
{
    Scheduled,
    Queued,
    Delivered,
    Failed,
    Cancelled
}

public sealed class Reminder
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string OwnerId { get; init; }
    public required string Title { get; set; }
    public string? Body { get; set; }
    public DeliveryChannel Channel { get; init; }
    public required string Target { get; init; }
    public DateTime DueAtUtc { get; set; }
    public ReminderState State { get; set; } = ReminderState.Scheduled;
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? DeliveredAtUtc { get; set; }
}
