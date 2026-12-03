namespace MailFlows.Models;

public record Feat(string Icon, string Title, string Desc);

public record ProductPage(
    string Slug, string NavLabel, string Group, string Eyebrow,
    string TitleLead, string TitleHi, string Subtitle,
    Feat[] Features,
    string HiEyebrow, string HiTitle, string HiBody,
    string? Code = null, string[]? HiPoints = null,
    (string, string)[]? Stats = null);

public static class ProductPages
{
    public static ProductPage? Find(string? slug) => All.FirstOrDefault(p => p.Slug == slug);
    public static IEnumerable<ProductPage> InGroup(string g) => All.Where(p => p.Group == g);

    public static readonly List<ProductPage> All = new()
    {
        // ─────────────── Use cases ───────────────
        new ProductPage("marketing-email", "Marketing email", "Use cases", "Marketing email",
            "Campaigns people", "actually open",
            "Newsletters, launches and promos — composed in minutes, sent to exactly the right segment, and measured by what they drive.",
            new[] {
                new Feat("users","Audience segments","Target by list, source or signup date so the right people get the right message."),
                new Feat("pen","Live-preview editor","Write HTML and watch it render on every keystroke — no surprises in the inbox."),
                new Feat("send","Scheduled broadcasts","Queue a send now or for later; Postlys paces delivery for you."),
                new Feat("tag","Merge tags","Personalise with {{name}} and {{email}} — each recipient gets their own."),
                new Feat("chart","Opens & clicks","See delivered, opened and clicked per campaign as it goes out."),
                new Feat("shuffle","A/B subjects","Test two subject lines and let the winner send to the rest. (Coming soon)"),
            },
            "Compose", "From blank page to broadcast in minutes",
            "Pick a list, write your email, hit send. The editor shows a live preview, merge tags personalise every message, and Postlys handles pacing and suppression behind the scenes.",
            HiPoints: new[]{ "Segment by list, source or signup date","Personalise with merge tags","Delivered, opened and clicked, per send" },
            Stats: new[]{ ("41%","avg open rate"),("99.8%","deliverability"),("< 5 min","to first broadcast") }),

        new ProductPage("product-email", "Product email", "Use cases", "Product email",
            "Email that moves with", "your product",
            "Onboarding, trials, usage nudges and renewals — triggered by what each user actually does, straight from your app.",
            new[] {
                new Feat("zap","Event-triggered","Fire an email the moment a user signs up, upgrades or goes quiet."),
                new Feat("rocket","Onboarding flows","Welcome and activate new users with a sequence that runs itself."),
                new Feat("clock","Trial & renewal nudges","Reach people at exactly the right moment in their lifecycle."),
                new Feat("users","User-level targeting","Send to one person or a cohort — scoped to your own data."),
                new Feat("plug","One call from your app","POST an event with your API key; Postlys takes it from there."),
                new Feat("pen","Feels hand-written","Plain, personal messages that don't look like a blast."),
            },
            "Triggered", "Driven by real product events",
            "Your app already knows when something matters — a signup, an upgrade, an idle account. Send that event to Postlys and the right email goes out, personalised and on time.",
            Code: "POST /api/v1/contacts\nX-Api-Key: pl_live_xxx\n\n{ \"email\": \"jane@acme.com\",\n  \"name\":  \"Jane\",\n  \"list\":  \"Trial — day 0\" }\n\n→ 200 { \"ok\": true }"),

        new ProductPage("transactional-email", "Transactional email", "Use cases", "Transactional email",
            "Receipts and resets,", "in milliseconds",
            "The email your product must send — confirmations, password resets, receipts — delivered fast and reliably from one API.",
            new[] {
                new Feat("send","One API call","Send a single message with a to-address, subject and HTML. Done."),
                new Feat("file","Variables","Drop in order numbers, names and links — personalised per message."),
                new Feat("inbox","High deliverability","Authenticated, paced and suppressed so critical mail arrives."),
                new Feat("shield","Retries & suppression","Transient failures retry; bounces and complaints are held back."),
                new Feat("list","Per-message logs","Every send is logged with its result for easy debugging."),
                new Feat("key","Same key, same platform","Transactional and marketing share one key and one dashboard."),
            },
            "Send", "One endpoint for every critical email",
            "No separate service, no second integration. The same API key that grows your list also sends receipts and resets — with the deliverability safeguards built in.",
            Code: "POST /api/v1/send\nX-Api-Key: pl_live_xxx\n\n{ \"to\": \"jane@acme.com\",\n  \"subject\": \"Your receipt\",\n  \"html\": \"<p>Thanks for your order!</p>\" }\n\n→ 200 { \"ok\": true, \"id\": 90321 }"),

        new ProductPage("agents", "For agents", "Use cases", "For AI agents",
            "Let your agent", "send the email",
            "A plain REST API any coding agent or LLM tool can call. Give your assistant one key and it can grow lists and send campaigns for you.",
            new[] {
                new Feat("sparkle","Agent-friendly","A tiny, predictable API — easy for an LLM to call correctly."),
                new Feat("key","One key","Authenticate every action with a single X-Api-Key header."),
                new Feat("terminal","Form or JSON","Accepts both bodies, so any tool or SDK just works."),
                new Feat("mail","Contacts & campaigns","Add people, build a campaign and trigger a send — all over HTTP."),
                new Feat("shield","Safe by default","Suppression and pacing mean an agent can't torch your reputation."),
                new Feat("plug","Drop into any stack","Wire it into MCP tools, function-calling or your own runner."),
            },
            "Tool-ready", "Built for function-calling",
            "Expose Postlys as a tool and your agent can manage email like any other capability — add a contact, draft a campaign, send it, all with clear, idempotent endpoints.",
            Code: "// agent tool call\nmailflows.add_contact({\n  email: \"jane@acme.com\",\n  name:  \"Jane\",\n  list:  \"Subscribers\"\n})\n\n→ { ok: true, id: 1423 }"),

        // ─────────────── Features ───────────────
        new ProductPage("workflows", "Workflows", "Features", "Workflows",
            "Lifecycle workflows that", "run themselves",
            "Welcome, onboard and win back customers automatically. Set a flow once — a trigger, a wait, a branch — and let it run.",
            new[] {
                new Feat("zap","Triggers","Start a flow on signup, a tag, or a product event."),
                new Feat("clock","Delays & timers","Wait a day, a week, or until a condition is met."),
                new Feat("shuffle","Branches","Split the path on what someone did — or didn't — do."),
                new Feat("mail","Steps that send","Drop an email anywhere in the flow, personalised as always."),
                new Feat("flag","Exit conditions","Pull people out the moment they convert."),
                new Feat("users","Re-entry rules","Decide who can run a flow again, and when."),
            },
            "Automate", "A flow for every moment",
            "Map the journey once and Postlys runs it for every contact — welcome series, trial nudges, win-backs — each step firing at exactly the right time.",
            HiPoints: new[]{ "Trigger → wait → branch → send → exit","Personalised at every step","Runs for every contact, automatically" }),

        new ProductPage("deliverability", "Deliverability", "Features", "Deliverability",
            "Land in the inbox,", "every time",
            "Authentication, suppression and pacing built in — so your campaigns reach people instead of spam folders.",
            new[] {
                new Feat("globe","SPF & DKIM guidance","Authenticate your domain so mailbox providers trust you."),
                new Feat("inbox","Bounce suppression","Hard bounces are held back automatically — no manual cleanup."),
                new Feat("shield","Complaint handling","Unsubscribes and complaints are honoured instantly."),
                new Feat("send","Send pacing","Big blasts are smoothed out so you never trip a rate limit."),
                new Feat("chart","Reputation signals","Watch delivered-vs-failed trend over time."),
                new Feat("plug","Your own relay","Send through a trusted SMTP relay you control."),
            },
            "Protect", "Your sender reputation, looked after",
            "Deliverability is reputation. Postlys authenticates, suppresses the risky addresses and paces every send, so one big campaign never torches the rest.",
            HiPoints: new[]{ "SPF / DKIM / DMARC guidance","Automatic bounce & complaint suppression","Smoothed send pacing" },
            Stats: new[]{ ("99.8%","delivered"),("0","surprise rate-limits"),("SPF+DKIM","authenticated") }),

        new ProductPage("goals", "Goals", "Features", "Goals",
            "Tie every send to", "a goal",
            "Define what a conversion means — a purchase, a signup, an upgrade — and see which emails actually drove it.",
            new[] {
                new Feat("flag","Define a goal","Pick the action that matters and track it as a conversion."),
                new Feat("chart","Attribute conversions","See which campaign a conversion came from."),
                new Feat("tag","Revenue per campaign","Put a number on each send, not just opens and clicks."),
                new Feat("blocks","Funnel view","Follow people from delivered to opened to converted."),
                new Feat("users","Per-segment goals","Compare how segments convert against the same goal."),
                new Feat("file","Export","Pull the numbers out whenever you need them."),
            },
            "Measure", "Past opens, to outcomes",
            "Opens and clicks are a start — goals tell you what your email is worth. Set a conversion, and every campaign is scored by the outcomes it produced.",
            Stats: new[]{ ("+18%","trial → paid"),("$14.9k","from one broadcast"),("3.1×","ROI tracked") }),

        new ProductPage("email-editor", "Email editor", "Features", "Email editor",
            "Write beautiful email,", "fast",
            "A focused editor with a live preview and merge tags — compose, personalise and ship without fighting a builder.",
            new[] {
                new Feat("pen","Live preview","Your HTML renders as you type, exactly as it'll arrive."),
                new Feat("mail","Merge tags","{{name}} and {{email}} personalise every message."),
                new Feat("blocks","Full HTML control","Bring your own markup — no lock-in, no mystery wrappers."),
                new Feat("globe","Mobile-ready","Preview how it looks on a phone before you send."),
                new Feat("users","From & reply-to","Set the sender and reply address per campaign."),
                new Feat("send","Send or save","Ship it now or keep it as a draft for later."),
            },
            "Compose", "What you see is what sends",
            "No clunky drag-and-drop, no surprises. Write your email, personalise it with merge tags, and the live preview shows precisely what lands in the inbox.",
            HiPoints: new[]{ "Live HTML preview","Merge-tag personalisation","From / reply-to per campaign" }),

        new ProductPage("email-api", "Email API", "Features", "Email API",
            "An email API", "developers love",
            "One base URL, one key, form or JSON. Add contacts, build campaigns and trigger sends from any language in a few lines.",
            new[] {
                new Feat("terminal","One base URL","Everything under /api/v1 with your key in a header."),
                new Feat("plug","Form or JSON","Send whichever body your stack prefers — both just work."),
                new Feat("list","Contacts & bulk","Add one or thousands in a single call."),
                new Feat("webhook","Webhooks","Get a callback when a send completes or a contact changes."),
                new Feat("book","SDK snippets","Copy-paste recipes for .NET, PHP, Node and Python."),
                new Feat("key","Keys per site","Generate and revoke a key for each site you connect."),
            },
            "Build", "Plain REST, no SDK required",
            "If your tool can make an HTTP request, it can send with Postlys. Clear endpoints, predictable responses, and the same key for marketing and transactional.",
            Code: "curl https://app.postlys.com/api/v1/contacts \\\n  -H \"X-Api-Key: pl_live_xxx\" \\\n  -d email=jane@acme.com \\\n  -d name=\"Jane\" -d list=\"Customers\"\n\n→ 200 { \"ok\": true, \"id\": 1423 }"),

        new ProductPage("segmentation", "Segments", "Features", "Segments & fields",
            "Reach exactly", "the right people",
            "Tag contacts with your own fields and build dynamic segments that keep themselves up to date — then send a campaign or automation to just them.",
            new[] {
                new Feat("filter","Dynamic segments","Rules that re-evaluate every time you use them — no manual lists to maintain."),
                new Feat("tag","Custom fields","Store anything — city, plan, last order — on every contact."),
                new Feat("chart","Activity-based","Target by opens, clicks, signup date or any field you track."),
                new Feat("users","Live counts","See how many contacts match as you build the rules."),
                new Feat("shuffle","Powers automations","Trigger a flow the moment a contact enters a segment."),
                new Feat("send","One-click send","Point a campaign at a segment and send — suppressions handled."),
            },
            "Target", "Segments that keep themselves up to date",
            "Define the rules once — \"opened in the last 30 days\" and \"city is Lagos\" — and the segment always reflects who matches right now. Use it as a campaign audience or an automation trigger.",
            HiPoints: new[]{ "AND / OR rules across fields and activity","Custom fields of any type","Live matching count as you build" },
            Stats: new[]{ ("∞","custom fields"),("0","lists to maintain"),("1-click","to send to a segment") }),

        new ProductPage("signup-forms", "Signup forms", "Features", "Forms & pages",
            "Grow your list", "on autopilot",
            "Hosted landing pages and embeddable forms that turn visitors into subscribers — flowing straight into your lists, segments and automations.",
            new[] {
                new Feat("inbox","Hosted pages","A branded signup page on its own link — no website needed."),
                new Feat("blocks","Embeddable","Drop a form into any site with one snippet."),
                new Feat("shield","Double opt-in","Confirmed subscriptions for better deliverability and clean lists."),
                new Feat("tag","Custom fields","Collect more than an email — city, interests, anything."),
                new Feat("shuffle","Triggers automations","New subscribers enter your welcome flow automatically."),
                new Feat("filter","Feeds segments","Captured fields power your targeting from day one."),
            },
            "Capture", "From visitor to subscriber in one step",
            "Share a hosted page or embed a form on your site. Every submission creates a contact, sets your custom fields, and can kick off a welcome automation — with optional email confirmation.",
            HiPoints: new[]{ "Hosted page + embeddable form","Optional double opt-in confirmation","Straight into lists, segments and flows" },
            Stats: new[]{ ("1","snippet to embed"),("0","code required"),("100%","your branding") }),
    };
}
