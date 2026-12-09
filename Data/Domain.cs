using Microsoft.AspNetCore.Identity;

namespace MailFlows.Data;

/// <summary>A customer workspace (one company/account). Every piece of data below belongs to a Tenant.</summary>
public class Tenant
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Plan { get; set; } = "Free";      // Free / Starter / Growth
    public int MonthlySendLimit { get; set; } = 2000;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;
    // Sender identity for the legally-required email footer (CAN-SPAM / GDPR).
    public string OrgName { get; set; } = "";        // the name recipients know you by (falls back to Name)
    public string PostalAddress { get; set; } = "";  // a real physical mailing address, required on every send
    // AI assistant — the workspace brings its own key (Anthropic or OpenAI). Used for subject-line suggestions.
    public string AiProvider { get; set; } = "";     // "anthropic" | "openai" | ""
    public string AiKey { get; set; } = "";
    public string AiModel { get; set; } = "";        // optional override; sensible default per provider
    public bool AiEnabled => !string.IsNullOrWhiteSpace(AiProvider) && !string.IsNullOrWhiteSpace(AiKey);
    // Custom tracking domain: a CNAME (e.g. click.brand.com) → the app host, so open/click links carry the
    // customer's own domain instead of app.postlys.com (better deliverability + branding).
    public string TrackingDomain { get; set; } = "";
    public bool TrackingDomainVerified { get; set; }
    public bool TrackingReady => TrackingDomainVerified && !string.IsNullOrWhiteSpace(TrackingDomain);
    // Auto-append UTM parameters to links in campaign/automation emails (for the customer's own analytics + attribution).
    public bool UtmTracking { get; set; } = true;
    public string UtmSource { get; set; } = "";   // utm_source value; falls back to "postlys" when blank

    // --- Branding: applied to every campaign/automation email (logo header + colours + fonts + social footer). ---
    public string BrandLogoUrl { get; set; } = "";       // hosted logo URL (shown at the top of emails); set automatically when a logo is uploaded
    public byte[]? BrandLogoBytes { get; set; }          // uploaded logo, served publicly at /settings/logo/{tenantId}
    public string BrandLogoType { get; set; } = "";      // content-type of the uploaded logo
    public string BrandPrimary { get; set; } = "#ea580c"; // buttons / links / accents
    public string BrandSecondary { get; set; } = "#1c1917"; // header & footer bar
    public string BrandEmailBg { get; set; } = "#f5f5f4";  // email canvas background
    public string BrandHeadingFont { get; set; } = "Helvetica, Arial, sans-serif";
    public string BrandBodyFont { get; set; } = "Helvetica, Arial, sans-serif";
    public string BrandSocialJson { get; set; } = "";     // JSON array of {network,url}
    // --- Drag-drop editor brand kit (button + footer defaults) ---
    public string BrandButtonBg { get; set; } = "#ea580c";
    public string BrandButtonTextColor { get; set; } = "#ffffff";
    public int BrandButtonRadius { get; set; } = 6;
    public string BrandFooterText { get; set; } = "";

    // --- Currency & time zone (reporting + money formatting). ---
    public string DisplayCurrency { get; set; } = "NGN";  // ISO code used to format revenue/reports
    public string TimeZoneId { get; set; } = "Africa/Lagos"; // IANA tz for report day-boundaries & displayed times

    // --- Conversion attribution tuning (defaults mirror the old hard-coded 7-day click-beats-open rule). ---
    public int AttributionWindowDays { get; set; } = 7;
    public bool AttributeOnOpen { get; set; } = true;     // count an opened email as a touchpoint
    public bool AttributeOnClick { get; set; } = true;    // count a clicked email as a touchpoint (beats open)
    public bool AttributeLastTouch { get; set; } = true;  // true = last message in window, false = first message
    public bool AttributePrioritizeAutomation { get; set; } = false; // when both match, credit the automation

    // --- Deliverability guardrails. ---
    public string BlockedDomainsCsv { get; set; } = "";   // comma/newline list of recipient domains to never send to
    public bool BounceProtection { get; set; } = true;    // auto-suppress hard bounces & complaints (Email Health)

    // --- WhatsApp (lead/connection state; real sending is a future add-on). ---
    public string WhatsAppNumber { get; set; } = "";
    public bool WhatsAppRequested { get; set; }           // customer asked to enable WhatsApp

    // --- Onboarding wizard: set when the post-signup setup flow is finished (or skipped). Null = not done →
    //     the app gates the workspace into /onboarding until it's complete. ---
    public DateTime? OnboardingCompletedAt { get; set; }

    // --- Web-tracking pixel (onsite JS). PUBLIC key, safe to expose in the merchant's page source — it ONLY
    //     identifies the workspace to the browser beacon (/px/e). It is NOT the secret pl_live_ API key (which
    //     can send email) and must never be used for that. Generated lazily on the web-tracking setup page. ---
    public string PixelKey { get; set; } = "";
}

