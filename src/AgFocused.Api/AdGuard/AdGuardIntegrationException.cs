using System.Net;

namespace AgFocused.Api.AdGuard;

public sealed class AdGuardIntegrationException : Exception
{
    public AdGuardIntegrationException(
        string message,
        HttpStatusCode? statusCode = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
    }

    public HttpStatusCode? StatusCode { get; }
}
