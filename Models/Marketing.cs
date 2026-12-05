namespace MailFlows.Models;

/// <summary>A competitor we publish a "Postlys vs X" comparison + "Migrate from X" page for. These are high-intent
/// SEO/ad landing pages (people search "<tool> alternative" / "migrate from <tool>"). Comparison claims are kept
/// factual and framed around Postlys's own strengths — never false statements about the competitor.</summary>
public record Competitor(
    string Slug,
    string Name,
    string LogoKey,          // key into Brand.Logo()
    string Category,         // short descriptor, e.g. "Ecommerce email & SMS"
    string Pitch,            // one line: why teams look for an alternative
    string[] Wins,           // what Postlys does better (positive framing)
    (string Feature, string Postlys, string Them)[] Rows);

public static class Marketing
{
    public static Competitor? Find(string? slug) =>
        Competitors.FirstOrDefault(c => c.Slug == slug);

    /// <summary>Competitors shown on the /compare hub (Yotpo is migration-only — reviews/loyalty, not a pure email tool).</summary>
    public static IEnumerable<Competitor> CompareList => Competitors.Where(c => c.Slug != "yotpo");

    public static readonly List<Competitor> Competitors = new()
    {
        new("klaviyo", "Klaviyo", "klaviyo", "Ecommerce email & SMS",
            "Powerful, but pricing climbs fast as your list grows and the editor has a steep learning curve.",
            new[]{
                "A genuinely free tier to start — no credit card, 2,000 sends a month.",
                "Marketing, lifecycle and transactional email in one place, not separate add-ons.",
                "One-line API to connect WordPress, WooCommerce, Shopify or any custom app.",
                "Simple, predictable plans instead of pricing that jumps with every new contact.",
            },
            new[]{
                ("Free plan", "Yes — 2,000 sends/mo", "Limited trial"),
                ("Transactional + marketing", "One platform", "Separate / add-on"),
                ("Visual automations", "Yes, with branching", "Yes"),
                ("One-line REST API", "Yes", "Yes (heavier SDK)"),
                ("Abandoned-cart recovery", "Built in", "Built in"),
                ("Setup time", "Minutes", "Hours–days"),
            }),
        new("mailchimp", "Mailchimp", "mailchimp", "All-purpose email marketing",
            "A household name, but automations and ecommerce features sit behind higher tiers and costs rise with contacts.",
            new[]{
                "Automations, segments and transactional email included — not gated behind premium tiers.",
                "A free tier with a real API so developers can wire it up in one call.",
                "Built for stores: abandoned-cart recovery, order follow-ups and revenue attribution.",
                "Clean, modern block editor with ready-made templates.",
            },
            new[]{
                ("Free plan", "Yes — 2,000 sends/mo", "Yes (limited)"),
                ("Automations on free/low tiers", "Yes", "Restricted"),
                ("Transactional email", "Included", "Separate product"),
                ("Ecommerce revenue tracking", "Yes", "Higher tiers"),
                ("One-line REST API", "Yes", "Yes"),
                ("Cart recovery", "Built in", "Add-on / higher tier"),
            }),
        new("brevo", "Brevo", "brevo", "Email, SMS & marketing suite",
            "A broad suite, but the daily send caps on lower plans and a busy UI slow small teams down.",
            new[]{
                "No daily send cap on your monthly allowance — send when your audience is ready.",
                "A focused, fast UI instead of a sprawling suite you grow into.",
                "Transactional + marketing + automations under one key.",
                "Store-ready: cart recovery, segments and revenue reporting out of the box.",
            },
            new[]{
                ("Daily send cap", "No (monthly allowance)", "Yes on free/low tiers"),
                ("Free plan", "Yes — 2,000 sends/mo", "Yes (daily cap)"),
                ("Visual automations", "Yes, with branching", "Yes"),
                ("Transactional + marketing", "One platform", "One platform"),
                ("One-line REST API", "Yes", "Yes"),
                ("Setup time", "Minutes", "Moderate"),
            }),
        new("omnisend", "Omnisend", "omnisend", "Ecommerce email & SMS",
            "Great for Shopify stores, but less flexible once you're on WordPress, a custom stack or multiple sites.",
            new[]{
                "Platform-agnostic: WordPress, WooCommerce, Shopify or custom — same one-line API.",
                "Transactional email included, not just marketing blasts.",
                "A free tier to validate before you commit a budget.",
                "Automations, segments and cart recovery with no Shopify lock-in.",
            },
            new[]{
                ("Works beyond Shopify", "Any platform", "Shopify-first"),
                ("Free plan", "Yes — 2,000 sends/mo", "Yes (limited)"),
                ("Transactional email", "Included", "Limited"),
                ("Visual automations", "Yes, with branching", "Yes"),
                ("One-line REST API", "Yes", "Yes"),
                ("Cart recovery", "Built in", "Built in"),
            }),
        new("activecampaign", "ActiveCampaign", "activecampaign", "Marketing automation & CRM",
            "Deep automation, but the CRM-heavy platform is complex and priced for larger teams.",
            new[]{
                "The automation power you need without the CRM complexity you don't.",
                "A free tier and a one-line API — start today, scale when you're ready.",
                "Marketing + lifecycle + transactional in one, store-ready from day one.",
                "Simple plans instead of per-contact pricing that compounds.",
            },
            new[]{
                ("Free plan", "Yes — 2,000 sends/mo", "No (trial only)"),
                ("Ease of setup", "Minutes", "Steep"),
                ("Transactional email", "Included", "Separate"),
                ("Visual automations", "Yes, with branching", "Yes (advanced)"),
                ("One-line REST API", "Yes", "Yes"),
                ("Cart recovery", "Built in", "Build it yourself"),
            }),
        new("yotpo", "Yotpo", "yotpo", "Reviews, loyalty & SMS",
            "Strong on reviews and loyalty, but email marketing is a bolt-on rather than the core.",
            new[]{
                "Email built as the core product, not an add-on to reviews/loyalty.",
                "A free tier and a one-line API for any platform.",
                "Marketing, lifecycle and transactional email in one dashboard.",
                "Store-ready automations: cart recovery, welcome and win-back flows.",
            },
            new[]{
                ("Email as a first-class product", "Yes", "Add-on"),
                ("Free plan", "Yes — 2,000 sends/mo", "Quote-based"),
                ("Transactional email", "Included", "Limited"),
                ("Visual automations", "Yes, with branching", "Yes"),
                ("One-line REST API", "Yes", "Yes"),
                ("Cart recovery", "Built in", "Built in"),
            }),
        new("constant-contact", "Constant Contact", "constantcontact", "Small-business email marketing",
            "Easy to start, but automations, segmentation and an API for developers are limited.",
            new[]{
                "Real automations and segmentation, not just one-off newsletters.",
                "A developer-friendly one-line API for any site or app.",
                "Transactional email and revenue attribution included.",
                "A free tier so you can try before you pay.",
            },
            new[]{
                ("Free plan", "Yes — 2,000 sends/mo", "No (trial only)"),
                ("Visual automations", "Yes, with branching", "Basic"),
                ("Segmentation & custom fields", "Yes", "Limited"),
                ("Transactional email", "Included", "Limited"),
                ("One-line REST API", "Yes", "Limited"),
                ("Cart recovery", "Built in", "Not available"),
            }),
    };
}