/// <summary>An onsite browsing event reported by the web-tracking pixel (wwwroot/js/pl.js) via the /px/e beacon.
/// Anonymous until the merchant's site calls <c>postlys.identify(email)</c>, after which the visitor id is tied to
/// a contact. Feeds the "Set up web tracking" detection check and is the foundation for abandoned-browse.</summary>
public class SiteEvent
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string VisitorId { get; set; } = "";     // first-party id the pixel keeps in the merchant site's localStorage
    public string? Email { get; set; }              // set once the site identifies the visitor
    public string Type { get; set; } = "page";      // page | identify | <custom>
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Answers collected by the post-signup onboarding wizard (1:1 with a Tenant). Nullable fields; the
/// controller computes the first incomplete step so a returning user resumes where they left off. Modelled on
/// Klaviyo's account-setup flow — see docs/klaviyo-onboarding-spec.md.</summary>
public class OnboardingProfile
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string PrimaryActivity { get; set; } = "";   // Step 1 — what the business primarily does
    public string BusinessType { get; set; } = "";       // Step 1 — category (Consumer goods, Food & beverage…)
    public string Focus { get; set; } = "";              // Step 2 — CSV, max 3
    public string Platform { get; set; } = "";           // Step 3 — WooCommerce / Shopify / Custom built…
    public string ListSizeBand { get; set; } = "";       // Step 4 — contact-count band
    public string CompanyName { get; set; } = "";        // Step 5 — prefilled from signup Company
    public string BusinessAddress { get; set; } = "";    // Step 5 — becomes the CAN-SPAM footer address
    public string SenderName { get; set; } = "";         // Step 6
    public string SenderEmail { get; set; } = "";        // Step 6
    public string Channels { get; set; } = "";           // Step 7 — CSV (Email, Text messaging, Social…)
    public string DismissedRecsCsv { get; set; } = "";   // dashboard recommendation keys the user has snoozed/dismissed
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A member's role inside a workspace. Owner = the signup account (only one, controls the team).</summary>
public enum WorkspaceRole { Owner = 0, Admin = 1, Editor = 2, Viewer = 3 }

/// <summary>Per-plan limits, prices and send caps. One source of truth for Pricing, Team seats and billing.</summary>
public static class PlanLimits
{
    public static readonly string[] All = { "Free", "Starter", "Growth", "Scale", "Business" };

    // No seat fees — team is included on every plan (generous caps, effectively unlimited).
    public static int TeamSeats(string? plan) => (plan ?? "Free").Trim().ToLowerInvariant() switch
    {
        "starter" => 25,
        "growth"  => 50,
        "scale"   => 200,
        "business"=> 1000,
        _          => 3,   // Free still gets a small team
    };
    public static bool CanHaveTeam(string? plan) => TeamSeats(plan) > 0;

    /// <summary>Subscribed-contact capacity — the metric the plan is priced on (Loops-style). Unsubscribed
    /// contacts never count. Business is effectively uncapped (contact sales).</summary>
    public static int ContactLimit(string? plan) => (plan ?? "").Trim().ToLowerInvariant() switch
    {
        "starter" => 5_000,
        "growth"  => 25_000,
        "scale"   => 100_000,
        "business"=> 1_000_000,
        _          => 1_000,   // Free
    };

