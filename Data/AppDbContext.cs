using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MailFlows.Data;

public class AppDbContext : IdentityDbContext<ApplicationUser>, IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<ContactList> ContactLists => Set<ContactList>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<SendLog> SendLogs => Set<SendLog>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();
    public DbSet<TeamInvite> TeamInvites => Set<TeamInvite>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Automation> Automations => Set<Automation>();
    public DbSet<AutomationEnrollment> AutomationEnrollments => Set<AutomationEnrollment>();
    public DbSet<Suppression> Suppressions => Set<Suppression>();
    public DbSet<ContactField> ContactFields => Set<ContactField>();
    public DbSet<Segment> Segments => Set<Segment>();
    public DbSet<SignupForm> SignupForms => Set<SignupForm>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<InboxThread> InboxThreads => Set<InboxThread>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();
    public DbSet<SendingDomain> SendingDomains => Set<SendingDomain>();
    public DbSet<Webhook> Webhooks => Set<Webhook>();
    public DbSet<ContentTemplate> ContentTemplates => Set<ContentTemplate>();
    public DbSet<SavedBlock> SavedBlocks => Set<SavedBlock>();
    public DbSet<EmailVersion> EmailVersions => Set<EmailVersion>();
    public DbSet<EmailLock> EmailLocks => Set<EmailLock>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<WorkspaceMembership> WorkspaceMemberships => Set<WorkspaceMembership>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<ScheduledSend> ScheduledSends => Set<ScheduledSend>();
    public DbSet<CouponPool> CouponPools => Set<CouponPool>();
    public DbSet<CouponCode> CouponCodes => Set<CouponCode>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<DemoRequest> DemoRequests => Set<DemoRequest>();
    public DbSet<OnboardingProfile> OnboardingProfiles => Set<OnboardingProfile>();
    public DbSet<SiteEvent> SiteEvents => Set<SiteEvent>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<Contact>().HasIndex(c => new { c.TenantId, c.Email });
        b.Entity<Automation>().HasIndex(a => a.TenantId);
        b.Entity<AutomationEnrollment>().HasIndex(e => new { e.Status, e.NextRunAt });
        b.Entity<ApiKey>().HasIndex(k => k.Key).IsUnique();
        b.Entity<PlatformSetting>().HasKey(s => s.Key);
        b.Entity<TeamInvite>().HasIndex(i => i.Token);
        b.Entity<Payment>().HasIndex(p => p.Reference);
        b.Entity<Campaign>().HasIndex(c => c.TenantId);
        b.Entity<ContactList>().HasIndex(l => l.TenantId);
        b.Entity<Suppression>().HasIndex(s => new { s.TenantId, s.Email });
        b.Entity<ContactField>().HasIndex(f => new { f.TenantId, f.Key }).IsUnique();
        b.Entity<Segment>().HasIndex(s => s.TenantId);
        b.Entity<SignupForm>().HasIndex(f => f.Slug).IsUnique();
        b.Entity<Purchase>().HasIndex(p => new { p.TenantId, p.Email });
        b.Entity<Purchase>().HasIndex(p => new { p.TenantId, p.OrderRef });
        b.Entity<Cart>().HasIndex(c => new { c.TenantId, c.Email });
        b.Entity<Cart>().HasIndex(c => new { c.Status, c.LastActivityAt });
        b.Entity<AuditEntry>().HasIndex(a => new { a.TenantId, a.CreatedAt });
        b.Entity<InboxThread>().HasIndex(t => new { t.TenantId, t.ContactEmail });
        b.Entity<InboxThread>().HasIndex(t => new { t.TenantId, t.LastMessageAt });
        b.Entity<InboxMessage>().HasIndex(m => m.ThreadId);
        b.Entity<SendingDomain>().HasIndex(d => new { d.TenantId, d.Domain });
        b.Entity<Webhook>().HasIndex(w => w.TenantId);
        b.Entity<ContentTemplate>().HasIndex(t => t.TenantId);
        b.Entity<WorkspaceMembership>().HasIndex(m => new { m.UserId, m.TenantId }).IsUnique();
        b.Entity<WebhookDelivery>().HasIndex(x => new { x.Status, x.NextAttemptAt });
        b.Entity<OnboardingProfile>().HasIndex(o => o.TenantId).IsUnique();
        b.Entity<SiteEvent>().HasIndex(e => new { e.TenantId, e.OccurredAt });
        b.Entity<Tenant>().HasIndex(t => t.PixelKey);
    }
}
