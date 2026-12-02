using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using myFirstDotnetProject.Options;
using myFirstDotnetProject.Services.Identity.Interfaces;

namespace myFirstDotnetProject.Services.Identity;

public sealed partial class ClientIdentityService : IClientIdentityService
{
    private const int MinClientIdLength = 32;
    private const int MaxClientIdLength = 128;
    private const string HttpContextCacheKey = "__SapHub_ResolvedClientId";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ClientIdentityOptions _options;

    public ClientIdentityService(
        IHttpContextAccessor httpContextAccessor,
        IOptions<ClientIdentityOptions> options)
    {
        _httpContextAccessor = httpContextAccessor;
        _options = options.Value;
    }

    public string? GetCurrentClientId()
    {
        var context = _httpContextAccessor.HttpContext;
        if (context is null)
        {
            return null;
        }

        if (context.Items.TryGetValue(HttpContextCacheKey, out var cached) &&
            cached is string cachedId &&
            IsValidClientId(cachedId))
        {
            return cachedId;
        }

        // 1. 優先讀取 X-Client-Id Header（供 AJAX / fetch 明確傳遞）
        if (context.Request.Headers.TryGetValue(_options.HeaderName, out var headerValues))
        {
            var headerId = headerValues.FirstOrDefault()?.Trim();
            if (IsValidClientId(headerId))
            {
                context.Items[HttpContextCacheKey] = headerId!;
                return headerId;
            }
        }

        // 2. 讀取同源 Cookie（由前端 localStorage 自動同步或伺服器核發）
        if (context.Request.Cookies.TryGetValue(_options.CookieName, out var cookieValue))
        {
            var cookieId = cookieValue?.Trim();
            if (IsValidClientId(cookieId))
            {
                context.Items[HttpContextCacheKey] = cookieId!;
                return cookieId;
            }
        }

        // 3. 若為表單 POST，嘗試讀取隱藏欄位備援
        if (context.Request.HasFormContentType &&
            context.Request.Form.TryGetValue("clientId", out var formValues))
        {
            var formId = formValues.FirstOrDefault()?.Trim();
            if (IsValidClientId(formId))
            {
                context.Items[HttpContextCacheKey] = formId!;
                return formId;
            }
        }

        return null;
    }

    public string GetOrCreateClientId()
    {
        var existing = GetCurrentClientId();
        var context = _httpContextAccessor.HttpContext;

        if (existing is not null)
        {
            // 若來自 Header / Form 而尚未寫入 Cookie，主動補寫 Cookie 供後續頁面導覽使用
            if (context is not null &&
                (!context.Request.Cookies.TryGetValue(_options.CookieName, out var cookieVal) ||
                 !string.Equals(cookieVal, existing, StringComparison.Ordinal)))
            {
                AppendClientIdCookie(context, existing);
            }

            return existing;
        }

        // 產生 256-bit（64 字元十六進位）密碼學隨機識別碼（符合 NFR07）
        var generated = RandomNumberGenerator.GetHexString(64, lowercase: true);
        if (context is not null)
        {
            context.Items[HttpContextCacheKey] = generated;
            AppendClientIdCookie(context, generated);
        }

        return generated;
    }

    public bool IsValidClientId(string? clientId)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return false;
        }

        var trimmed = clientId.Trim();
        return trimmed.Length is >= MinClientIdLength and <= MaxClientIdLength &&
               ValidClientIdRegex().IsMatch(trimmed);
    }

    private void AppendClientIdCookie(HttpContext context, string clientId)
    {
        var expirationDays = Math.Clamp(_options.CookieExpirationDays, 1, 3650);
        context.Response.Cookies.Append(_options.CookieName, clientId, new CookieOptions
        {
            Path = "/",
            SameSite = SameSiteMode.Lax,
            Secure = context.Request.IsHttps,
            HttpOnly = false, // 允許前端腳本與 localStorage 進行雙軌同步（FR26 / AC12）
            IsEssential = true,
            Expires = DateTimeOffset.UtcNow.AddDays(expirationDays)
        });
    }

    [GeneratedRegex("^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidClientIdRegex();
}
