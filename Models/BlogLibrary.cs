namespace MailFlows.Models;

public record BlogPost(string Slug, string Category, string Title, string Excerpt, string Date, int ReadMins, string BodyHtml);
public record ChangeEntry(string Date, string Title, string[] Items, string? Tag = null);

public static class BlogLibrary
{
    public static BlogPost? Find(string? slug) => Posts.FirstOrDefault(p => p.Slug == slug);

    public static readonly List<BlogPost> Posts = new()
    {
        new("email-deliverability-checklist", "Deliverability",
            "The email deliverability checklist for 2026",
            "Authentticate your domain, warm up gradually and keep your list clean — the practical checklist to land in the inbox, not spam.",
            "2026-11-20", 7,
            @"<p>Great email is wasted if it lands in spam. Work through this checklist before your next big send.</p>
<h2>1. Authenticate your sending domain</h2>
<p>Set up <strong>SPF, DKIM and DMARC</strong> on the domain you send from. Postlys generates the exact DNS records for you under Settings → Email → Domains — add them at your DNS provider and verify.</p>
<h2>2. Send from a real subdomain</h2>
<p>Use something like <code>mail.yourbrand.com</code> and a recognizable From name. Avoid free-mailbox From addresses for marketing.</p>
<h2>3. Warm up gradually</h2>
<p>Don't blast your entire list from a cold domain. Start with your most engaged contacts and grow volume over a week or two.</p>
<h2>4. Keep your list clean</h2>
<p>Honor unsubscribes instantly (Postlys does this automatically), remove hard bounces, and suppress complaints. Keep <strong>Email Health Protection</strong> on.</p>
<h2>5. Make unsubscribing easy</h2>
<p>A visible one-click unsubscribe lowers spam complaints — counter-intuitive but true. Every Postlys send includes it by default.</p>
<h2>6. Watch your metrics</h2>
<p>Keep open rates healthy, bounce under 0.3% and complaints under 0.05%. The Postlys dashboard flags these against benchmarks.</p>
<p>Do these six things and the inbox takes care of itself.</p>"),
        new("abandoned-cart-email-examples", "Ecommerce",
            "7 abandoned cart emails that actually recover revenue",
            "Most carts never check out. These seven proven abandoned-cart email ideas win the sale back — with the timing and copy that converts.",
            "2026-11-12", 6,
            @"<p>Nearly 7 in 10 carts are abandoned. A good recovery series earns a chunk of that back. Here are seven that work.</p>
<h2>1. The gentle reminder (1 hour later)</h2>
<p>No discount — just the items they left and a one-click link back. Many people simply got distracted.</p>
<h2>2. Social proof (1 day later)</h2>
<p>Add a review or star rating for the product in the cart. Reassurance beats pressure.</p>
<h2>3. The objection-handler</h2>
<p>Answer the silent 'why not': free returns, shipping times, a size guide.</p>
<h2>4. Scarcity (tasteful)</h2>
<p>'Only a few left' — only if it's true. Honesty protects your brand.</p>
<h2>5. The first-time offer</h2>
<p>A small coupon on the second or third email, never the first — don't train shoppers to abandon for a discount.</p>
<h2>6. Cross-sell the alternative</h2>
<p>Show a related product in case the exact item wasn't right.</p>
<h2>7. The last call</h2>
<p>A final, friendly nudge before the cart 'expires'. Then stop.</p>
<p>In Postlys, build this as one automation triggered by <em>cart abandoned</em>, with waits between steps — and it cancels itself the moment they buy.</p>"),
        new("migrate-from-klaviyo-guide", "Migration",
            "How to migrate from Klaviyo without losing data",
            "A step-by-step plan to move your contacts, segments and flows off Klaviyo — and keep your sending reputation intact.",
            "2026-11-04", 8,
            @"<p>Switching email platforms sounds scary. Done in the right order, it's a calm afternoon. Here's the plan.</p>
<h2>1. Export your contacts</h2>
<p>Export your profiles from Klaviyo as CSV, including consent status and any custom properties you use for segmentation.</p>
<h2>2. Recreate your custom fields</h2>
<p>In Postlys, add the custom fields that matter (e.g. city, last order date) before importing, so your data maps cleanly.</p>
<h2>3. Import and verify</h2>
<p>Upload the CSV in Contacts → Import. Spot-check a few records and confirm subscribed/unsubscribed status carried over.</p>
<h2>4. Rebuild your key flows</h2>
<p>Start with the money-makers: welcome, abandoned cart, post-purchase. Our templates get you 80% there.</p>
<h2>5. Authenticate your domain</h2>
<p>Set up SPF/DKIM/DMARC in Postlys so your reputation transfers with you.</p>
<h2>6. Run them side by side briefly</h2>
<p>Keep Klaviyo live for a few days while you confirm Postlys is sending and tracking correctly, then switch off.</p>
<p>Prefer help? Our team migrates you for free — see the <a href=""/migrate/klaviyo"">Klaviyo migration page</a>.</p>"),
        new("welcome-email-series-template", "Automation",
            "The welcome email series: a 5-step template",
            "Your highest-engagement moment, mapped out. A five-email welcome series you can copy, with timing and goals for each.",
            "2026-10-28", 5,
            @"<p>New subscribers are never more interested than right after they sign up. Here's a five-step series to make the most of it.</p>
<h2>Email 1 — Welcome (immediately)</h2>
<p>Say hello, deliver any promised incentive, and set expectations for what you'll send.</p>
<h2>Email 2 — Your story (day 2)</h2>
<p>Why you exist, what makes you different. People buy from brands they relate to.</p>
<h2>Email 3 — Best sellers (day 4)</h2>
<p>Show your most-loved products with social proof.</p>
<h2>Email 4 — The offer (day 6)</h2>
<p>A first-purchase incentive with a gentle deadline.</p>
<h2>Email 5 — Last nudge (day 8)</h2>
<p>Reminder of the offer, plus an easy way to reply with questions.</p>
<p>Build it in Postlys from the Welcome template — triggered on signup, with waits between each step.</p>"),
    };

    public static readonly List<ChangeEntry> Changelog = new()
    {
        new("2026-12-05", "Branding, attribution controls & a full settings console", new[]{
            "New Branding: logo, colours, fonts and social links applied to every email.",
            "Configurable conversion attribution (window, touchpoints, first/last touch).",
            "Blocked domains and Email Health Protection controls.",
            "Account usage page and an everywhere monthly-usage meter.",
        }, "New"),
        new("2026-12-04", "Abandoned-cart recovery, forgot-password & more", new[]{
            "Abandoned-cart recovery automation with Live Carts.",
            "Forgot-password / reset flow.",
            "Login lockout and optional two-factor authentication.",
        }),
        new("2026-12-03", "Inbox, content library & send-quota controls", new[]{
            "Two-way Inbox for replies.",
            "Save designs to a reusable Content library.",
            "Monthly send-quota enforcement with clear limits.",
        }),
    };
}
