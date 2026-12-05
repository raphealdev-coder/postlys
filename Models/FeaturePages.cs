namespace MailFlows.Models;

/// <summary>A marketing feature/channel landing page rendered from data at /features/{slug}. One template, many
/// pages — so every footer feature link lands on a real, SEO-friendly page without a bespoke view each.</summary>
public record FeaturePage(
    string Slug,
    string Group,            // "Channels" | "Features"
    string NavLabel,
    string Icon,
    string Eyebrow,
    string Headline,
    string Sub,
    (string Title, string Body)[] Points,
    (string Q, string A)[] Faq,
    string? Badge = null);   // e.g. "New", "Beta"

public static class FeaturePages
{
    public static FeaturePage? Find(string? slug) => All.FirstOrDefault(f => f.Slug == slug);
    public static IEnumerable<FeaturePage> InGroup(string g) => All.Where(f => f.Group == g);

    public static readonly List<FeaturePage> All = new()
    {
        // ── Channels ──
        new("omnichannel-marketing", "Channels", "Omnichannel marketing", "shuffle",
            "One audience, every channel",
            "Reach customers wherever they are",
            "Run email today and layer on more channels over time — from one contact list, one set of segments and one dashboard, so every message is consistent and every result is in one place.",
            new[]{
                ("One source of truth", "Every contact, segment and preference lives in one place — no syncing lists between tools."),
                ("Consistent automations", "Build a flow once; trigger the right message on the right channel at the right moment."),
                ("Unified reporting", "See opens, clicks and revenue across channels side by side, attributed to the campaign that earned them."),
            },
            new[]{
                ("Which channels does Postlys support today?", "Email — marketing, lifecycle and transactional — plus a one-line API to connect any site. WhatsApp is on the roadmap and you can register interest from Settings."),
                ("Do I need separate tools?", "No. Postlys keeps your audience, automations and analytics together so you don't stitch multiple products into one workflow."),
            }, "New"),
        new("whatsapp-marketing", "Channels", "WhatsApp marketing", "chat",
            "Coming soon",
            "WhatsApp marketing, built in",
            "Business messages on WhatsApp see open rates as high as 98%. Postlys is bringing WhatsApp alongside your email program — same audience, same automations, one dashboard. Join the early-access list.",
            new[]{
                ("Same audience as email", "Message the contacts you already have, segmented the same way — no re-import."),
                ("Automations that span channels", "Add a WhatsApp step to a welcome or cart-recovery flow without leaving Postlys."),
                ("One place for results", "WhatsApp delivery and replies reported next to your email performance."),
            },
            new[]{
                ("Is WhatsApp available now?", "It's in development. Turn it on from Settings → WhatsApp to register your number and we'll reach out as access opens."),
                ("Will it cost extra?", "WhatsApp is a managed add-on; you won't be charged for registering interest."),
            }, "Soon"),

        // ── Features ──
        new("abandoned-cart-recovery", "Features", "Abandoned cart recovery", "cart",
            "Recover lost revenue",
            "Win back the carts that got away",
            "Shoppers abandon most carts. Postlys automatically emails them a timely, personalized nudge — with the items they left and a one-click way back — so you recover sales on autopilot.",
            new[]{
                ("Fires automatically", "A cart sits idle past your chosen window and the recovery flow kicks in — no manual work."),
                ("Personalized & timely", "Include the exact items, a recovery link and an optional coupon, sent when it converts best."),
                ("Stops when they buy", "Purchase detected? The series cancels itself so buyers are never chased."),
                ("Revenue you can see", "Every recovered sale is attributed back to the flow in your reports."),
            },
            new[]{
                ("How does Postlys know a cart was abandoned?", "Your store posts cart activity to the Postlys API; an idle cart past your delay triggers the recovery automation."),
                ("Can I add a discount?", "Yes — drop a coupon merge tag into the email, or send it only in the second or third message."),
            }),
        new("campaign-analytics", "Features", "Campaign analytics", "chart",
            "Know what's working",
            "Analytics that tie email to revenue",
            "Opens and clicks are only half the story. Postlys shows deliverability, engagement and the actual revenue each campaign and automation drove — with configurable attribution — so you invest in what pays.",
            new[]{
                ("Revenue attribution", "Credit sales to the campaign or flow that earned them, with a window and rules you control."),
                ("Deliverability at a glance", "Open, click, bounce and complaint rates against healthy benchmarks."),
                ("Per-link & per-device", "See which links got clicked and how people opened — mobile vs desktop, by country."),
                ("Live dashboards", "Growth, sends and performance update as results come in."),
            },
            new[]{
                ("How is revenue attributed?", "When your store reports a purchase, Postlys matches it to the shopper's most recent engagement within your attribution window (configurable in Settings)."),
                ("Can I export?", "Yes — campaign reports export to CSV, including per-recipient status."),
            }),
        new("newsletter", "Features", "Newsletter", "mail",
            "Stay top of mind",
            "Beautiful newsletters, sent in minutes",
            "Write once, reach everyone. Build a newsletter with the drag-and-drop editor, target a list or segment, and schedule it — with every send carrying one-click unsubscribe and your address, so you stay compliant.",
            new[]{
                ("Drag-and-drop editor", "Headings, images, buttons and templates — no HTML, no developer."),
                ("Target the right people", "Send to a list, a segment, or run an A/B test on the subject line."),
                ("Schedule or send now", "Pick a time in your timezone, or go immediately."),
                ("Compliant by default", "Unsubscribe link, postal address and suppression handled for you."),
            },
            new[]{
                ("Can I reuse designs?", "Yes — save any design to your Content library and start new sends from it."),
                ("Can I test subject lines?", "Yes — built-in A/B testing picks the winner by opens or clicks and sends it to the rest."),
            }),
        new("welcome-series", "Features", "Welcome series", "shuffle",
            "First impressions that convert",
            "Welcome new subscribers automatically",
            "The welcome email is your highest-engagement moment. Postlys sends a timed welcome series the instant someone joins — introduce your brand, set expectations and drive a first purchase, all on autopilot.",
            new[]{
                ("Triggers on signup", "A new contact from a form, import or the API is enrolled automatically."),
                ("Multi-step & timed", "Welcome now, a brand story in two days, an offer in five — with waits and branches."),
                ("Start from a template", "A ready-made welcome flow you can edit and publish in minutes."),
                ("Personalized", "Merge the subscriber's name and anything else you collect."),
            },
            new[]{
                ("How fast does the first email send?", "Immediately on enrollment, or after a wait you set."),
                ("Can it branch?", "Yes — send different follow-ups based on whether they opened, clicked or purchased."),
            }),
        new("thank-you-email", "Features", "Thank you email", "mail",
            "Turn buyers into regulars",
            "Say thanks — and bring them back",
            "A post-purchase thank-you builds loyalty and sets up the next sale. Postlys sends it automatically after an order, with room for care tips, cross-sells or a returning-customer coupon.",
            new[]{
                ("Fires after purchase", "A purchase reported to Postlys enrolls the customer in your thank-you flow."),
                ("More than a receipt", "Add product care, a review request or a 'next order' discount."),
                ("Personalized", "Reference the order and the customer by name."),
                ("Measurable", "See the repeat revenue your post-purchase flow drives."),
            },
            new[]{
                ("Is this the order receipt?", "It complements it — the transactional receipt confirms the order; the thank-you builds the relationship."),
                ("Can I delay it?", "Yes — send immediately or a few days later when the product has arrived."),
            }),
        new("order-follow-up", "Features", "Order follow up", "shuffle",
            "Lifecycle on autopilot",
            "Follow up on every order, automatically",
            "The sale isn't the end. Postlys follows up after delivery to ask for a review, suggest a refill or re-order, and win the next purchase — timed around the order and running without you.",
            new[]{
                ("Timed to the order", "Trigger a set number of days after purchase or delivery."),
                ("Reviews & re-orders", "Ask for feedback, then nudge a replenishment at the right moment."),
                ("Win-back built in", "No second order? Fold them into a win-back flow automatically."),
                ("Attributed revenue", "Every follow-up sale is credited back to the flow."),
            },
            new[]{
                ("How is timing decided?", "Set the wait after the purchase event; Postlys handles enrollment and sending."),
                ("Can I combine flows?", "Yes — chain thank-you, review and win-back into one lifecycle journey."),
            }),
    };
}