    /// <summary>Monthly price in whole US dollars. 0 = free or custom (Business). Positioned a notch above
    /// Loops (which is $49 for 5,000 contacts) at each contact tier.</summary>
    public static int PriceUsd(string? plan) => (plan ?? "").Trim().ToLowerInvariant() switch
    {
        "starter" => 59,
        "growth"  => 149,
        "scale"   => 349,
        _          => 0,
    };

    /// <summary>Sends are "unlimited" on paid plans — this is the monthly FAIR-USE cap that guards against abuse
    /// (roughly 15× the contact limit; the free tier gets a small fixed allowance). Normal senders never hit it.</summary>
    public static int SendLimit(string? plan) => (plan ?? "").Trim().ToLowerInvariant() switch
    {
        "starter" => 75_000,
        "growth"  => 375_000,
        "scale"   => 1_500_000,
        "business"=> 20_000_000,
        _          => 2_000,   // Free — modest allowance
    };

    /// <summary>True when sends are marketed as "unlimited" (all paid plans; free has a fixed allowance).</summary>
    public static bool UnlimitedSends(string? plan) => IsPayable(plan);

    /// <summary>A plan a customer can pay for online (Business is contact-sales).</summary>
    public static bool IsPayable(string? plan) => PriceUsd(plan) > 0;

    /// <summary>Normalise a plan name to its canonical casing, or null if unknown.</summary>
    public static string? Canonical(string? plan) =>
        All.FirstOrDefault(p => string.Equals(p, plan, StringComparison.OrdinalIgnoreCase));

    /// <summary>Apply a plan to a tenant (sets name + send cap). Returns false for an unknown plan.</summary>
    public static bool Apply(Tenant t, string? plan)
    {
        var c = Canonical(plan);
        if (c == null) return false;
        t.Plan = c;
        t.MonthlySendLimit = SendLimit(c);
        return true;
    }
}

/// <summary>A billing transaction against the Squad gateway. Status: pending → success / failed.</summary>
public class Payment
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Plan { get; set; } = "";
    public string Reference { get; set; } = "";     // our transaction_ref sent to Squad
    public long AmountMinor { get; set; }            // kobo (NGN) or cents (USD)
    public string Currency { get; set; } = "NGN";
    public string Status { get; set; } = "pending";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum AutomationStatus { Draft = 0, Active = 1 }

