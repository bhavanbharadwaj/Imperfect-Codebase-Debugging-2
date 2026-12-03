using System.Net.Mail;
using Remind.Domain;

namespace Remind.Services;

public sealed class ReminderValidator
{
    public const int MaxTitleLength = 120;
    public const int MaxBodyLength = 2000;
    public const int MaxEmailLength = 254;
    public const int MaxUrlLength = 2048;

    public void ValidateCreate(string? title, string? body, DeliveryChannel channel, string? target, DateTime dueAtUtc, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new RequestValidationException("Title is required.");
        }

        if (title.Length > MaxTitleLength)
        {
            throw new RequestValidationException($"Title must be at most {MaxTitleLength} characters.");
        }

        if (body is { Length: > MaxBodyLength })
        {
            throw new RequestValidationException($"Body must be at most {MaxBodyLength} characters.");
        }

        if (!Enum.IsDefined(channel))
        {
            throw new RequestValidationException("Unknown delivery channel.");
        }

        ValidateTarget(channel, target);
        ValidateDueAt(dueAtUtc, nowUtc);
    }

    public void ValidateDueAt(DateTime dueAtUtc, DateTime nowUtc)
    {
        if (dueAtUtc <= nowUtc)
        {
            throw new RequestValidationException("Due time must be in the future.");
        }
    }

    public void ValidateTarget(DeliveryChannel channel, string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            throw new RequestValidationException("Target is required.");
        }

        var value = target.Trim();

        switch (channel)
        {
            case DeliveryChannel.Email:
                if (value.Length > MaxEmailLength
                    || !MailAddress.TryCreate(value, out var address)
                    || address.Address != value)
                {
                    throw new RequestValidationException("Target must be an email address.");
                }

                break;

            case DeliveryChannel.Webhook:
                if (value.Length > MaxUrlLength
                    || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
                    || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
                {
                    throw new RequestValidationException("Target must be an http(s) URL.");
                }

                break;
        }
    }
}
