using Remind.Delivery;
using Remind.Domain;
using Remind.Services;

namespace Remind.Tests;

public sealed class FakeClock : IClock
{
    public FakeClock(DateTime utcNow) => UtcNow = utcNow;

    public DateTime UtcNow { get; set; }
}

public sealed class RecordingSender : IReminderSender
{
    private readonly object _gate = new();
    private readonly List<Guid> _sent = new();

    public Func<Reminder, Exception?>? FailWith { get; set; }

    public IReadOnlyList<Guid> Sent
    {
        get
        {
            lock (_gate)
            {
                return _sent.ToList();
            }
        }
    }

    public Task SendAsync(Reminder reminder, CancellationToken ct)
    {
        var failure = FailWith?.Invoke(reminder);
        if (failure is not null)
        {
            return Task.FromException(failure);
        }

        lock (_gate)
        {
            _sent.Add(reminder.Id);
        }

        return Task.CompletedTask;
    }
}

public sealed class StubHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

    public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(_respond(request));
}