/// <summary>A lifecycle automation / workflow. A trigger enrols contacts, who then flow through an ordered
/// list of steps (stored as JSON): send email, wait, add/remove from a list, exit.</summary>
public class Automation
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "Untitled automation";
    /// <summary>What enrols a contact: "contact.created", "purchase", "manual", "date" (a date custom field),
    /// or "segment" (entering a segment).</summary>
    public string TriggerType { get; set; } = "contact.created";
    public string? DateField { get; set; }       // for "date": the date custom-field key (e.g. "birthday")
    public int DateOffsetDays { get; set; }       // for "date": fire this many days BEFORE the date (0 = on the day)
    public int? SegmentId { get; set; }           // for "segment": the segment whose new members get enrolled
    public AutomationStatus Status { get; set; } = AutomationStatus.Draft;
    /// <summary>Ordered steps as JSON: [{"type":"email","subject":..,"html":..},{"type":"wait","value":2,"unit":"hours"},
    /// {"type":"listadd"|"listremove","listId":1},{"type":"exit"}].</summary>
    public string StepsJson { get; set; } = "[]";
    public int Enrolled { get; set; }   // running total of contacts enrolled
    public int Sent { get; set; }       // emails this automation has sent
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One contact's progress through an automation. The runner advances StepIndex and reschedules NextRunAt.</summary>
public class AutomationEnrollment
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int AutomationId { get; set; }
    public int ContactId { get; set; }
    public int StepIndex { get; set; }   // legacy top-level index; seeds CursorJson for old rows
    /// <summary>Tree cursor as a JSON path, e.g. [0] or [2,"yes",1]. Lets a contact sit inside a branch's
    /// sub-flow (so waits work on either path). Empty → seed from StepIndex.</summary>
    public string CursorJson { get; set; } = "";
    public DateTime NextRunAt { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "active"; // active | done | exited
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Who can do what inside a workspace, derived from role.</summary>
public static class Perm
{
    public static bool CanManageTeam(WorkspaceRole r) => r == WorkspaceRole.Owner;                 // owner only
    public static bool CanManageKeys(WorkspaceRole r) => r is WorkspaceRole.Owner or WorkspaceRole.Admin;
    public static bool CanEdit(WorkspaceRole r) => r != WorkspaceRole.Viewer;                       // contacts + campaigns writes
    public static bool CanSend(WorkspaceRole r) => r is WorkspaceRole.Owner or WorkspaceRole.Admin or WorkspaceRole.Editor;
    public static string Label(WorkspaceRole r) => r.ToString();
    public static string Blurb(WorkspaceRole r) => r switch
    {
        WorkspaceRole.Owner => "Full control, including the team and billing.",
        WorkspaceRole.Admin => "Everything except team management — includes API keys.",
        WorkspaceRole.Editor => "Create and send campaigns, manage contacts.",
        _ => "Read-only — can view but not change anything.",
    };
}

/// <summary>A login. A customer user belongs to a Tenant; a platform admin has IsPlatformAdmin=true.</summary>
public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = "";
    public int? TenantId { get; set; }
    public Tenant? Tenant { get; set; }
    public WorkspaceRole WorkspaceRole { get; set; } = WorkspaceRole.Owner;   // existing single users become owners
    public bool IsPlatformAdmin { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    // Profile picture, stored in the DB so it survives redeploys on ephemeral hosts (App Runner). Small, capped.
    public byte[]? Avatar { get; set; }
    public string? AvatarContentType { get; set; }
}

/// <summary>A user's access to a workspace. A user can belong to several and switch between them; the one
/// currently active is <see cref="ApplicationUser.TenantId"/>.</summary>
public class WorkspaceMembership
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public int TenantId { get; set; }
    public WorkspaceRole Role { get; set; } = WorkspaceRole.Owner;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A pending invitation to join a workspace. The invitee sets their password via the token link.</summary>
public class TeamInvite
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Email { get; set; } = "";
    public WorkspaceRole Role { get; set; } = WorkspaceRole.Viewer;
    public string Token { get; set; } = "";
    public string InvitedByEmail { get; set; } = "";
    public bool Accepted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ContactList
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Contact> Contacts { get; set; } = new();
}

public class Contact
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int? ListId { get; set; }
    public ContactList? List { get; set; }
    public string Email { get; set; } = "";
    public string? Name { get; set; }
    public bool Subscribed { get; set; } = true;
    public string? ConfirmToken { get; set; }        // set while awaiting double-opt-in confirmation
    public DateTime? UnsubscribedAt { get; set; }    // set when they opted out (via footer link or by hand)
    public string Source { get; set; } = "manual";  // manual / import / api
    public string AttributesJson { get; set; } = "";  // custom field values: {"city":"Lagos","plan":"gold"}
    public string Tags { get; set; } = "";            // lowercase CSV, e.g. "vip,lagos,wholesale" — for labelling + segmenting
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Tags as a trimmed list.</summary>
    public IEnumerable<string> TagList => string.IsNullOrWhiteSpace(Tags)
        ? Enumerable.Empty<string>()
        : Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>A customer's sending domain + its auth status. Postlys generates a DKIM key; the customer publishes
/// SPF / DKIM / DMARC DNS records, and a Verify check (live DNS lookup) confirms each is in place.</summary>
public class SendingDomain
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Domain { get; set; } = "";
    public string SpfInclude { get; set; } = "amazonses.com";   // the provider's SPF include
    public string DkimSelector { get; set; } = "postlys";
    public string DkimPublicKey { get; set; } = "";             // base64 SubjectPublicKeyInfo (shown in the TXT record)
    public string DkimPrivateKey { get; set; } = "";            // base64 PKCS#8 — for signing once a relay is wired
    public bool SpfVerified { get; set; }
    public bool DkimVerified { get; set; }
    public bool DmarcVerified { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool FullyVerified => SpfVerified && DkimVerified;    // DMARC is recommended, not required
}

