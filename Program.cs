using MailFlows.Data;
using MailFlows.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

// Npgsql: accept DateTime values without strict Kind enforcement (we store UTC everywhere).
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// ── Database — SQLite for local dev, PostgreSQL in production (AWS RDS etc.) ─────────
// Pick the provider from the connection string: a Postgres URL or "Host=..." → Npgsql, else SQLite.
var rawConn = builder.Configuration.GetConnectionString("Default")
    ?? Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? "Data Source=mailflows.db";
var (usePostgres, conn) = ResolveDb(rawConn);
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (usePostgres) o.UseNpgsql(conn);
    else o.UseSqlite(conn);
});

static (bool pg, string conn) ResolveDb(string raw)
{
    raw = raw.Trim();
    if (raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        var uri = new Uri(raw);
        var ui = uri.UserInfo.Split(':', 2);
        var db = uri.AbsolutePath.Trim('/');
        var npg = $"Host={uri.Host};Port={(uri.Port > 0 ? uri.Port : 5432)};Database={db};Username={Uri.UnescapeDataString(ui[0])};Password={Uri.UnescapeDataString(ui.Length > 1 ? ui[1] : "")};SSL Mode=Require;Trust Server Certificate=true";
        return (true, npg);
    }
    if (raw.Contains("Host=", StringComparison.OrdinalIgnoreCase)) return (true, raw);
    return (false, raw);
}

// ── Identity (customers + platform admins share the user table; roles separate them) ──
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.User.RequireUniqueEmail = true;
        o.SignIn.RequireConfirmedAccount = false;
        // Brute-force protection: lock an account for 15 min after 5 failed sign-ins.
        o.Lockout.AllowedForNewUsers = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/account/login";
    o.LogoutPath = "/account/logout";
    o.AccessDeniedPath = "/account/login";
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
});

builder.Services.AddHttpClient();
builder.Services.AddScoped<IPlatformSettings, PlatformSettingsStore>();
builder.Services.AddScoped<IEmailSender, EmailSender>();
builder.Services.AddScoped<ICampaignSender, CampaignSender>();
builder.Services.AddScoped<ISquadPayments, SquadPayments>();
builder.Services.AddSingleton<ILinkTracker, LinkTracker>();
builder.Services.AddScoped<IComplianceFooter, ComplianceFooter>();
builder.Services.AddScoped<ISuppressions, Suppressions>();
builder.Services.AddScoped<ISegmentService, SegmentService>();
builder.Services.AddSingleton<IDnsVerifier, DohDnsVerifier>();
builder.Services.AddSingleton<ISnsVerifier, SnsVerifier>();
builder.Services.AddScoped<IWebhookDispatcher, WebhookDispatcher>();
builder.Services.AddScoped<IAiSubjects, AiSubjects>();
builder.Services.AddScoped<IQuotaService, QuotaService>();
builder.Services.AddHostedService<WebhookSender>();
builder.Services.AddScoped<IAutomationEnroller, AutomationEnroller>();
builder.Services.AddHostedService<AutomationRunner>();
builder.Services.AddHostedService<CampaignScheduler>();
builder.Services.AddHostedService<AutomationTriggerScanner>();
builder.Services.AddHostedService<AbandonedCartScanner>();
builder.Services.AddHostedService<BrowseAbandonmentScanner>();
builder.Services.AddHostedService<SendTimeScanner>();
// Persist data-protection keys in the database so auth cookies survive redeploys and work across instances.
builder.Services.AddDataProtection().SetApplicationName("Postlys").PersistKeysToDbContext<AppDbContext>();
builder.Services.AddControllersWithViews();
// The drag-drop editor SPA sends the antiforgery token in this header on its API calls.
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");
// Rate-limit test sends: 5 per minute per signed-in user (falls back to IP).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("email-test", httpContext =>
    {
        var key = httpContext.User?.Identity?.Name
                  ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "anon";
        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(key,
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
    });
});

var app = builder.Build();

