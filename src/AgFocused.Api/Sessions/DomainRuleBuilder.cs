using System.Globalization;

namespace AgFocused.Api.Sessions;

public static class DomainRuleBuilder
{
    public static string Build(string clientName, string domain)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        if (clientName.Any(char.IsControl))
        {
            throw new ArgumentException("Client names cannot contain control characters.", nameof(clientName));
        }

        var normalizedDomain = NormalizeDomain(domain);
        var escapedClientName = clientName
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("'", "\\'", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("|", "\\|", StringComparison.Ordinal);
        return $"||{normalizedDomain}^$client='{escapedClientName}'";
    }

    private static string NormalizeDomain(string domain)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);
        var host = domain.Trim();
        if (host.EndsWith(".", StringComparison.Ordinal))
        {
            host = host[..^1];
        }

        string asciiHost;
        try
        {
            asciiHost = new IdnMapping().GetAscii(host);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException("Custom domain is not a valid DNS name.", nameof(domain), exception);
        }

        if (Uri.CheckHostName(asciiHost) != UriHostNameType.Dns
            || asciiHost.Length > 253
            || asciiHost.Split('.').Any(label =>
                label.Length is 0 or > 63
                || label[0] == '-'
                || label[^1] == '-'))
        {
            throw new ArgumentException("Custom domain is not a valid DNS name.", nameof(domain));
        }

        return asciiHost.ToLowerInvariant();
    }
}