/// <summary>A hosted/embeddable signup form. Collects subscribers into a workspace (optional list + custom
/// fields), fires the "contact.created" automation, and lives at a public URL /f/{slug}.</summary>
public class SignupForm
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";              // public URL key (globally unique)
    public string Headline { get; set; } = "Join our list";
    public string SubText { get; set; } = "Subscribe for updates, news and the occasional treat.";
    public string ButtonText { get; set; } = "Subscribe";
    public string SuccessMessage { get; set; } = "You're in! Thanks for subscribing. 🎉";
    public int? ListId { get; set; }                     // add subscribers to this list
    public bool CollectName { get; set; } = true;
    public string FieldsJson { get; set; } = "[]";       // custom field keys to collect, e.g. ["city"]
    public int Submissions { get; set; }
    public bool Active { get; set; } = true;
    public bool DoubleOptIn { get; set; }   // require the subscriber to confirm via an emailed link
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A tenant-defined custom field on contacts (e.g. "city", "plan"). Drives the contact form,
/// the segment builder and {{merge}} tags. Values live per-contact in <see cref="Contact.AttributesJson"/>.</summary>
public class ContactField
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Key { get; set; } = "";     // slug: lower-case [a-z0-9_]
    public string Label { get; set; } = "";
    public string Type { get; set; } = "text"; // text | number | date
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A saved, dynamic filter over contacts (re-evaluated every time it's used). Rules are AND/OR'd.
/// Campaigns and automations can target a segment instead of a static list.</summary>
public class Segment
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Match { get; set; } = "all";  // all = AND, any = OR
    /// <summary>Rules as JSON: [{"field":"attr:city","op":"equals","value":"Lagos"}, ...].</summary>
    public string RulesJson { get; set; } = "[]";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>An address that must not be emailed. "unsubscribe" blocks marketing only; "complaint"/"bounce"
/// block everything (including transactional). One source of truth so an API-pushed contact can't be re-mailed
/// after opting out, even on a different list.</summary>
public class Suppression
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Email { get; set; } = "";
    public string Reason { get; set; } = "unsubscribe";  // unsubscribe | complaint | bounce | manual
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A reusable email design saved to the workspace's Content library — created from the editor and
/// usable as the starting point for new campaigns.</summary>
public class ContentTemplate
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "Untitled template";
    public string DesignJson { get; set; } = "";   // the block model (editor round-trips this)
    public string BodyHtml { get; set; } = "";      // rendered preview/body
    public string Category { get; set; } = "";      // editor template-gallery category
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A reusable block/section saved from the editor's floating toolbar.</summary>
public class SavedBlock
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "block"; // block | section
    public string Json { get; set; } = "";       // serialized block/section
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A point-in-time snapshot of a campaign's design (version history).</summary>
public class EmailVersion
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public int TenantId { get; set; }
    public string DesignJson { get; set; } = "";
    public string Html { get; set; } = "";
    public string AuthorName { get; set; } = "";
    public string? AuthorUserId { get; set; }
    public string Kind { get; set; } = "manual"; // manual | auto | restore
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>An image uploaded via the editor's media library. Stored in the DB
/// (like the brand logo) since Postlys has no object storage configured; served
/// publicly at /assets/media/{id} so it loads in recipients' inboxes.</summary>
public class MediaAsset
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Folder { get; set; } = "";
    public string ContentType { get; set; } = "image/webp";
    public byte[] Bytes { get; set; } = Array.Empty<byte>();
    public int Width { get; set; }
    public int Height { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Soft edit-lock so two people don't clobber each other in the editor.</summary>
public class EmailLock
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public int TenantId { get; set; }
    public string UserId { get; set; } = "";
    public string UserName { get; set; } = "";
    public DateTime HeartbeatAt { get; set; } = DateTime.UtcNow;
}

public enum CampaignStatus { Draft = 0, Sending = 1, Sent = 2, Failed = 3, Scheduled = 4, Testing = 5 }

/// <summary>A product in the workspace's catalogue — pushed from the store (API upsert by ExternalId) or added
/// by hand. Used by the email editor's Product block to drop product cards into campaigns.</summary>
public class Product
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string ExternalId { get; set; } = "";   // store's product id (upsert key); "" for manual entries
    public string Title { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public string Price { get; set; } = "";         // display string, e.g. "₦7,950" (keeps currency formatting simple)
    public string Url { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A pool of discount codes the merchant pre-creates in their store and uploads/generates here.</summary>
/// Postlys hands out one unique unused code per recipient via the {{coupon}} merge tag.</summary>
public class CouponPool
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class CouponCode
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int PoolId { get; set; }
    public string Code { get; set; } = "";
    public string AssignedEmail { get; set; } = "";   // "" = available
    public DateTime? AssignedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One queued recipient for a send-time-optimized campaign — sent when DueAt (that contact's best
/// local hour) arrives. Processed by SendTimeScanner.</summary>
public class ScheduledSend
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int CampaignId { get; set; }
    public string ToEmail { get; set; } = "";
    public string Subject { get; set; } = "";
    public string? Variant { get; set; }
    public DateTime DueAt { get; set; }
    public string Status { get; set; } = "pending";  // pending | sent | skipped | failed
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; set; }
}

public class Campaign
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Name { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Preheader { get; set; } = "";       // inbox preview text shown after the subject
    public string FromName { get; set; } = "";
    public string FromEmail { get; set; } = "";
    public string BodyHtml { get; set; } = "";       // rendered, email-safe HTML (what we send)
    public string DesignJson { get; set; } = "";     // the block model the drag-drop editor round-trips
    public int? ListId { get; set; }
    public int? SegmentId { get; set; }              // target a dynamic segment instead of a list (takes priority)
    public ContactList? List { get; set; }
    public CampaignStatus Status { get; set; } = CampaignStatus.Draft;
    public int Recipients { get; set; }
    public int Sent { get; set; }
    public int Failed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; set; }
    public DateTime? ScheduledAt { get; set; }        // UTC send time while Status = Scheduled
    // A/B subject-line test: variant A = Subject, variant B = AbSubjectB. A % is split 50/50 for the test;
    // after the window (or a manual pick) the winning subject goes to everyone else.
    public bool Archived { get; set; }                // hidden from the default campaigns list
    public string RecurInterval { get; set; } = "";   // "" | daily | weekly | monthly — a recurring schedule
    public bool IsAbTest { get; set; }
    public string AbSubjectB { get; set; } = "";
    public int AbTestPercent { get; set; } = 20;      // share of the audience used for the test
    public string AbWinnerMetric { get; set; } = "opens"; // opens | clicks
    public int AbTestHours { get; set; } = 4;         // how long to run the test before picking a winner
    public DateTime? AbTestStartedAt { get; set; }
    public string? AbWinner { get; set; }             // "A" | "B" once decided
    public bool SendTimeOptimize { get; set; }        // send each recipient at THEIR best hour (queued per-contact)
    // --- Drag-drop editor: optimistic concurrency + "last edited by" ---
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int Version { get; set; } = 1;              // bumped each save; PUT with a stale value gets 409
    public string UpdatedByName { get; set; } = "";
    public string? UpdatedByUserId { get; set; }
}

/// <summary>A purchase reported by the customer's store (via the API), attributed to the campaign or automation
/// the contact most recently engaged with (clicked &gt; opened) within the attribution window. Powers revenue analytics.</summary>
public class Purchase
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Email { get; set; } = "";
    public long AmountMinor { get; set; }           // money in minor units (cents/kobo) — avoids decimal-in-SQLite
    public string Currency { get; set; } = "USD";
    public string? OrderRef { get; set; }            // store's order id (idempotency key)
    public int? CampaignId { get; set; }             // attributed campaign (null = direct/unattributed)
    public int? AutomationId { get; set; }           // attributed automation
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum CartStatus { Open = 0, Recovered = 1, Lost = 2 }

/// <summary>A shopper's in-progress cart, reported by the store via the API. When one sits idle past the
/// abandonment window, <see cref="MailFlows.Services.AbandonedCartScanner"/> enrols the shopper into any
/// active "cart.abandoned" automation (recovery series). Marked Recovered when a matching purchase lands.</summary>
public class Cart
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Email { get; set; } = "";
    public string? Name { get; set; }
    public string Token { get; set; } = "";          // our opaque id (idempotency + dedupe)
    public string RecoverUrl { get; set; } = "";       // store URL that restores this cart / checkout
    public string ItemsJson { get; set; } = "[]";      // [{name, qty, priceMinor}] — for display + merge tags
    public int ItemCount { get; set; }
    public long TotalMinor { get; set; }
    public string Currency { get; set; } = "USD";
    public CartStatus Status { get; set; } = CartStatus.Open;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
    public DateTime? RecoveryEnqueuedAt { get; set; }  // set once the recovery series has been triggered
    public DateTime? RecoveredAt { get; set; }
}

