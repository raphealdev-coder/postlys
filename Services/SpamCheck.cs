using System.Text.RegularExpressions;

namespace MailFlows.Services;

/// <summary>A local, provider-free pre-send content check. Scores an email 0–100 and lists concrete issues that
/// tend to hurt inbox placement (spammy subject, thin text, too many links, shouting, trigger words). Heuristic,
/// not a guarantee — but catches the common mistakes before a send.</summary>
public static class SpamCheck
{
    public record Issue(string Severity, string Message); // "high" | "med" | "low"
    public record Result(int Score, string Rating, List<Issue> Issues);

    // Classic spam trigger words/phrases. Kept conservative to avoid false alarms on normal marketing.
    private static readonly string[] Triggers =
    {
        "100% free", "risk free", "risk-free", "act now", "limited time", "urgent", "winner", "you're a winner",
        "congratulations", "no obligation", "guarantee", "guaranteed", "cash bonus", "earn money", "make money",
        "double your", "$$$", "extra income", "work from home", "miracle", "weight loss", "cheapest", "lowest price",
        "viagra", "pharmacy", "casino", "lottery", "wire transfer", "nigerian prince", "click here now", "buy direct",
        "this isn't spam", "not spam", "credit card offer", "pre-approved", "meet singles"
    };

    public static Result Analyze(string? subject, string? bodyHtml)
    {
        var issues = new List<Issue>();
        int score = 100;
        void Hit(int penalty, string sev, string msg) { score -= penalty; issues.Add(new Issue(sev, msg)); }

        subject = (subject ?? "").Trim();
        var text = ToPlainText(bodyHtml);

        // ── Subject ──
        if (subject.Length == 0) Hit(25, "high", "No subject line.");
        else
        {
            var letters = subject.Where(char.IsLetter).ToList();
            if (letters.Count >= 6 && letters.Count(char.IsUpper) >= letters.Count * 0.7)
                Hit(15, "high", "Subject is mostly CAPITALS — this looks shouty and triggers filters.");
            if (subject.Count(ch => ch == '!') >= 2)
                Hit(8, "med", "Multiple exclamation marks in the subject.");
            if (subject.Length > 70)
                Hit(5, "low", "Subject is long (>70 chars) — it may get cut off and reads as spammy.");
            var subjTrig = Triggers.Count(w => subject.Contains(w, StringComparison.OrdinalIgnoreCase));
            if (subjTrig > 0) Hit(Math.Min(18, subjTrig * 8), "med", $"Subject contains spam-trigger wording ({subjTrig} match{(subjTrig == 1 ? "" : "es")}).");
            if (CountEmoji(subject) >= 3) Hit(6, "low", "Lots of emoji in the subject.");
        }

        // ── Body ──
        int linkCount = Regex.Matches(bodyHtml ?? "", "<a\\b", RegexOptions.IgnoreCase).Count;
        if (text.Length < 50)
            Hit(14, "high", "Very little text — image-only emails often land in spam. Add real copy.");
        else if (linkCount > 0 && text.Length < linkCount * 25)
            Hit(8, "med", "High link-to-text ratio — add more text relative to the number of links.");
        if (linkCount > 20) Hit(8, "med", $"Lots of links ({linkCount}). Trim to the ones that matter.");
        if ((bodyHtml ?? "").Length > 0 && linkCount == 0 && text.Length > 50)
            Hit(4, "low", "No links or call-to-action — most marketing emails want one clear CTA.");
        int bodyExcl = text.Count(ch => ch == '!');
        if (bodyExcl > 5) Hit(6, "low", $"Many exclamation marks in the body ({bodyExcl}).");
        var bodyTrig = Triggers.Count(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (bodyTrig > 0) Hit(Math.Min(18, bodyTrig * 4), "med", $"Body contains spam-trigger wording ({bodyTrig} match{(bodyTrig == 1 ? "" : "es")}).");
        // ALL-CAPS shouting run in the body
        if (Regex.IsMatch(text, @"\b[A-Z]{6,}\b.*\b[A-Z]{6,}\b"))
            Hit(6, "low", "Blocks of ALL-CAPS text — use normal case for better deliverability.");

        score = Math.Clamp(score, 0, 100);
        var rating = score >= 80 ? "Good" : score >= 60 ? "Fair" : "Poor";
        // Always-true reassurance when clean.
        if (issues.Count == 0) issues.Add(new Issue("ok", "No common spam signals found. Unsubscribe link + your address are added automatically."));
        return new Result(score, rating, issues);
    }

    private static int CountEmoji(string s) => s.Count(ch => ch >= 0x1F000 || (ch >= 0x2600 && ch <= 0x27BF));

    private static string ToPlainText(string? html)
    {
        var s = Regex.Replace(html ?? "", @"<(script|style)[^>]*>.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        s = Regex.Replace(s, "<[^>]+>", " ");
        s = System.Net.WebUtility.HtmlDecode(s);
        return Regex.Replace(s, @"\s+", " ").Trim();
    }
}