// ── DB create + seed (platform admin, roles, a demo tenant with an API key) ─────────
using (var scope = app.Services.CreateScope())
{
    var sp = scope.ServiceProvider;
    var db = sp.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    // EnsureCreated builds the full current schema from the model (used as-is on a fresh Postgres DB).
    // On the long-lived local SQLite dev DB, patch in later tables/columns idempotently. This block is
    // SQLite-specific syntax (AUTOINCREMENT, "ADD COLUMN", etc.), so it only runs under SQLite.
    if (db.Database.IsSqlite())
    {
    db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"PlatformSettings\" (\"Key\" TEXT NOT NULL CONSTRAINT \"PK_PlatformSettings\" PRIMARY KEY, \"Value\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"DataProtectionKeys\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_DataProtectionKeys\" PRIMARY KEY AUTOINCREMENT, \"FriendlyName\" TEXT NULL, \"Xml\" TEXT NULL);");
    db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"WorkspaceMemberships\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_WorkspaceMemberships\" PRIMARY KEY AUTOINCREMENT, \"UserId\" TEXT NOT NULL, \"TenantId\" INTEGER NOT NULL, \"Role\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_WorkspaceMemberships_UserId_TenantId\" ON \"WorkspaceMemberships\" (\"UserId\", \"TenantId\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"TeamInvites\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_TeamInvites\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Email\" TEXT NOT NULL, \"Role\" INTEGER NOT NULL, " +
        "\"Token\" TEXT NOT NULL, \"InvitedByEmail\" TEXT NOT NULL, \"Accepted\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"AspNetUsers\" ADD COLUMN \"WorkspaceRole\" INTEGER NOT NULL DEFAULT 0;"); }
    catch { /* column already exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"AspNetUsers\" ADD COLUMN \"Avatar\" BLOB NULL;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"AspNetUsers\" ADD COLUMN \"AvatarContentType\" TEXT NULL;"); } catch { /* exists */ }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"Carts\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Carts\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Email\" TEXT NOT NULL, \"Name\" TEXT NULL, \"Token\" TEXT NOT NULL, " +
        "\"RecoverUrl\" TEXT NOT NULL, \"ItemsJson\" TEXT NOT NULL, \"ItemCount\" INTEGER NOT NULL, " +
        "\"TotalMinor\" INTEGER NOT NULL, \"Currency\" TEXT NOT NULL, \"Status\" INTEGER NOT NULL, " +
        "\"CreatedAt\" TEXT NOT NULL, \"LastActivityAt\" TEXT NOT NULL, \"RecoveryEnqueuedAt\" TEXT NULL, \"RecoveredAt\" TEXT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_Carts_TenantId_Email\" ON \"Carts\" (\"TenantId\", \"Email\");"); } catch { }
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_Carts_Status_LastActivityAt\" ON \"Carts\" (\"Status\", \"LastActivityAt\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"AuditEntries\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_AuditEntries\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"UserEmail\" TEXT NOT NULL, \"Action\" TEXT NOT NULL, \"Detail\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_AuditEntries_TenantId_CreatedAt\" ON \"AuditEntries\" (\"TenantId\", \"CreatedAt\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"InboxThreads\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_InboxThreads\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"ContactEmail\" TEXT NOT NULL, \"OurAddress\" TEXT NOT NULL, \"Subject\" TEXT NOT NULL, " +
        "\"LastMessageAt\" TEXT NOT NULL, \"Unread\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_InboxThreads_TenantId_LastMessageAt\" ON \"InboxThreads\" (\"TenantId\", \"LastMessageAt\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"InboxMessages\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_InboxMessages\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"ThreadId\" INTEGER NOT NULL, \"Direction\" TEXT NOT NULL, \"BodyText\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_InboxMessages_ThreadId\" ON \"InboxMessages\" (\"ThreadId\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"Payments\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Payments\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Plan\" TEXT NOT NULL, \"Reference\" TEXT NOT NULL, " +
        "\"AmountMinor\" INTEGER NOT NULL, \"Currency\" TEXT NOT NULL, \"Status\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"Automations\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Automations\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL, \"TriggerType\" TEXT NOT NULL, " +
        "\"Status\" INTEGER NOT NULL, \"StepsJson\" TEXT NOT NULL, \"Enrolled\" INTEGER NOT NULL, " +
        "\"Sent\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"AutomationEnrollments\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_AutomationEnrollments\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"AutomationId\" INTEGER NOT NULL, \"ContactId\" INTEGER NOT NULL, " +
        "\"StepIndex\" INTEGER NOT NULL, \"NextRunAt\" TEXT NOT NULL, \"Status\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    foreach (var col in new[] { "\"AutomationId\" INTEGER NULL", "\"Token\" TEXT NULL", "\"OpenedAt\" TEXT NULL", "\"ClickedAt\" TEXT NULL" })
    { try { db.Database.ExecuteSqlRaw($"ALTER TABLE \"SendLogs\" ADD COLUMN {col};"); } catch { /* exists */ } }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"AutomationEnrollments\" ADD COLUMN \"CursorJson\" TEXT NOT NULL DEFAULT '';"); } catch { /* exists */ }
    foreach (var col in new[] { "\"DateField\" TEXT NULL", "\"DateOffsetDays\" INTEGER NOT NULL DEFAULT 0", "\"SegmentId\" INTEGER NULL" })
    { try { db.Database.ExecuteSqlRaw($"ALTER TABLE \"Automations\" ADD COLUMN {col};"); } catch { /* exists */ } }
    // Compliance: suppression list + sender identity (footer) + contact opt-out timestamp.
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"Suppressions\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Suppressions\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Email\" TEXT NOT NULL, \"Reason\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_Suppressions_TenantId_Email\" ON \"Suppressions\" (\"TenantId\", \"Email\");"); } catch { }
    foreach (var col in new[] { "\"OrgName\" TEXT NOT NULL DEFAULT ''", "\"PostalAddress\" TEXT NOT NULL DEFAULT ''",
        "\"AiProvider\" TEXT NOT NULL DEFAULT ''", "\"AiKey\" TEXT NOT NULL DEFAULT ''", "\"AiModel\" TEXT NOT NULL DEFAULT ''",
        "\"TrackingDomain\" TEXT NOT NULL DEFAULT ''", "\"TrackingDomainVerified\" INTEGER NOT NULL DEFAULT 0",
        "\"UtmTracking\" INTEGER NOT NULL DEFAULT 1", "\"UtmSource\" TEXT NOT NULL DEFAULT ''",
        "\"BrandLogoUrl\" TEXT NOT NULL DEFAULT ''", "\"BrandLogoBytes\" BLOB NULL", "\"BrandLogoType\" TEXT NOT NULL DEFAULT ''",
        "\"BrandPrimary\" TEXT NOT NULL DEFAULT '#ea580c'",
        "\"BrandSecondary\" TEXT NOT NULL DEFAULT '#1c1917'", "\"BrandEmailBg\" TEXT NOT NULL DEFAULT '#f5f5f4'",
        "\"BrandHeadingFont\" TEXT NOT NULL DEFAULT 'Helvetica, Arial, sans-serif'",
        "\"BrandBodyFont\" TEXT NOT NULL DEFAULT 'Helvetica, Arial, sans-serif'",
        "\"BrandSocialJson\" TEXT NOT NULL DEFAULT ''",
        "\"DisplayCurrency\" TEXT NOT NULL DEFAULT 'NGN'", "\"TimeZoneId\" TEXT NOT NULL DEFAULT 'Africa/Lagos'",
        "\"AttributionWindowDays\" INTEGER NOT NULL DEFAULT 7", "\"AttributeOnOpen\" INTEGER NOT NULL DEFAULT 1",
        "\"AttributeOnClick\" INTEGER NOT NULL DEFAULT 1", "\"AttributeLastTouch\" INTEGER NOT NULL DEFAULT 1",
        "\"AttributePrioritizeAutomation\" INTEGER NOT NULL DEFAULT 0",
        "\"BlockedDomainsCsv\" TEXT NOT NULL DEFAULT ''", "\"BounceProtection\" INTEGER NOT NULL DEFAULT 1",
        "\"WhatsAppNumber\" TEXT NOT NULL DEFAULT ''", "\"WhatsAppRequested\" INTEGER NOT NULL DEFAULT 0",
        "\"OnboardingCompletedAt\" TEXT NULL", "\"PixelKey\" TEXT NOT NULL DEFAULT ''" })
    { try { db.Database.ExecuteSqlRaw($"ALTER TABLE \"Tenants\" ADD COLUMN {col};"); } catch { /* exists */ } }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Contacts\" ADD COLUMN \"UnsubscribedAt\" TEXT NULL;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Contacts\" ADD COLUMN \"ConfirmToken\" TEXT NULL;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"SignupForms\" ADD COLUMN \"DoubleOptIn\" INTEGER NOT NULL DEFAULT 0;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"DesignJson\" TEXT NOT NULL DEFAULT '';"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"Preheader\" TEXT NOT NULL DEFAULT '';"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"Archived\" INTEGER NOT NULL DEFAULT 0;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"RecurInterval\" TEXT NOT NULL DEFAULT '';"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"SegmentId\" INTEGER NULL;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"ScheduledAt\" TEXT NULL;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"SendTimeOptimize\" INTEGER NOT NULL DEFAULT 0;"); } catch { /* exists */ }
    // drag-drop editor
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"UpdatedAt\" TEXT NOT NULL DEFAULT '2024-01-01 00:00:00';"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"Version\" INTEGER NOT NULL DEFAULT 1;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"UpdatedByName\" TEXT NOT NULL DEFAULT '';"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN \"UpdatedByUserId\" TEXT NULL;"); } catch { /* exists */ }
    // drag-drop editor: brand kit, template category, reuse + history + lock tables
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN \"BrandButtonBg\" TEXT NOT NULL DEFAULT '#ea580c';"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN \"BrandButtonTextColor\" TEXT NOT NULL DEFAULT '#ffffff';"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN \"BrandButtonRadius\" INTEGER NOT NULL DEFAULT 6;"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Tenants\" ADD COLUMN \"BrandFooterText\" TEXT NOT NULL DEFAULT '';"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"ContentTemplates\" ADD COLUMN \"Category\" TEXT NOT NULL DEFAULT '';"); } catch { }
    db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"SavedBlocks\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_SavedBlocks\" PRIMARY KEY AUTOINCREMENT, \"TenantId\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL, \"Kind\" TEXT NOT NULL, \"Json\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"EmailVersions\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_EmailVersions\" PRIMARY KEY AUTOINCREMENT, \"CampaignId\" INTEGER NOT NULL, \"TenantId\" INTEGER NOT NULL, \"DesignJson\" TEXT NOT NULL, \"Html\" TEXT NOT NULL, \"AuthorName\" TEXT NOT NULL, \"AuthorUserId\" TEXT NULL, \"Kind\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"EmailLocks\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_EmailLocks\" PRIMARY KEY AUTOINCREMENT, \"CampaignId\" INTEGER NOT NULL, \"TenantId\" INTEGER NOT NULL, \"UserId\" TEXT NOT NULL, \"UserName\" TEXT NOT NULL, \"HeartbeatAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"MediaAssets\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_MediaAssets\" PRIMARY KEY AUTOINCREMENT, \"TenantId\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL, \"Folder\" TEXT NOT NULL, \"ContentType\" TEXT NOT NULL, \"Bytes\" BLOB NOT NULL, \"Width\" INTEGER NOT NULL, \"Height\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"ScheduledSends\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_ScheduledSends\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"CampaignId\" INTEGER NOT NULL, \"ToEmail\" TEXT NOT NULL, " +
        "\"Subject\" TEXT NOT NULL, \"Variant\" TEXT NULL, \"DueAt\" TEXT NOT NULL, \"Status\" TEXT NOT NULL, " +
        "\"CreatedAt\" TEXT NOT NULL, \"SentAt\" TEXT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_ScheduledSends_Status_DueAt\" ON \"ScheduledSends\" (\"Status\", \"DueAt\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"CouponPools\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_CouponPools\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"CouponCodes\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_CouponCodes\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"PoolId\" INTEGER NOT NULL, \"Code\" TEXT NOT NULL, " +
        "\"AssignedEmail\" TEXT NOT NULL, \"AssignedAt\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_CouponCodes_Tenant_Assigned\" ON \"CouponCodes\" (\"TenantId\", \"AssignedEmail\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"Products\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Products\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"ExternalId\" TEXT NOT NULL, \"Title\" TEXT NOT NULL, \"ImageUrl\" TEXT NOT NULL, " +
        "\"Price\" TEXT NOT NULL, \"Url\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_Products_TenantId\" ON \"Products\" (\"TenantId\");"); } catch { }
    foreach (var col in new[] {
        "\"IsAbTest\" INTEGER NOT NULL DEFAULT 0", "\"AbSubjectB\" TEXT NOT NULL DEFAULT ''",
        "\"AbTestPercent\" INTEGER NOT NULL DEFAULT 20", "\"AbWinnerMetric\" TEXT NOT NULL DEFAULT 'opens'",
        "\"AbTestHours\" INTEGER NOT NULL DEFAULT 4", "\"AbTestStartedAt\" TEXT NULL", "\"AbWinner\" TEXT NULL" })
    { try { db.Database.ExecuteSqlRaw($"ALTER TABLE \"Campaigns\" ADD COLUMN {col};"); } catch { /* exists */ } }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"SendLogs\" ADD COLUMN \"Variant\" TEXT NULL;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"SendLogs\" ADD COLUMN \"ClickedUrl\" TEXT NULL;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"SendLogs\" ADD COLUMN \"OpenDevice\" TEXT NULL;"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"SendLogs\" ADD COLUMN \"OpenCountry\" TEXT NULL;"); } catch { /* exists */ }
    // Custom fields + dynamic segments (targeting).
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Contacts\" ADD COLUMN \"AttributesJson\" TEXT NOT NULL DEFAULT '';"); } catch { /* exists */ }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Contacts\" ADD COLUMN \"Tags\" TEXT NOT NULL DEFAULT '';"); } catch { /* exists */ }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"ContactFields\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_ContactFields\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Key\" TEXT NOT NULL, \"Label\" TEXT NOT NULL, \"Type\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ContactFields_TenantId_Key\" ON \"ContactFields\" (\"TenantId\", \"Key\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"Segments\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Segments\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL, \"Match\" TEXT NOT NULL, \"RulesJson\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"SignupForms\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_SignupForms\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL, \"Slug\" TEXT NOT NULL, \"Headline\" TEXT NOT NULL, " +
        "\"SubText\" TEXT NOT NULL, \"ButtonText\" TEXT NOT NULL, \"SuccessMessage\" TEXT NOT NULL, \"ListId\" INTEGER NULL, " +
        "\"CollectName\" INTEGER NOT NULL, \"FieldsJson\" TEXT NOT NULL, \"Submissions\" INTEGER NOT NULL, \"Active\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_SignupForms_Slug\" ON \"SignupForms\" (\"Slug\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"Purchases\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Purchases\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Email\" TEXT NOT NULL, \"AmountMinor\" INTEGER NOT NULL, \"Currency\" TEXT NOT NULL, " +
        "\"OrderRef\" TEXT NULL, \"CampaignId\" INTEGER NULL, \"AutomationId\" INTEGER NULL, \"OccurredAt\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_Purchases_TenantId_Email\" ON \"Purchases\" (\"TenantId\", \"Email\");"); } catch { }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"Webhooks\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_Webhooks\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Url\" TEXT NOT NULL, \"Events\" TEXT NOT NULL, \"Secret\" TEXT NOT NULL, " +
        "\"Active\" INTEGER NOT NULL, \"Failures\" INTEGER NOT NULL, \"LastDeliveryAt\" TEXT NULL, \"LastStatus\" INTEGER NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"WebhookDeliveries\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_WebhookDeliveries\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"WebhookId\" INTEGER NOT NULL, \"Event\" TEXT NOT NULL, \"PayloadJson\" TEXT NOT NULL, " +
        "\"Status\" TEXT NOT NULL, \"Attempts\" INTEGER NOT NULL, \"NextAttemptAt\" TEXT NOT NULL, \"ResponseStatus\" INTEGER NULL, \"CreatedAt\" TEXT NOT NULL, \"DeliveredAt\" TEXT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"ContentTemplates\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_ContentTemplates\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Name\" TEXT NOT NULL, \"DesignJson\" TEXT NOT NULL, \"BodyHtml\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"SendingDomains\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_SendingDomains\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"Domain\" TEXT NOT NULL, \"SpfInclude\" TEXT NOT NULL, \"DkimSelector\" TEXT NOT NULL, " +
        "\"DkimPublicKey\" TEXT NOT NULL, \"DkimPrivateKey\" TEXT NOT NULL, \"SpfVerified\" INTEGER NOT NULL, " +
        "\"DkimVerified\" INTEGER NOT NULL, \"DmarcVerified\" INTEGER NOT NULL, \"LastCheckedAt\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"DemoRequests\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_DemoRequests\" PRIMARY KEY AUTOINCREMENT, " +
        "\"Name\" TEXT NOT NULL, \"Email\" TEXT NOT NULL, \"Website\" TEXT NOT NULL, \"Message\" TEXT NOT NULL, " +
        "\"Source\" TEXT NOT NULL DEFAULT '', \"Handled\" INTEGER NOT NULL DEFAULT 0, \"CreatedAt\" TEXT NOT NULL);");
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"OnboardingProfiles\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_OnboardingProfiles\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"PrimaryActivity\" TEXT NOT NULL DEFAULT '', \"BusinessType\" TEXT NOT NULL DEFAULT '', " +
        "\"Focus\" TEXT NOT NULL DEFAULT '', \"Platform\" TEXT NOT NULL DEFAULT '', \"ListSizeBand\" TEXT NOT NULL DEFAULT '', " +
        "\"CompanyName\" TEXT NOT NULL DEFAULT '', \"BusinessAddress\" TEXT NOT NULL DEFAULT '', \"SenderName\" TEXT NOT NULL DEFAULT '', " +
        "\"SenderEmail\" TEXT NOT NULL DEFAULT '', \"Channels\" TEXT NOT NULL DEFAULT '', \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_OnboardingProfiles_TenantId\" ON \"OnboardingProfiles\" (\"TenantId\");"); } catch { }
    try { db.Database.ExecuteSqlRaw("ALTER TABLE \"OnboardingProfiles\" ADD COLUMN \"DismissedRecsCsv\" TEXT NOT NULL DEFAULT '';"); } catch { /* exists */ }
    db.Database.ExecuteSqlRaw(
        "CREATE TABLE IF NOT EXISTS \"SiteEvents\" (" +
        "\"Id\" INTEGER NOT NULL CONSTRAINT \"PK_SiteEvents\" PRIMARY KEY AUTOINCREMENT, " +
        "\"TenantId\" INTEGER NOT NULL, \"VisitorId\" TEXT NOT NULL, \"Email\" TEXT NULL, " +
        "\"Type\" TEXT NOT NULL, \"Url\" TEXT NOT NULL, \"Title\" TEXT NOT NULL, \"OccurredAt\" TEXT NOT NULL);");
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_SiteEvents_TenantId_OccurredAt\" ON \"SiteEvents\" (\"TenantId\", \"OccurredAt\");"); } catch { }
    try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_Tenants_PixelKey\" ON \"Tenants\" (\"PixelKey\");"); } catch { }
    }  // end SQLite-only schema patches
    else if (db.Database.IsNpgsql())
    {
        // Prod Postgres: EnsureCreated() only builds schema on an EMPTY database, so columns added to the
        // model AFTER the DB was first created are missing. Patch them in idempotently (Postgres supports
        // ADD COLUMN IF NOT EXISTS). Add every NEW Tenant column here whenever one is added to the model,
        // or the next deploy 500s on the first Tenant query. Harmless if the column already exists.
        foreach (var col in new[] {
            // Columns from earlier sessions that may predate this DB's creation (e.g. Utm* shipped in v5 with no
            // Postgres patch path, so they're missing on prod). All IF NOT EXISTS → harmless where already present.
            "\"OrgName\" text NOT NULL DEFAULT ''", "\"PostalAddress\" text NOT NULL DEFAULT ''",
            "\"AiProvider\" text NOT NULL DEFAULT ''", "\"AiKey\" text NOT NULL DEFAULT ''", "\"AiModel\" text NOT NULL DEFAULT ''",
            "\"TrackingDomain\" text NOT NULL DEFAULT ''", "\"TrackingDomainVerified\" boolean NOT NULL DEFAULT false",
            "\"UtmTracking\" boolean NOT NULL DEFAULT true", "\"UtmSource\" text NOT NULL DEFAULT ''",
            "\"BrandLogoUrl\" text NOT NULL DEFAULT ''", "\"BrandLogoBytes\" bytea NULL", "\"BrandLogoType\" text NOT NULL DEFAULT ''",
            "\"BrandPrimary\" text NOT NULL DEFAULT '#ea580c'",
            "\"BrandSecondary\" text NOT NULL DEFAULT '#1c1917'", "\"BrandEmailBg\" text NOT NULL DEFAULT '#f5f5f4'",
            "\"BrandHeadingFont\" text NOT NULL DEFAULT 'Helvetica, Arial, sans-serif'",
            "\"BrandBodyFont\" text NOT NULL DEFAULT 'Helvetica, Arial, sans-serif'",
            "\"BrandSocialJson\" text NOT NULL DEFAULT ''",
            "\"DisplayCurrency\" text NOT NULL DEFAULT 'NGN'", "\"TimeZoneId\" text NOT NULL DEFAULT 'Africa/Lagos'",
            "\"AttributionWindowDays\" integer NOT NULL DEFAULT 7", "\"AttributeOnOpen\" boolean NOT NULL DEFAULT true",
            "\"AttributeOnClick\" boolean NOT NULL DEFAULT true", "\"AttributeLastTouch\" boolean NOT NULL DEFAULT true",
            "\"AttributePrioritizeAutomation\" boolean NOT NULL DEFAULT false",
            "\"BlockedDomainsCsv\" text NOT NULL DEFAULT ''", "\"BounceProtection\" boolean NOT NULL DEFAULT true",
            "\"WhatsAppNumber\" text NOT NULL DEFAULT ''", "\"WhatsAppRequested\" boolean NOT NULL DEFAULT false",
            "\"OnboardingCompletedAt\" timestamp NULL", "\"PixelKey\" text NOT NULL DEFAULT ''",
            "\"BrandButtonBg\" text NOT NULL DEFAULT '#ea580c'", "\"BrandButtonTextColor\" text NOT NULL DEFAULT '#ffffff'",
            "\"BrandButtonRadius\" integer NOT NULL DEFAULT 6", "\"BrandFooterText\" text NOT NULL DEFAULT ''" })
        { try { db.Database.ExecuteSqlRaw($"ALTER TABLE \"Tenants\" ADD COLUMN IF NOT EXISTS {col};"); } catch { /* exists */ } }
        // New columns on other existing tables + new tables also need patching on prod Postgres.
        try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN IF NOT EXISTS \"SendTimeOptimize\" boolean NOT NULL DEFAULT false;"); } catch { }
        // drag-drop editor: optimistic concurrency + last-edited-by
        try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN IF NOT EXISTS \"UpdatedAt\" timestamp NOT NULL DEFAULT now();"); } catch { }
        try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN IF NOT EXISTS \"Version\" integer NOT NULL DEFAULT 1;"); } catch { }
        try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN IF NOT EXISTS \"UpdatedByName\" text NOT NULL DEFAULT '';"); } catch { }
        try { db.Database.ExecuteSqlRaw("ALTER TABLE \"Campaigns\" ADD COLUMN IF NOT EXISTS \"UpdatedByUserId\" text NULL;"); } catch { }
        // drag-drop editor: template category + reuse / history / lock tables
        try { db.Database.ExecuteSqlRaw("ALTER TABLE \"ContentTemplates\" ADD COLUMN IF NOT EXISTS \"Category\" text NOT NULL DEFAULT '';"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"SavedBlocks\" (\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, \"Name\" text NOT NULL, \"Kind\" text NOT NULL, \"Json\" text NOT NULL, \"CreatedAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"EmailVersions\" (\"Id\" serial PRIMARY KEY, \"CampaignId\" integer NOT NULL, \"TenantId\" integer NOT NULL, \"DesignJson\" text NOT NULL, \"Html\" text NOT NULL, \"AuthorName\" text NOT NULL, \"AuthorUserId\" text NULL, \"Kind\" text NOT NULL, \"CreatedAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_EmailVersions_Campaign\" ON \"EmailVersions\" (\"CampaignId\", \"CreatedAt\");"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"EmailLocks\" (\"Id\" serial PRIMARY KEY, \"CampaignId\" integer NOT NULL, \"TenantId\" integer NOT NULL, \"UserId\" text NOT NULL, \"UserName\" text NOT NULL, \"HeartbeatAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_EmailLocks_Campaign\" ON \"EmailLocks\" (\"CampaignId\");"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS \"MediaAssets\" (\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, \"Name\" text NOT NULL, \"Folder\" text NOT NULL, \"ContentType\" text NOT NULL, \"Bytes\" bytea NOT NULL, \"Width\" integer NOT NULL, \"Height\" integer NOT NULL, \"CreatedAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_MediaAssets_Tenant\" ON \"MediaAssets\" (\"TenantId\", \"CreatedAt\");"); } catch { }
        try { db.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"ScheduledSends\" (" +
            "\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, \"CampaignId\" integer NOT NULL, " +
            "\"ToEmail\" text NOT NULL, \"Subject\" text NOT NULL, \"Variant\" text NULL, " +
            "\"DueAt\" timestamp NOT NULL, \"Status\" text NOT NULL, \"CreatedAt\" timestamp NOT NULL, \"SentAt\" timestamp NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_ScheduledSends_Status_DueAt\" ON \"ScheduledSends\" (\"Status\", \"DueAt\");"); } catch { }
        try { db.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"CouponPools\" (\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, \"Name\" text NOT NULL, \"CreatedAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"CouponCodes\" (\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, \"PoolId\" integer NOT NULL, \"Code\" text NOT NULL, \"AssignedEmail\" text NOT NULL, \"AssignedAt\" timestamp NULL, \"CreatedAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_CouponCodes_Tenant_Assigned\" ON \"CouponCodes\" (\"TenantId\", \"AssignedEmail\");"); } catch { }
        try { db.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"Products\" (\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, \"ExternalId\" text NOT NULL, \"Title\" text NOT NULL, \"ImageUrl\" text NOT NULL, \"Price\" text NOT NULL, \"Url\" text NOT NULL, \"CreatedAt\" timestamp NOT NULL, \"UpdatedAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_Products_TenantId\" ON \"Products\" (\"TenantId\");"); } catch { }
        try { db.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"DemoRequests\" (\"Id\" serial PRIMARY KEY, \"Name\" text NOT NULL, \"Email\" text NOT NULL, \"Website\" text NOT NULL, \"Message\" text NOT NULL, \"Source\" text NOT NULL DEFAULT '', \"Handled\" boolean NOT NULL DEFAULT false, \"CreatedAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"OnboardingProfiles\" (\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, " +
            "\"PrimaryActivity\" text NOT NULL DEFAULT '', \"BusinessType\" text NOT NULL DEFAULT '', \"Focus\" text NOT NULL DEFAULT '', " +
            "\"Platform\" text NOT NULL DEFAULT '', \"ListSizeBand\" text NOT NULL DEFAULT '', \"CompanyName\" text NOT NULL DEFAULT '', " +
            "\"BusinessAddress\" text NOT NULL DEFAULT '', \"SenderName\" text NOT NULL DEFAULT '', \"SenderEmail\" text NOT NULL DEFAULT '', " +
            "\"Channels\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL, \"UpdatedAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_OnboardingProfiles_TenantId\" ON \"OnboardingProfiles\" (\"TenantId\");"); } catch { }
        try { db.Database.ExecuteSqlRaw("ALTER TABLE \"OnboardingProfiles\" ADD COLUMN IF NOT EXISTS \"DismissedRecsCsv\" text NOT NULL DEFAULT '';"); } catch { }
        try { db.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"SiteEvents\" (\"Id\" serial PRIMARY KEY, \"TenantId\" integer NOT NULL, " +
            "\"VisitorId\" text NOT NULL, \"Email\" text NULL, \"Type\" text NOT NULL, \"Url\" text NOT NULL, " +
            "\"Title\" text NOT NULL, \"OccurredAt\" timestamp NOT NULL);"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_SiteEvents_TenantId_OccurredAt\" ON \"SiteEvents\" (\"TenantId\", \"OccurredAt\");"); } catch { }
        try { db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS \"IX_Tenants_PixelKey\" ON \"Tenants\" (\"PixelKey\");"); } catch { }
    }

    var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
    foreach (var r in new[] { "Admin", "Customer" })
        if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

    var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
    const string adminEmail = "admin@postlys.com";
    if (await users.FindByEmailAsync(adminEmail) == null)
    {
        var admin = new ApplicationUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true, FullName = "Platform Admin", IsPlatformAdmin = true };
        await users.CreateAsync(admin, "Admin!2345");
        await users.AddToRoleAsync(admin, "Admin");
    }
}

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Home/Error");

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers(); // attribute-routed API (/api/v1/*)
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
