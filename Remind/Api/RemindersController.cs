using Microsoft.AspNetCore.Mvc;
using Remind.Domain;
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

    [HttpPost]
    public async Task<ActionResult<ReminderDto>> Create(
        [FromHeader(Name = UserHeader)] string? userId, CreateReminderDto dto, CancellationToken ct)
    {
        var created = await _service.CreateAsync(Require(userId), dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReminderDto>>> List(
        [FromHeader(Name = UserHeader)] string? userId, CancellationToken ct)
    {
        return Ok(await _service.ListAsync(Require(userId), ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ReminderDto>> Get(
        [FromHeader(Name = UserHeader)] string? userId, Guid id, CancellationToken ct)
    {
        return Ok(await _service.GetAsync(Require(userId), id, ct));
    }

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult<ReminderDto>> Cancel(
        [FromHeader(Name = UserHeader)] string? userId, Guid id, CancellationToken ct)
    {
        return Ok(await _service.CancelAsync(Require(userId), id, ct));
    }

    [HttpPost("{id:guid}/snooze")]
    public async Task<ActionResult<ReminderDto>> Snooze(
        [FromHeader(Name = UserHeader)] string? userId, Guid id, SnoozeDto dto, CancellationToken ct)
    {
        return Ok(await _service.SnoozeAsync(Require(userId), id, dto.UntilUtc, ct));
    }

    private static string Require(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new MissingIdentityException();
        }

        return userId.Trim();
    }
}
