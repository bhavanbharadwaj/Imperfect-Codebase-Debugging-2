# remind — service walkthrough

`remind` schedules reminders and delivers them by email or by calling a customer's
webhook. Users create a reminder with a title, a delivery target and a due time. A
background scanner finds reminders that are due and puts them on an in-process
queue; delivery workers take them off the queue and send them. Transient delivery
failures are retried with a backoff; permanent failures are recorded.

This is the walkthrough your interviewer would give you. Read it, run it, then
start exploring.

## API (controller based)

| Method | Route | Purpose |
| --- | --- | --- |
| POST | `/api/reminders` | Create a reminder |
| GET | `/api/reminders` | List the caller's reminders |
| GET | `/api/reminders/{id}` | Fetch one |
| DELETE | `/api/reminders/{id}` | Cancel (only while still scheduled) |
| POST | `/api/reminders/{id}/snooze` | Push the due time later |
| GET | `/health` | Liveness |

Callers identify themselves with the `X-User-Id` header (stand-in for real auth).

```json
{ "title": "Renew licence", "body": "Bring passport", "channel": "Webhook",
  "target": "https://hooks.example.com/abc", "dueAtUtc": "2030-01-01T09:00:00Z" }
```

`channel` is `Email` or `Webhook`. For `Email` the target is an address; for
`Webhook` it is the URL that receives a JSON `POST`.

## How it is put together

```
Remind/
  Api/            controller, error-handling middleware
  Services/       ReminderService, ReminderValidator, clock
  Data/           repository interface + in-memory implementation
  Messaging/      DeliveryQueue (bounded System.Threading.Channels channel)
  Workers/        DueScanner (finds due reminders), DeliveryWorker (N consumers)
  Delivery/       CompositeSender -> EmailSender (simulated) / WebhookSender (HTTP)
  Domain/         Reminder entity, state enum, exceptions
Remind.Tests/     xUnit tests
```

Lifecycle: `Scheduled -> Queued -> Delivered | Failed`, or `Scheduled -> Cancelled`.
A retry puts the reminder back to `Scheduled` with a later due time.

## Run

```bash
dotnet build
dotnet test Remind.Tests
dotnet run --project Remind        # http://localhost:5082
```

```bash
curl -X POST localhost:5082/api/reminders \
  -H "X-User-Id: ana" -H "Content-Type: application/json" \
  -d '{"title":"Renew licence","channel":"Email","target":"ana@example.com","dueAtUtc":"2030-01-01T09:00:00Z"}'
```

Settings: `Remind/appsettings.json` (`Workers:*`, `Senders:*`). The repository is in
memory for this exercise; assume production uses a database with the same interface.

## Product notes

- Customers register webhooks to receive their reminders in their own systems.
- Delivery volume is expected to grow; the service runs continuously.
- Operators rely on logs and on shutdown being clean during deployments.

All 18 tests pass when you start. That does not mean the service is correct.
