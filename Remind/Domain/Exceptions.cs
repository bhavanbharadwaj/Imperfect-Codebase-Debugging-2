namespace Remind.Domain;

public sealed class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}

public sealed class RequestValidationException : Exception
{
    public RequestValidationException(string message) : base(message) { }
}

public sealed class MissingIdentityException : Exception
{
    public MissingIdentityException() : base("Missing X-User-Id header") { }
}

public abstract class DeliveryException : Exception
{
    protected DeliveryException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>The provider could not be reached or asked us to try again later.</summary>
public sealed class TransientDeliveryException : DeliveryException
{
    public TransientDeliveryException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>The provider rejected the reminder; retrying will not help.</summary>
public sealed class PermanentDeliveryException : DeliveryException
{
    public PermanentDeliveryException(string message) : base(message) { }
}
