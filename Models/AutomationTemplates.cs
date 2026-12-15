namespace MailFlows.Models;

public record AutomationTemplate(string Key, string Name, string Icon, string Trigger, string Blurb, string StepsJson, string Category = "More");

/// <summary>Ready-made starting points for the automation builder. StepsJson matches the builder/runner schema.
/// Grouped into lifecycle categories (shown on the "New automation" picker).</summary>
public static class AutomationTemplates
{
    public static AutomationTemplate? Find(string? key) => All.FirstOrDefault(t => t.Key == key);

    // Category display order + one-line descriptions for the picker (mirrors a lifecycle-marketing layout).
    public static readonly (string Name, string Blurb)[] Categories =
    {
        ("Prevent lost sales", "Turn browsers and abandoned carts into purchases."),
        ("Encourage repeat purchases", "Retain customers and win back old ones after they buy."),
        ("Nurture subscribers", "Turn subscribers into customers with messages at key moments."),
        ("Remind customers to purchase", "Bring lapsed customers back to buy again."),
        ("Start from scratch", "Build your own flow from an empty canvas."),
    };

    public static readonly List<AutomationTemplate> All = new()
    {
        // ── Prevent lost sales ──────────────────────────────────────────────
        new("abandoned", "Abandoned cart recovery", "🛒", "cart.abandoned",
            "Win back shoppers who didn't check out. Uses {{recover_url}} to link them back to their cart.",
            """
            [
              {"type":"email","subject":"You left something behind 🛒","html":"<p>Hi {{name}}, you left {{cart_items}} item(s) worth {{cart_total}} in your cart.</p><p><a href=\"{{recover_url}}\">Complete your order →</a></p>"},
              {"type":"wait","value":1,"unit":"days"},
              {"type":"email","subject":"Still thinking about it? Here's 10% off","html":"<p>Your cart ({{cart_total}}) is still saved, {{name}} — finish up today and take 10% off.</p><p><a href=\"{{recover_url}}\">Return to your cart →</a></p>"}
            ]
            """, "Prevent lost sales"),

        new("browse", "Browse abandonment", "👀", "browse.abandoned",
            "Nudge shoppers who viewed a product but didn't buy. Uses {{browsed_title}} and {{browsed_url}}. Needs postlys.track('viewed_product') on your product pages.",
            """
            [
              {"type":"email","subject":"Still interested, {{name}}? 👀","html":"<p>Hi {{name}}, you were looking at <b>{{browsed_title}}</b> — still thinking it over?</p><p><a href=\"{{browsed_url}}\">Take another look →</a></p>"},
              {"type":"wait","value":1,"unit":"days"},
              {"type":"email","subject":"Here's 10% off to help you decide","html":"<p>That item you viewed is still here, {{name}} — enjoy 10% off if you order today.</p><p><a href=\"{{browsed_url}}\">Go back →</a></p>"}
            ]
            """, "Prevent lost sales"),

        // ── Encourage repeat purchases ──────────────────────────────────────
        new("post-purchase", "Order follow-up", "🎁", "purchase",
            "Thank buyers, check in after delivery, and bring them back.",
            """
            [
              {"type":"email","subject":"Thanks for your order, {{name}}! 🎉","html":"<p>Hi {{name}}, thank you for your purchase — we're getting it ready for you.</p>"},
              {"type":"wait","value":5,"unit":"days"},
              {"type":"email","subject":"How's everything going?","html":"<p>Hi {{name}}, hope you're loving your order. Here's 10% off your next one.</p>"}
            ]
            """, "Encourage repeat purchases"),

        new("thankyou-coupon", "Thank you with next-order coupon", "🎟️", "purchase",
            "Thank customers for their order and reward them with a coupon for their next one to drive repeat purchases.",
            """
            [
              {"type":"email","subject":"Thank you for your order, {{name}}! 🎉","html":"<p>Hi {{name}}, thanks so much for your purchase — it truly means a lot to us.</p>"},
              {"type":"wait","value":2,"unit":"days"},
              {"type":"email","subject":"A thank-you gift: 15% off your next order 🎟️","html":"<p>As a thank-you, here's <b>15% off</b> your next order with code <b>THANKYOU15</b>.</p><p>We can't wait to see you again, {{name}}.</p>"}
            ]
            """, "Encourage repeat purchases"),

        // ── Nurture subscribers ─────────────────────────────────────────────
        new("welcome", "Welcome series", "👋", "contact.created",
            "Greet new subscribers over a few days and drive a first purchase.",
            """
            [
              {"type":"email","subject":"Welcome to the family 👋","html":"<p>Hi {{name}}, thanks for joining us! Here's what to expect…</p>"},
              {"type":"wait","value":1,"unit":"days"},
              {"type":"email","subject":"Getting started","html":"<p>Hi {{name}}, here are a few ways to get the most out of us.</p>"},
              {"type":"wait","value":3,"unit":"days"},
              {"type":"email","subject":"A little gift for you ✨","html":"<p>Thanks for being here, {{name}} — enjoy 10% off your next order.</p>"}
            ]
            """, "Nurture subscribers"),

        new("product-update", "Product announcement", "📣", "contact.created",
            "Announce something new to everyone.",
            """
            [
              {"type":"email","subject":"Something new just landed 🚀","html":"<p>Hi {{name}}, we just shipped something we think you'll love.</p>"}
            ]
            """, "Nurture subscribers"),

        // ── Remind customers to purchase ────────────────────────────────────
        new("winback", "Win back dormant customers", "💌", "manual",
            "Re-engage customers who've gone quiet and see what's new.",
            """
            [
              {"type":"email","subject":"We miss you, {{name}}","html":"<p>It's been a while! Here's 15% off to welcome you back.</p>"},
              {"type":"wait","value":3,"unit":"days"},
              {"type":"email","subject":"Last chance — your offer expires soon","html":"<p>Hi {{name}}, your 15% code is about to expire. Don't miss out.</p>"}
            ]
            """, "Remind customers to purchase"),

        // ── Start from scratch ──────────────────────────────────────────────
        new("blank", "Blank", "✦", "contact.created", "Start from an empty canvas.",
            "[]", "Start from scratch"),
    };
}
