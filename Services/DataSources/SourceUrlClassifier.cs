using System.Text;
using myFirstDotnetProject.Models.Enums;

namespace myFirstDotnetProject.Services.DataSources;

public static class SourceUrlClassifier
{
    private static readonly string[] TrackingQueryPrefixes =
    [
        "utm_",
        "fbclid",
        "gclid",
        "mc_cid",
        "mc_eid",
        "ref",
        "source"
    ];

    private static readonly string[] TechNewsHosts =
    [
        "techcrunch.com",
        "zdnet.com",
        "infoq.com",
        "theverge.com",
        "infoworld.com",
        "computerworld.com",
        "ciodive.com",
        "diginomica.com",
        "erp.today",
        "sapinsider.org",
        "techtarget.com",
        "reuters.com",
        "bloomberg.com",
        "ithome.com.tw",
        "technews.tw",
        "bnext.com.tw",
        "news.google.com"
    ];

    private static readonly string[] TechForumHosts =
    [
        "stackoverflow.com",
        "stackexchange.com",
        "reddit.com",
        "github.com",
        "quora.com",
        "dev.to"
    ];

    public static DataSourceType Classify(string? url, DataSourceType fallback = DataSourceType.Other)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return fallback;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal))
        {
            host = host[4..];
        }

        if (host == "youtube.com" || host.EndsWith(".youtube.com", StringComparison.Ordinal) || host == "youtu.be")
        {
            return DataSourceType.YouTube;
        }

        if (host == "help.sap.com" ||
            host == "developers.sap.com" ||
            host == "learning.sap.com" ||
            host == "api.sap.com" ||
            host == "discovery-center.cloud.sap" ||
            host == "me.sap.com")
        {
            return DataSourceType.SapOfficialDocs;
        }

        if (host == "community.sap.com" ||
            host == "blogs.sap.com" ||
            host == "answers.sap.com")
        {
            return DataSourceType.SapCommunity;
        }

        if (host == "sap.com" || host == "news.sap.com" || host.EndsWith(".sap.com", StringComparison.Ordinal))
        {
            return DataSourceType.SapOfficialWebsite;
        }

        if (TechForumHosts.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal)))
        {
            return DataSourceType.TechForum;
        }

        if (TechNewsHosts.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal)))
        {
            return DataSourceType.TechNews;
        }

        return fallback;
    }

    public static string NormalizeUrlForDeduplication(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return url.Trim().ToLowerInvariant();
        }

        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal))
        {
            host = host[4..];
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (string.IsNullOrEmpty(path))
        {
            path = "/";
        }

        var cleanedQuery = CleanQueryString(uri.Query);
        var builder = new StringBuilder();
        builder.Append(uri.Scheme.ToLowerInvariant());
        builder.Append("://");
        builder.Append(host);
        if (!uri.IsDefaultPort)
        {
            builder.Append(':').Append(uri.Port);
        }

        builder.Append(path);
        if (!string.IsNullOrEmpty(cleanedQuery))
        {
            builder.Append('?').Append(cleanedQuery);
        }

        return builder.ToString();
    }

    public static bool TryValidateHttpUrl(string? url, out string validUrl)
    {
        validUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        if (Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            validUrl = uri.ToString();
            return true;
        }

        return false;
    }

    private static string CleanQueryString(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return string.Empty;
        }

        var trimmed = query.TrimStart('?');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return string.Empty;
        }

        var keptPairs = new List<string>();
        foreach (var part in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eqIdx = part.IndexOf('=');
            var key = (eqIdx >= 0 ? part[..eqIdx] : part).ToLowerInvariant();
            if (TrackingQueryPrefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            keptPairs.Add(part);
        }

        keptPairs.Sort(StringComparer.Ordinal);
        return string.Join("&", keptPairs);
    }
}
