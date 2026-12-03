namespace MailFlows.Models;

public record AutomationTemplate(string Key, string Name, string Icon, string Trigger, string Blurb, string StepsJson);

/// <summary>Ready-made starting points for the automation builder. StepsJson matches the builder/runner schema.</summary>
public static class AutomationTemplates
{
    public static AutomationTemplate? Find(string? key) => All.FirstOrDefault(t => t.Key == key);

    public static readonly List<AutomationTemplate> All = new()
    {
        new("blank", "Blank", "✦", "contact.created", "Start from scratch.",
            "[]"),

        new("welcome", "Welcome series", "👋", "contact.created", "Greet new subscribers over a few days.",
            """
            [
              {"type":"email","subject":"Welcome to the family 👋","html":"<p>Hi {{name}}, thanks for joining us! Here's what to expect…</p>"},
              {"type":"wait","value":1,"unit":"days"},
              {"type":"email","subject":"Getting started","html":"<p>Hi {{name}}, here are a few ways to get the most out of us.</p>"},
              {"type":"wait","value":3,"unit":"days"},
              {"type":"email","subject":"A little gift for you ✨","html":"<p>Thanks for being here, {{name}} — enjoy 10% off your next order.</p>"}
            ]
            """),

        new("winback", "Win-back", "💌", "manual", "Re-engage contacts who've gone quiet.",
            """
            [
              {"type":"email","subject":"We miss you, {{name}}","html":"<p>It's been a while! Here's 15% off to welcome you back.</p>"},
              {"type":"wait","value":3,"unit":"days"},
              {"type":"email","subject":"Last chance — your offer expires soon","html":"<p>Hi {{name}}, your 15% code is about to expire. Don't miss out.</p>"}
            ]
            """),

        new("abandoned", "Abandoned cart", "🛒", "contact.created", "Nudge shoppers who didn't check out.",
            """
            [
              {"type":"email","subject":"You left something behind","html":"<p>Hi {{name}}, your items are waiting. Ready to complete your order?</p>"},
              {"type":"wait","value":1,"unit":"days"},
              {"type":"email","subject":"Still thinking about it? Here's 10% off","html":"<p>Complete your order today, {{name}}, and take 10% off.</p>"}
            ]
            """),

        new("post-purchase", "Post-purchase", "🎁", "purchase", "Thank buyers and bring them back.",
            """
            [
              {"type":"email","subject":"Thanks for your order, {{name}}! 🎉","html":"<p>Hi {{name}}, thank you for your purchase — we're getting it ready for you.</p>"},
              {"type":"wait","value":5,"unit":"days"},
              {"type":"email","subject":"How's everything going?","html":"<p>Hi {{name}}, hope you're loving your order. Here's 10% off your next one.</p>"}
            ]
            """),

        new("product-update", "Product update", "📣", "contact.created", "Announce something new to everyone.",
            """
            [
              {"type":"email","subject":"Something new just landed 🚀","html":"<p>Hi {{name}}, we just shipped something we think you'll love.</p>"}
            ]
            """),
    };
}
