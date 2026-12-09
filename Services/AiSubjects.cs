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
    /// <summary>Write a full marketing email from a short brief. Returns a subject + an editor design (blocks JSON).</summary>
    Task<(bool ok, string subject, string designJson, string? error)> WriteEmailAsync(int tenantId, string brief, string? tone, CancellationToken ct = default);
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

    public async Task<(bool ok, string subject, string designJson, string? error)> WriteEmailAsync(int tenantId, string brief, string? tone, CancellationToken ct = default)
    {
        var t = await _db.Tenants.FindAsync(new object?[] { tenantId }, ct);
        if (t == null || !t.AiEnabled)
            return (false, "", "", "Connect your own AI key in Settings → AI assistant to use this.");
        brief = (brief ?? "").Trim();
        if (brief.Length < 3) return (false, "", "", "Tell the AI what the email is about first.");
        var toneClean = string.IsNullOrWhiteSpace(tone) ? "friendly and persuasive" : tone.Trim();

        var prompt =
            "You are an expert email marketing copywriter. Write a short marketing email from the brief below.\n" +
            "Return ONLY valid minified JSON (no markdown, no commentary) in EXACTLY this shape:\n" +
            "{\"subject\":\"...\",\"blocks\":[{\"type\":\"heading\",\"text\":\"...\"},{\"type\":\"text\",\"text\":\"...\"},{\"type\":\"button\",\"text\":\"...\",\"href\":\"https://\"}]}\n" +
            "Rules: exactly 1 heading, 2 to 4 text blocks (short paragraphs), and 1 button. Allowed block types: heading, text, button. " +
            "Subject under 60 characters. No emojis in the JSON keys. Keep the href as https:// for the user to fill in. " +
            $"Tone: {toneClean}.\n\nBRIEF:\n{brief}";

        var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(45);
        try
        {
            string raw = t.AiProvider.ToLowerInvariant() == "openai"
                ? await CallOpenAiAsync(client, t, prompt, ct, 1400)
                : await CallAnthropicAsync(client, t, prompt, ct, 1400);
            var (subject, design) = ParseEmailJson(raw);
            if (string.IsNullOrWhiteSpace(subject) || design == null)
                return (false, "", "", "The AI returned an unexpected format — try again or rephrase your brief.");
            return (true, subject, design, null);
        }
        catch (AiError ex) { return (false, "", "", ex.Message); }
        catch (Exception ex) { return (false, "", "", "AI request failed: " + ex.Message.Split('\n')[0]); }
    }

    /// <summary>Parse the model's JSON into a safe editor design (whitelisted block types/fields).</summary>
    private static (string subject, string? designJson) ParseEmailJson(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return ("", null);
        int a = raw.IndexOf('{'), b = raw.LastIndexOf('}');
        if (a < 0 || b <= a) return ("", null);
        var json = raw.Substring(a, b - a + 1);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var subject = root.TryGetProperty("subject", out var s) ? (s.GetString() ?? "").Trim() : "";
            // Build email-safe HTML rows (the editor is GrapesJS now, which imports HTML).
            static string Enc(string s) => System.Net.WebUtility.HtmlEncode(s);
            var rows = new StringBuilder();
            if (root.TryGetProperty("blocks", out var bl) && bl.ValueKind == JsonValueKind.Array)
            {
                foreach (var blk in bl.EnumerateArray())
                {
                    var type = blk.TryGetProperty("type", out var ty) ? (ty.GetString() ?? "").ToLowerInvariant() : "";
                    var text = blk.TryGetProperty("text", out var tx) ? (tx.GetString() ?? "").Trim() : "";
                    if (text.Length == 0 && type != "divider") continue;
                    if (type == "heading")
                        rows.Append($"<tr><td style=\"padding:10px 32px;\"><h2 style=\"margin:0;font-size:24px;line-height:1.25;color:#231a15;\">{Enc(text)}</h2></td></tr>");
                    else if (type == "text")
                        rows.Append($"<tr><td style=\"padding:10px 32px;\"><div style=\"font-size:15px;line-height:1.6;color:#55504a;\">{Enc(text)}</div></td></tr>");
                    else if (type == "button")
                    {
                        var href = blk.TryGetProperty("href", out var h) ? (h.GetString() ?? "https://").Trim() : "https://";
                        rows.Append($"<tr><td style=\"padding:14px 32px;\"><a href=\"{Enc(href)}\" style=\"display:inline-block;background:#ea580c;color:#ffffff;font-weight:600;font-size:15px;text-decoration:none;padding:12px 26px;border-radius:8px;\">{Enc(text.Length > 0 ? text : "Shop now")}</a></td></tr>");
                    }
                    else if (type == "divider")
                        rows.Append("<tr><td style=\"padding:8px 32px;\"><div style=\"border-top:1px solid #e7e2da;\"></div></td></tr>");
                }
            }
            if (rows.Length == 0) return (subject, null);
            var html = $"<table width=\"600\" style=\"width:600px;max-width:100%;margin:0 auto;background:#ffffff;font-family:Arial,Helvetica,sans-serif;\">{rows}</table>";
            return (subject, html);
        }
        catch { return ("", null); }
    }

    private async Task<string> CallAnthropicAsync(HttpClient client, Tenant t, string prompt, CancellationToken ct, int maxTokens = 300)
    {
        var model = string.IsNullOrWhiteSpace(t.AiModel) ? "claude-haiku-5-5" : t.AiModel.Trim();
        var body = JsonSerializer.Serialize(new { model, max_tokens = maxTokens, messages = new[] { new { role = "user", content = prompt } } });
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

    private async Task<string> CallOpenAiAsync(HttpClient client, Tenant t, string prompt, CancellationToken ct, int maxTokens = 300)
    {
        var model = string.IsNullOrWhiteSpace(t.AiModel) ? "gpt-4o-mini" : t.AiModel.Trim();
        var body = JsonSerializer.Serialize(new { model, max_tokens = maxTokens, messages = new[] { new { role = "user", content = prompt } } });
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
