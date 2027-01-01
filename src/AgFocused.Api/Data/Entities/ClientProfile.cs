namespace AgFocused.Api.Data.Entities;

public sealed class ClientProfile
{
    public string ClientName { get; set; } = string.Empty;
    public string ServicesJson { get; set; } = "[]";
    public string CustomDomainsJson { get; set; } = "[]";
    public bool YoutubeNoFeed { get; set; }
}