public class SendLog
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int CampaignId { get; set; }
    public int? AutomationId { get; set; }          // set when the send came from an automation step
    public string ToEmail { get; set; } = "";
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    // Open / click tracking: a per-send token embedded as a pixel + wrapped links.
    public string? Token { get; set; }
    public DateTime? OpenedAt { get; set; }
    public DateTime? ClickedAt { get; set; }
    public string? ClickedUrl { get; set; }   // the first link this recipient clicked (for the link-click breakdown)
    public string? OpenDevice { get; set; }    // coarse device at first open: mobile / desktop / proxy
    public string? OpenCountry { get; set; }    // 2-letter country at first open (from CF-IPCountry; prod behind Cloudflare)
    public string? Variant { get; set; }   // "A" / "B" for A/B-test sends, else null
}

/// <summary>A two-way email conversation with one contact (their replies land here via the inbound webhook; staff
/// reply from the Inbox). One thread per (tenant, contact email).</summary>
public class InboxThread
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string ContactEmail { get; set; } = "";   // the person we're talking to
    public string OurAddress { get; set; } = "";       // the workspace address they wrote to (replies come from it)
    public string Subject { get; set; } = "";
    public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;
    public bool Unread { get; set; } = true;            // a new inbound makes it unread until opened
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class InboxMessage
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int ThreadId { get; set; }
    public string Direction { get; set; } = "in";       // "in" (from the contact) | "out" (staff reply)
    public string BodyText { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>A record of a notable action in a workspace, for team accountability (who did what, when).</summary>
public class AuditEntry
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string UserEmail { get; set; } = "";   // who did it
    public string Action { get; set; } = "";       // short verb, e.g. "campaign.sent"
    public string Detail { get; set; } = "";       // human summary, e.g. "Sent \"Spring Sale\" to 1,240"
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Platform-wide key/value settings (e.g. the SMTP relay all workspaces send through). Admin-only.</summary>
public class PlatformSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>A customer webhook endpoint — Postlys POSTs a signed JSON event to Url when a subscribed event fires.</summary>
public class Webhook
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Url { get; set; } = "";
    public string Events { get; set; } = "*";        // CSV of event types, or "*" for all
    public string Secret { get; set; } = "";          // HMAC-SHA256 signing secret (whsec_…)
    public bool Active { get; set; } = true;
    public int Failures { get; set; }                  // consecutive delivery failures (auto-disables at a threshold)
    public DateTime? LastDeliveryAt { get; set; }
    public int? LastStatus { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public bool Handles(string ev) => Events.Trim() == "*"
        || Events.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(ev, StringComparer.OrdinalIgnoreCase);
}

/// <summary>A queued webhook delivery. A background worker POSTs it, retries with backoff, and gives up after a few tries.</summary>
public class WebhookDelivery
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int WebhookId { get; set; }
    public string Event { get; set; } = "";
    public string PayloadJson { get; set; } = "";
    public string Status { get; set; } = "pending";   // pending | delivered | failed
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public int? ResponseStatus { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeliveredAt { get; set; }
}

/// <summary>A per-tenant API key — how any client pushes contacts / triggers sends.</summary>
public class ApiKey
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public Tenant? Tenant { get; set; }
    public string Key { get; set; } = "";          // pl_live_xxx
    public string Label { get; set; } = "";
    public bool Revoked { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }
}

/// <summary>A sales lead captured from the public "Book a demo" page. Platform-level (not tenant-scoped);
/// shown to the admin under /admin/leads.</summary>
public class DemoRequest
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Website { get; set; } = "";
    public string Message { get; set; } = "";
    public string Source { get; set; } = "";       // utm_source or referrer, if any
    public bool Handled { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
