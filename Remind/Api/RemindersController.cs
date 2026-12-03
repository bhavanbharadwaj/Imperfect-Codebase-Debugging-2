using Microsoft.AspNetCore.Mvc;
using Remind.Services;

namespace Remind.Api;

public sealed record SnoozeDto(DateTime UntilUtc);

[ApiController]
[Route("api/reminders")]
public sealed class RemindersController : ControllerBase
{
    public const string UserHeader = "X-User-Id";

    private readonly ReminderService _service;

    public RemindersController(ReminderService service)
    {
        _service = service;
    }

    private string CallerId()
    {
        var id = Request.Headers[UserHeader].ToString().Trim();
        if (id.Length == 0)
        {
            throw new UnauthorizedAccessException("Missing X-User-Id header.");
        }

        return id;
    }

    [HttpPost]
    public async Task<ActionResult<ReminderDto>> Create(CreateReminderDto dto, CancellationToken ct)
    {
        var created = await _service.CreateAsync(CallerId(), dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReminderDto>>> List([FromQuery] string? owner, CancellationToken ct)
    {
        var caller = CallerId();
        var reminders = await _service.ListAsync(owner ?? caller, ct);
        return Ok(reminders);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ReminderDto>> Get(Guid id, CancellationToken ct)
    {
        return Ok(await _service.GetAsync(CallerId(), id, ct));
    }

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult<ReminderDto>> Cancel(Guid id, CancellationToken ct)
    {
        return Ok(await _service.CancelAsync(CallerId(), id, ct));
    }

    [HttpPost("{id:guid}/snooze")]
    public async Task<ActionResult<ReminderDto>> Snooze(Guid id, SnoozeDto dto, CancellationToken ct)
    {
        return Ok(await _service.SnoozeAsync(CallerId(), id, dto.UntilUtc, ct));
    }
}
