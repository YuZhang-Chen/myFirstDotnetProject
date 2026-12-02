using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Identity;
using Xunit;

namespace myFirstDotnetProject.Tests;

public class ClientIdentityServiceTests
{
    private const string ValidIdA = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string ValidIdB = "fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    private static ClientIdentityService CreateService(HttpContext? httpContext)
    {
        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var options = Microsoft.Extensions.Options.Options.Create(new ClientIdentityOptions());
        return new ClientIdentityService(accessor, options);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("too-short-12345", false)]
    [InlineData("invalid!chars@inside#id_0123456789abcdef", false)]
    [InlineData(ValidIdA, true)]
    [InlineData("abcDEF_0123456789-xyzXYZ_0123456789", true)]
    public void IsValidClientId_ShouldEnforceEntropyLengthAndCharset(string? candidate, bool expected)
    {
        var service = CreateService(new DefaultHttpContext());
        Assert.Equal(expected, service.IsValidClientId(candidate));
    }

    [Fact]
    public void GetCurrentClientId_ShouldPreferHeaderOverCookie()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Client-Id"] = ValidIdA;
        context.Request.Headers.Cookie = $"sap_hub_client_id={ValidIdB}";

        var service = CreateService(context);
        var resolved = service.GetCurrentClientId();

        Assert.Equal(ValidIdA, resolved);
    }

    [Fact]
    public void GetCurrentClientId_WhenCookieIsValidAndHeaderMissing_ShouldReturnCookieValue()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"sap_hub_client_id={ValidIdB}";

        var service = CreateService(context);
        var resolved = service.GetCurrentClientId();

        Assert.Equal(ValidIdB, resolved);
    }

    [Fact]
    public void GetCurrentClientId_WhenMissingOrInvalid_ShouldReturnNull()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Client-Id"] = "weak";

        var service = CreateService(context);
        Assert.Null(service.GetCurrentClientId());
    }

    [Fact]
    public void GetOrCreateClientId_WhenMissing_ShouldGenerate64HexAndSetCookie()
    {
        var context = new DefaultHttpContext();
        var service = CreateService(context);

        var created = service.GetOrCreateClientId();

        Assert.Equal(64, created.Length);
        Assert.True(service.IsValidClientId(created));
        Assert.Equal(created, service.GetCurrentClientId());
        var setCookieHeader = context.Response.Headers.SetCookie.ToString();
        Assert.Contains("sap_hub_client_id=" + created, setCookieHeader);
    }
}
