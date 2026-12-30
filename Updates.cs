using System;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

sealed class ReleaseInfo
{
    public readonly Version Version;
    public readonly string Summary;

    public ReleaseInfo(Version version, string summary)
    {
        Version = version;
        Summary = summary;
    }
}

static class Updates
{
    public const string Latest = "https://api.github.com/repos/ZY-OpenSource/NodeWatch-SakuraCat/releases/latest";
    public const string Release = "https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v";
    public static readonly Version Current = typeof(Updates).Assembly.GetName().Version;

    public static ReleaseInfo Parse(string data)
    {
        var fields = Json.Read(data);
        if (!fields.TryGetValue("draft", out var draft) || !false.Equals(draft)
            || !fields.TryGetValue("prerelease", out var preview) || !false.Equals(preview)
            || !fields.TryGetValue("tag_name", out var raw) || !(raw is string tag)
            || !Regex.IsMatch(tag, @"\Av[0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9}\z"))
            throw new FormatException();
        fields.TryGetValue("body", out var body);
        return new ReleaseInfo(new Version(tag.Substring(1)), Brief(body as string));
    }

    // Keep the dialog independent of download instructions and other release sections.
    public static string Brief(string body)
    {
        var match = Regex.Match(body ?? "", @"(?m)^[ \t]*本次更新[：:][ \t]*([^\r\n]+)");
        string line = Regex.Replace(match.Groups[1].Value, @"\s+", " ").Trim();
        if (line.Length == 0) return "请在 GitHub 发布页查看详情。";
        var text = new System.Globalization.StringInfo(line);
        return text.LengthInTextElements <= 40 ? line : text.SubstringByTextElements(0, 39) + "…";
    }

    public static bool ShouldPrompt(Version latest, Version current, string dismissed, bool manual)
    {
        return latest > current && (manual || latest.ToString() != dismissed);
    }

    public static async Task<ReleaseInfo> Check(CancellationToken stop, HttpMessageHandler handler = null)
    {
        using (var client = new HttpClient(handler ?? new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }))
        {
            client.Timeout = TimeSpan.FromSeconds(12);
            client.MaxResponseContentBufferSize = 1024 * 1024;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("NodeWatch-SakuraCat/" + Current.ToString(3));
            using (var response = await client.GetAsync(Latest, stop).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                return Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            }
        }
    }
}
