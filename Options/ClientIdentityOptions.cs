namespace myFirstDotnetProject.Options;

public class ClientIdentityOptions
{
    public const string SectionName = "ClientIdentity";

    public string CookieName { get; set; } = "sap_hub_client_id";

    public string HeaderName { get; set; } = "X-Client-Id";

    public string LocalStorageKey { get; set; } = "sap_hub_client_id";

    public int CookieExpirationDays { get; set; } = 365;
}
