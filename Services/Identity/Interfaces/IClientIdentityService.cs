namespace myFirstDotnetProject.Services.Identity.Interfaces;

public interface IClientIdentityService
{
    string? GetCurrentClientId();

    string GetOrCreateClientId();

    bool IsValidClientId(string? clientId);
}
