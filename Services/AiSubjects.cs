using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MailFlows.Data;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Services;

/// <summary>Suggests email subject lines using the WORKSPACE'S OWN AI key (Anthropic or OpenAI). Never uses a
/// platform key — if the tenant hasn't connected one, it returns a friendly "connect a key" message.</summary>
public interface IAiSubjects
{
    Task<(bool ok, string[] subjects, string? error)> SuggestAsync(int tenantId, string? emailHtml, CancellationToken ct = default);
}

public class AiSubjects : IAiSubjects
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _http;
    private readonly string _anthropicBase;
    private readonly string _openaiBase;

    public AiSubjects(AppDbContext db, IHttpClientFactory http, IConfiguration config)
    {
        _db = db; _http = http;
        _anthropicBase = (config["Ai:AnthropicBaseUrl"] ?? "https://api.anthropic.com").TrimEnd('/');
        _openaiBase = (config["Ai:OpenAiBaseUrl"] ?? "https://api.openai.com").TrimEnd('/');
    }

    public async Task<(bool ok, string[] subjects, string? error)> SuggestAsync(int tenantId, string? emailHtml, CancellationToken ct = default)
    {
        var t = await _db.Tenants.FindAsync(new object?[] { tenantId }, ct);
        if (t == null || !t.AiEnabled)
            return (false, Array.Empty<string>(), "Connect your own AI key in Settings → AI assistant to use this.");

        var text = ToPlainText(emailHtml);
        if (text.Length < 10) return (false, Array.Empty<string>(), "Add some content to your email first, then suggest subjects.");

        var prompt =
            "Write 5 short, compelling email subject lines for the email below. " +
            "Each under 60 characters, varied in angle (curiosity, benefit, urgency, personal). " +
            "Return ONLY the subject lines, one per line, with no numbering, quotes or extra text.\n\nEMAIL:\n" + text;

        var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(30);
        try
        {
            string raw = t.AiProvider.ToLowerInvariant() == "openai"
                ? await CallOpenAiAsync(client, t, prompt, ct)
                : await CallAnthropicAsync(client, t, prompt, ct);
            var subjects = raw.Split('\n')
                .Select(CleanLine).Where(s => s.Length > 0).Distinct().Take(6).ToArray();
            return subjects.Length > 0
                ? (true, subjects, null)
                : (false, subjects, "The AI didn't return any suggestions — try again.");
        }
        catch (AiError ex) { return (false, Array.Empty<string>(), ex.Message); }
        catch (Exception ex) { return (false, Array.Empty<string>(), "AI request failed: " + ex.Message.Split('\n')[0]); }
    }

    private class AiError : Exception { public AiError(string m) : base(m) { } }

    private async Task<string> CallAnthropicAsync(HttpClient client, Tenant t, string prompt, CancellationToken ct)
    {
        var model = string.IsNullOrWhiteSpace(t.AiModel) ? "claude-haiku-5-5" : t.AiModel.Trim();
        var body = JsonSerializer.Serialize(new { model, max_tokens = 300, messages = new[] { new { role = "user", content = prompt } } });
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_anthropicBase}/v1/messages") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.TryAddWithoutValidation("x-api-key", t.AiKey);
        req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        var resp = await client.SendAsync(req, ct);
        var s = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new AiError(FriendlyError((int)resp.StatusCode, s));
        using var doc = JsonDocument.Parse(s);
        var content = doc.RootElement.GetProperty("content");
        var sb = new StringBuilder();
        foreach (var block in content.EnumerateArray())
            if (block.TryGetProperty("type", out var ty) && ty.GetString() == "text") sb.AppendLine(block.GetProperty("text").GetString());
        return sb.ToString();
    }

    private async Task<string> CallOpenAiAsync(HttpClient client, Tenant t, string prompt, CancellationToken ct)
    {
        var model = string.IsNullOrWhiteSpace(t.AiModel) ? "gpt-4o-mini" : t.AiModel.Trim();
        var body = JsonSerializer.Serialize(new { model, max_tokens = 300, messages = new[] { new { role = "user", content = prompt } } });
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_openaiBase}/v1/chat/completions") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + t.AiKey);
        var resp = await client.SendAsync(req, ct);
        var s = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new AiError(FriendlyError((int)resp.StatusCode, s));
        using var doc = JsonDocument.Parse(s);
        return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    private static string FriendlyError(int status, string body) => status switch
    {
        401 or 403 => "Your AI key was rejected — double-check it in Settings → AI assistant.",
        429 => "Your AI provider is rate-limiting or out of credit right now.",
        _ => $"AI provider returned {status}. " + (body.Length > 160 ? body[..160] : body)
    };

    private static string CleanLine(string s) =>
        Regex.Replace(s.Trim(), @"^\s*(\d+[\.\)]\s*|[-*•]\s*)", "").Trim().Trim('"', '\'', '“', '”').Trim();

    private static string ToPlainText(string? html)
    {
        var s = Regex.Replace(html ?? "", @"<(script|style)[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        s = Regex.Replace(s, "<[^>]+>", " ");
        s = System.Net.WebUtility.HtmlDecode(s);
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length > 1500 ? s[..1500] : s;
    }
}
