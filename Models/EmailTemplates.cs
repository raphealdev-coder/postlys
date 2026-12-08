using System.Text.Json;

namespace MailFlows.Models;

/// <summary>A starter design for the drag-and-drop email editor. <see cref="Design"/> is the block model
/// (settings + blocks) the editor loads; the gallery renders a live mini-preview from it, so no thumbnails needed.</summary>
public class EmailTemplate
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Blurb { get; set; } = "";
    public object Design { get; set; } = new();
}

public static class EmailTemplates
{
    private static readonly JsonSerializerOptions Camel = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    // Default page/content look shared by the starters.
    private static object Settings() => new { pageBg = "#f4f5f7", contentBg = "#ffffff", font = "Arial, Helvetica, sans-serif" };

    private static object H(string text, int size = 26, string align = "left", string color = "#231a15", int level = 1)
        => new { type = "heading", text, size, align, color, level };
    private static object T(string text, string align = "left", string color = "#55504a", int size = 15)
        => new { type = "text", text, align, color, size };
    private static object Img(string src, string align = "center", int width = 100, string href = "", string alt = "")
        => new { type = "image", src, align, width, href, alt };
    private static object Btn(string text, string href = "https://", string align = "left", string bg = "#ea580c", string color = "#ffffff", int radius = 8)
        => new { type = "button", text, href, align, bg, color, radius };
    private static object Divider(string color = "#e7e2da") => new { type = "divider", color };
    private static object Spacer(int height = 24) => new { type = "spacer", height };

    public static List<EmailTemplate> All => new()
    {
        new EmailTemplate
        {
            Id = "blank", Name = "Blank", Blurb = "A clean slate — a heading and a paragraph to build on.",
            Design = new { settings = Settings(), blocks = new object[]
            {
                H("Hi {{name}} 👋"),
                T("Start writing your email here. Click any block to edit it, or add new blocks from the left."),
            }}
        },
        new EmailTemplate
        {
            Id = "welcome", Name = "Welcome", Blurb = "Greet new subscribers and point them somewhere useful.",
            Design = new { settings = Settings(), blocks = new object[]
            {
                H("Welcome aboard, {{name}} 🎉", 28, "center"),
                T("We're so glad you're here. You'll get our best tips, new arrivals and the occasional treat — straight to your inbox.", "center"),
                Spacer(8),
                Btn("Start exploring", "https://", "center"),
                Spacer(16),
                Divider(),
                T("Questions? Just reply to this email — a real person reads every one.", "center", "#9a938a", 13),
            }}
        },
        new EmailTemplate
        {
            Id = "newsletter", Name = "Newsletter", Blurb = "A monthly update with a feature image and a read-more link.",
            Design = new { settings = Settings(), blocks = new object[]
            {
                H("The Monthly, from {{name}}'s inbox", 24),
                T("Here's what we've been up to this month — a quick roundup you can skim in a minute."),
                Img("https://images.unsplash.com/photo-1522202176988-66273c2fd55f?w=1040&h=480&fit=crop"),
                H("This month's highlight", 19, "left", "#231a15", 2),
                T("A short paragraph about the thing you most want people to notice. Keep it to two or three sentences so it stays scannable."),
                Btn("Read the full story", "https://"),
                Spacer(20),
                Divider(),
                T("You're getting this because you subscribed. Thanks for reading.", "left", "#9a938a", 13),
            }}
        },
        new EmailTemplate
        {
            Id = "promotion", Name = "Sale / Promo", Blurb = "A bold offer with a big button — built to convert.",
            Design = new { settings = new { pageBg = "#2a1206", contentBg = "#ffffff", font = "Arial, Helvetica, sans-serif" }, blocks = new object[]
            {
                H("25% OFF — this weekend only", 30, "center", "#c2410c"),
                T("Hey {{name}}, our biggest sale of the season is on. Use code <b>WEEKEND25</b> at checkout.", "center", "#55504a", 16),
                Img("https://images.unsplash.com/photo-1483985988355-763728e1935b?w=1040&h=520&fit=crop"),
                Spacer(8),
                Btn("Shop the sale →", "https://", "center", "#ea580c", "#ffffff", 10),
                Spacer(16),
                T("Ends Sunday at midnight. Discount applies to full-price items only.", "center", "#9a938a", 12),
            }}
        },
        new EmailTemplate
        {
            Id = "announcement", Name = "Announcement", Blurb = "Share news in a short, focused message.",
            Design = new { settings = Settings(), blocks = new object[]
            {
                H("Something new is here 🚀", 27, "center"),
                T("{{name}}, we've just launched something we think you'll love. Here's the short version — tap below for the details.", "center"),
                Spacer(8),
                Btn("See what's new", "https://", "center"),
            }}
        },
    };

    /// <summary>The templates serialized as a JS-ready JSON array (camelCase) for the editor page.</summary>
    public static string Json() => JsonSerializer.Serialize(All, Camel);
}
