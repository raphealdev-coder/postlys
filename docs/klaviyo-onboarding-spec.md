# Postlys Onboarding Wizard — spec (modelled on Klaviyo's account-setup flow)

> **Status: Part 1 (the wizard) BUILT + DEPLOYED (Lightsail v24, 2026-12-08, commit debae77).**
> **Priority #2 (Home recommendations rail + per-channel performance summary) BUILT + DEPLOYED (Lightsail v25,
> 2026-12-08, commit 1ca2cdf).** **Priority #3 (Personalization hub at `/personalization`) BUILT + verified
> locally (2026-12-08); awaiting deploy.** Part 2 (the full app-surface catalogue below) remains the build backlog.
> This is the implementation blueprint — we build the Postlys equivalent, not a copy of Klaviyo branding.

## Goal
A short, multi-step wizard shown **once** right after signup (before the dashboard), that collects
business profile + sender identity + channels, personalises the dashboard recommendations, and nudges
the plan choice. Each step is its own route, has a **Back** link (except the first), a progress sense,
and persists answers so a refresh/returning user resumes where they left off.

## Data model (new)
Add an `OnboardingProfile` per tenant (1:1 with the workspace), nullable fields, plus an
`OnboardingCompletedAt` timestamp on the tenant. Suggested columns:

| Field | Type | Source step |
|---|---|---|
| `PrimaryActivity` | enum/string | Step 1 — "what does your business do" |
| `BusinessType` | string | Step 1 — business type/category |
| `Focus` | string (CSV, max 3) | Step 2 — main focus |
| `Platform` | string | Step 3 — primary platform |
| `ListSizeBand` | string | Step 4 — contact count band |
| `CompanyName` | string (required) | Step 5 — already have from signup `Company`; prefill |
| `BusinessAddress` | string (multiline) | Step 5 |
| `SenderName` | string | Step 6 |
| `SenderEmail` | string (required, validated) | Step 6 |
| `Channels` | string (CSV) | Step 7 |

A middleware/filter redirects a signed-in tenant whose `OnboardingCompletedAt == null` to
`/onboarding/<first-incomplete-step>` for any dashboard route (skippable — see Plan step).

---

## Step 1 — Business category   (`/onboarding/business-category`)
**Heading:** "How would you describe your business?"

- **"What does your business primarily do?"** — single-select dropdown:
  `Sell Products` · `Sell Subscriptions` · `Sell Services` · `Serve in person` · `Share content` · `Something else`
- **"Business type"** — searchable single-select dropdown with a short description under each option:
  - `Consumer goods` — Clothes, jewelry, beauty, electronics, gifts, vehicles, home & garden, etc.
  - `Industrial goods` — Business equipment, machinery, parts, medical devices, materials, or other supplies.
  - `Food & beverage` — Food, beverage, alcohol, or tobacco products.
  - `Supplements & pharmaceuticals` — Prescription drugs, vitamins, dietary products, medication, or health supplements.
  - `Restaurant` — Restaurant, bar, coffee shop, brewery, wine vineyard, bakery, catering.
  - `General merchandise retailer` — (truncated in capture — general retail)
  - …(list continues; dropdown is scrollable + has a search box)
- **Continue** button (primary, dark).

*Postlys default for Sterlin Glams: "Sell Products" + "Consumer goods".*

## Step 2 — Business focus   (`/onboarding/business-focus`)
**Heading:** "Thanks. What's the main focus for your business right now?"
**Subtitle:** "Your answers help us recommend integrations and marketing strategies. **Select up to 3 options.**"

- **Multi-select (max 3)** pill/cards, selected state = blue outline:
  `Sell products online` · `Sell in-person` · `Sell subscriptions or memberships` · `Send news or announcements` ·
  `Sell online courses or content` · `Convert wholesale leads` · `Automate bookings or appointments` ·
  `Collect donations` · `Sell tickets to events`
- **Continue**. Back link top-left.

## Step 3 — Primary platform   (`/onboarding/platform`)
**Heading:** "Next, select your primary business platform"
**Subtitle:** "This platform connects to Postlys to share real-time transaction and customer data."

- **Single-select cards** with brand logos:
  `WooCommerce` · `Shopify` · `Wix` · `BigCommerce` · `Prestashop` · `Custom built` · `Other platform`
- **Continue** + secondary text link "**I don't use a platform**".

*For Sterlin Glams this is "Custom built" (our own .NET store).*

## Step 4 — List size   (`/onboarding/list-size`)
**Heading:** "How many contacts do you have?"
**Subtitle:** "This information will be used to personalize your account."

- **Single-select** stacked buttons:
  `I don't have contacts yet` · `Less than 1K` · `1K – 3K` · `3K – 25K` · `25K – 100K` · `100K – 500K` · `500K – 1M` · `More than 1M`
- Advances on click (no separate Continue in capture).

## Step 5 — Business name & address   (`/onboarding/mailing-address`)
**Heading:** "Add your business name and address"
**Subtitle:** "Your physical address is required to make sure your emails comply with international anti-spam laws." (ℹ️ tooltip)

- **Company name*** (required) — prefill from signup `Company`.
- **Business address** — autocomplete input ("Start typing your business address") + "**Enter your address manually**" link.
  - Klaviyo uses Google Maps autocomplete. Postlys: start with a plain manual textarea; Maps autocomplete optional later.
- **Continue**.

*This physical address becomes the CAN-SPAM footer address injected into every campaign — ties into the
existing footer address requirement.*

## Step 6 — Sender information   (`/onboarding/sender-info`)
**Heading:** "Confirm your sender information"
**Subtitle:** "This is the name and email your recipients see in their inbox."

- **Sender Name** — prefill business name (e.g. "Sterlin Glams").
- **Sender Email Address*** (required) — placeholder `name@yourbusiness.com`; inline validation "Enter a sender email address." when empty/invalid.
- **Continue**.

*Feeds the default From name/email for campaigns; should later trigger domain/sender verification (DKIM).* 

## Step 7 — Choose channels   (`/onboarding/choose-channels`)
**Heading:** "How do you want to use Postlys?"
**Subtitle:** "Select all that apply"

- **Multi-select** cards (icon + label), selected = blue outline:
  `Email` · `Text messaging` (note: availability by country) · `Social` · `WhatsApp` · `Mobile Push Notifications`
- **Continue**.

## Step 8 — Plan recommendation   (shown as modal on first dashboard load)
**Heading:** "Compare plans for {Company}"
**Subtitle:** "Here are some suggested plans, curated to fit your brand's needs."

- Three plan cards side by side, each with: price, blurb, and a ✓/✗ **feature checklist**. Example from capture:
  - **Marketing Plan** — *Recommended* badge — `$90` struck → **`$1`/month** ("$1 first-month offer"). Full feature list all ✓.
  - **Email** — **`$70`/month**. Most ✓, but ✗ Multi-channel segmentation, ✗ Multi-channel attribution.
  - **Free** — *Current plan* badge — **`$0`/month**. Limited (250 active profiles, 500 monthly sends); several ✗.
- CTAs: **Select Plan** per paid card, **Keep my current free plan**, and a **Skip for now** link.
- **Map to Postlys pricing** ($59 / $149 / $349 — see `Pricing.cshtml`), NOT Klaviyo's numbers. Reuse our plan feature matrix.

## Step 9 — Dashboard (post-onboarding landing)   (`/dashboard`)
**Heading:** "Welcome, {Company}"
- **"Recommendations built just for you"** — personalised cards driven by the onboarding answers, each with a CTA:
  - *Bring your existing subscribers in* → Import subscribers (Setup/Snooze)
  - *Grow your list with {industry} inspiration* → Sign-up form
  - *Welcome subscribers to {Company}* → Flow/automation
  - *Introduce your world of {category}* → Campaign
  - *Prepare text messaging for your customers* → Set up (Setup/Snooze)
- **Conversion metric** selector + **Business performance summary** (Total conversions, Attributed conversions, conversion rate by channel: Campaigns / Flows / Email / Push / Text / WhatsApp).
- **"Discover more"** cards (WhatsApp, push). Optional "How did you first hear about us?" survey popup.

---

## Implementation notes
- One `OnboardingController` with an action per step (GET renders, POST saves + redirects to next). Store progress in `OnboardingProfile`; compute "first incomplete step" for resume + the dashboard-gate redirect.
- Reuse the existing Tailwind look (`_AppLayout` / cream + orange theme), not Klaviyo's monochrome.
- Steps 2 & 7 are multi-select; step 2 enforces **max 3**. Steps 1,3,4 single-select. Step 5 & 6 are forms with required-field validation.
- Prefill from the signup record (`FullName`, `Company`, account email) wherever possible so the user mostly clicks through.
- "Skip for now" on the plan step must still mark onboarding complete so the gate doesn't re-trigger.
- Dashboard recommendations are data-driven off the saved answers (category → copy, platform → integration card, list size → import card).

## TODO (pending more screens from owner)
- [ ] Remaining Klaviyo screens the owner will share next.
- [ ] Exact Postlys plan-card feature matrix for Step 8.
- [ ] Decide which channels/integrations are actually wired vs "coming soon".

---

# PART 2 — Full app surface catalogue (Klaviyo nav areas, captured 2026-12-08)

> These are **not** onboarding steps — they are Klaviyo's whole left-nav feature set. Logged here so
> we can decide, area by area, what Postlys already has, what to build, and what to stub as "coming soon".
> Status column: ✅ Postlys has it · 🟡 partial · ⬜ not built · 🔜 stub/coming-soon candidate.

## Left-nav structure (Klaviyo)
`Home · Composer · Artifacts · Calendar · Campaigns · Flows · | Website (Sign-up forms, Landing pages, Customer Hub, Reviews) · Social (Auto-replies, Social content, Performance) · Customer Agent (Performance, Agent, Helpdesk) · Audience (Growth tools, Lists & segments, Profiles, Geofences, Locations, Live Events) · Content · Analytics · | Advanced: Personalization · Grow with Klaviyo: Growth strategies`
Footer: `Media & brand · Integrations · Get started for $1 · Products & usage · Notifications · Support`

### A. Home / Dashboard  (`/dashboard`) — 🟡
Covered by Step 9 above. Blocks: **Recommendations built for you** (import subscribers, grow-list sign-up form, welcome flow, intro campaign, prepare text messaging — each with Setup/Snooze/Approve/Review); **Conversion metric** selector + time period; **Pick up where you left off** (recent drafts + Create campaign); **Business performance summary** (Total conversions, Attributed conversions by channel: Campaigns/Flows/Email/Push/Text message/WhatsApp, each with conversion rate + vs-previous-period); **Discover more** cards (WhatsApp, push). Postlys has a dashboard + onboarding checklist; add the recommendations rail + performance-summary-by-channel block.

### B. Composer  (AI assistant)  — ⬜ (big; defer)
Right-hand AI chat ("Composer just got smarter") with suggested prompts: *Create a campaign for my next sale · Review my account setup and suggest what to fix first · Compare my performance to the previous 30 days · Build a segment · Find my best day and time to send.* Full-page mode at `/composer-agent`. **This is a large AI feature** — Postlys has BYO-key AI for subject/content writing; a general agent is a P2+ item. Stub or defer.

### C. Artifacts  (`/composer-agent/artifacts?tab=library`)  — ⬜
Live-updating dashboard "artifacts". Featured: **Revenue by channel, live** ($482K, +12% this month). Library ("Know your numbers"): Revenue dashboard, Ad budget pacing ($31K of $48K), Ad spend tracker (ROAS "where it pays"), Ad creative wall, Review watch (4.6★), Repeat customers (retention cohort grid), Locations ($214K map). Tabs: All / Yours / Shared with you / Library. "Create artifact". **Overlaps Postlys's existing report/dashboard pages** — treat as a dashboards gallery concept; most need ad-platform (Google/Meta) data we don't have. Defer; our Analytics already covers revenue-by-channel.

### D. Campaigns  (`/omnicampaigns`)  — ✅ (have); add quick-actions
Table: Campaign name, Type, Status, Send date, Open rate, Click rate, Active on Site. Row click → detail preview (Audience incl/excl, Subject, Preview text, Sender name/email, thumbnail) + Edit message. Top quick-action strip: **Draft with Composer · Audit my campaigns · Weekly marketing report · Monitor click rates weekly · Plan my calendar.** View library / Create folder / Create campaign. Filters: date range, Audience, Channels, Status, Tags, A/B test, Archived, conversion metric. Postlys has campaigns + archive + CSV report; could add the folder grouping + quick-action strip.

### E. Flows  (`/flows/create`)  — ✅ (automations); add gallery
"Create flow" gallery. **Ideas for {brand}**: Holiday shipping deadlines, Flows you're missing (N core flows missing), Build abandoned cart flow. **Create flow with Composer.** Search flows + channel filter. **Browse by goal**: Prevent lost sales, Nurture subscribers, Build customer loyalty, Remind people to engage, Encourage repeat interactions, Send updates and reminders (each shows flow count). Postlys has the automation builder + templates; add a goal-grouped template picker + "core flows you're missing" nudge.

### F. Website → Sign-up forms  (`/forms`)  — ⬜
Browse Templates grid (Popup / Full page / Flyout badges). Filters: Form style, Template type, Seasons & holidays, Partner created. "Create blank form". Many seasonal templates (Black Friday, Cyber Monday, Spin-to-win, Scratch card). **Postlys has no on-site form builder** — this is a real gap for list growth. Candidate build: popup/embedded sign-up form builder + hosted embed snippet.

### G. Website → Landing pages  (`/landing-pages`)  — ⬜ 🔜
"High-converting landing pages" — Klaviyo-hosted page builder, no-code, integrates with a campaign. "Create landing page". Not built in Postlys. Lower priority; stub.

### H. Website → Customer Hub  (`/customer-hub/get-started`)  — 🔜
On-site personalized hub (order tracking, recommendations, loyalty points, VIP tier). "Select a customer profile to explore." **Only supports Shopify, WooCommerce, Salesforce.** Needs a storefront integration we don't have → coming-soon.

### I. Website → Reviews  (`/reviews/dashboard`)  — 🔜
"Turn feedback into revenue" — collect/showcase reviews, AI response drafting, import from Yotpo/Okendo/Judge.me/Stamped, Google rich snippets. "Connect Shopify". Storefront-dependent → coming-soon.

### J. Social → Auto-replies  (`/social/create`)  — 🔜
Instagram comment/DM → email+SMS subscriber auto-reply. Trigger keywords, Applies to (Direct messages / Comments / Live chat), Messages (collect Email address + Confirmation), min-follower / followers-only toggles, invalid/fallback messages. "Connect Instagram". Needs Meta/IG API → coming-soon.

### K. Social → Social content  (`/social-content`)  — 🔜
Social Content Library — Instagram Reels/Posts/Stories you're tagged in + brand feed, surface top creators/trends, embed posts into email/SMS/forms. 14-day trial, connect Facebook. Coming-soon.

### L. Social → Performance  (`/social-analytics`)  — 🔜
Connect IG engagement → profile purchases → social ROI. Connect Facebook. Coming-soon.

### M. Customer Agent  (`/service`, `/kagent/onboarding`)  — 🔜
AI shopping assistant: outbound replies (email/SMS/WhatsApp) + web chat, resolve support (track orders, returns, exchanges), product Q&A/recommendations. "Fully featured for Shopify only, non-English experimental." Postlys has a concierge **live chat** on sgv2 but not here as a product; coming-soon/defer.

### N. Customer Agent → Helpdesk / Inbox  (`/inbox`)  — 🟡
Unified inbox: web chat, email, text, social in one place; ticket + order context; smart routing; predictive analytics (CLV, orders, events). "Shopify only" currently. **Postlys already shipped an Inbox** (InboxThread/InboxMessage, /inbox two-pane, inbound webhook) — ours is email-thread based. Klaviyo's is richer (multi-channel + CRM context); keep ours, note the gap.

### O. Audience → Growth tools  (`/growth-tools`)  — ⬜
Hub page linking: Create first sign-up form, Customize subscribe & preference pages, Grow list from Instagram, Set up Text messaging, Connect e-commerce platform, Integrate with Meta Ads. A launcher; build once the underlying pieces (forms, preference pages) exist. Postlys has a preference/unsubscribe center already.

### P. Audience → Lists & segments  (`/lists`)  — 🟡
Table: Name, Type (List/Segment), Members, Created, (action). Default seeded set: **Engaged (90/60/30 Days), New Subscribers** (segments) + **Preview List, Text Messaging List, Email List** (lists). Tabs: Lists & segments / Segment library. **Audit segments**, Inactive segments, Create. Postlys has Lists + Segments + RFM smart segments; could seed these default engaged-window segments on signup + add a "Segment library".

### Q. Audience → Profiles  (`/people`)  — ✅
Profiles Overview: Total profiles, Email profile counts (Active). Tabs Overview / Suppression. Search by name/email/phone. Table: Profile, Email, Phone, Profile created, Profile updated, Location. "View subscriber growth". Postlys has Contacts + profiles + suppression — equivalent exists.

### R. Audience → Geofences  (`/geofences`)  — 🔜
Virtual boundaries around store locations → trigger text/push when a customer enters. "Create a geofence." Needs mobile SDK + location → coming-soon/skip.

### R2. Audience → Locations  (`/locations`)  — 🔜
Add physical store locations to target local audiences + personalize by location. "Create location." Retail-oriented; low priority. Could be a simple CRUD if we ever do local targeting.

### R3. Audience → Live Events  (`/live-events`)  — 🔜
Promote events + drive registrations with location-based messaging. "Create an event." Coming-soon/skip.

---

## CONTENT section (Klaviyo `Content` nav group)

### T. Content → Templates  (`/templates/themed`)  — 🟡
Email template library. Tabs: **Email library / Email: saved / WhatsApp: saved.** Big grid of pre-built themed templates (Restaurant, Events, Hotel, Fitness, Back in stock, Winback, Newsletter, Blog post, Holiday…) by partner (Flowium, Arcady, Grid and Pixel, RockawayMore). Filters: Type, Seasons & holidays, Layout, Partner created. Grid/list toggle + sort. "Create". **Postlys has a builder + saved templates + default Retainful styles** — add a richer starter-template gallery (we have fewer). Build our own branded templates, don't copy theirs.

### U. Content → Universal content  (`/templates/saved-content`)  — ⬜
Reusable blocks/sections (e.g. a footer) saved once and reused across future emails. "Select a section/block in a template, click the ★ icon." Filters: Device, Content. **Postlys builder has blocks but not saved/linked "universal" blocks that update everywhere** — worth adding (a shared-block library that propagates edits). Empty state shown.

### V. Content → Catalogs / Products  (`/catalogs`)  — ✅ (have)
"Send product emails with confidence" — review/update products feeding product blocks. "Set up an integration" or "Add custom products". **Postlys already has a Products table + manual add + upsert API + product email block** — equivalent exists. Klaviyo pulls from storefront feed; ours is manual/API.

### W. Content → Coupons  (`/coupons`)  — ✅ (have)
Empty state "You have no coupons" + "Create Uploaded Coupon" (paste/upload a pool of unique codes). **Postlys already shipped CouponPool/CouponCode + `{{coupon}}` merge tag** — equivalent exists. (Klaviyo also has dynamically-generated storefront coupons; ours is uploaded-pool, matches the "Uploaded Coupon" path.)

### X. Content → Objects  (`/objects`)  — ⬜
Custom data objects (bookings, loyalty programs) with customizable properties, like profile data but for arbitrary business entities → personalize messaging, flow filters/triggers, segment on object properties. "Create object." **Advanced/custom-data feature; defer.** Overlaps our contact AttributesJson for simple cases.

### Y. Content → Automations (service-led)  (`/automations`)  — 🟡
NOTE: distinct from **Flows**. "Create personalized experiences through service and automations" — IG followers→subscribers, purchase-guiding quizzes, FAQ auto-answers. "Select a channel to get started" (Text messaging / etc.) → "Set up automations." This is the **social/service automation** entry (quizzes, IG), channel-gated. Mostly IG/SMS-dependent → partial/coming-soon. Our automations = flow-style; this quiz/IG variant is new.

---

## ANALYTICS section (Klaviyo `Analytics` nav group)

### Z. Analytics → Dashboards  (`/analytics/dashboards`)  — 🟡
List of dashboards: **Business review, Channel performance** (email+text+WhatsApp+push in one view), **Overview dashboard** (all "view only" + Created/Updated dates). "Create dashboard." **Postlys has report/analytics pages**; could add a named-dashboards list + a combined channel-performance view.

### AA. Analytics → Experiments  (`/experiments`)  — 🟡
A/B test results across Campaigns / Flows. Filters: Timeframe, Statistical significance, Channel, Winning metric, Test type, Status. Empty state "Start a campaign A/B test → Go to campaigns." **Postlys has A/B at the campaign level** (per phase-2 plan); a central Experiments results view would consolidate them.

### AB. Analytics → Metrics  (`/analytics/metrics`)  — ✅ (implicit)
Event metrics list: Active on Site, Bounced/Clicked/Dropped/Opened/Received Email, Clicked email to unsubscribe, Marked Email as Spam, Skipped Send. "Edit mapped metrics / View activity feed / Create custom metric." **Postlys tracks sends/opens/clicks/bounces/complaints via SendLog** — the data exists; a Metrics browser UI is optional.

### AC. Analytics → Benchmarks  (`/analytics/benchmarks`)  — 🔜
Compare your business vs peer group + industry. Tabs: Overview / Business performance / Campaigns / Flows / Sign-up forms. Gated: "need ≥25 emails + 25 texts over 6 months." **Needs cross-tenant aggregate data we don't have at scale** → coming-soon/skip (could do industry-static benchmarks later).

### AD. Analytics → Deliverability  (`/analytics/deliverability`)  — 🟡
Tabs: Email / Text message / WhatsApp. **Deliverability score** (Factors / Over time) + **Action Center** ("Create a Never-engaged segment" to prune, "Warm up your sending infrastructure"). Recent campaign/flow message performance (Healthy / Needs attention). **Postlys has SES bounce/complaint handling + suppression + bounce protection** — add a deliverability score summary + the never-engaged-segment action (ties to re-engagement we built).

### AE. Analytics → Custom reports  (`/analytics/reports`)  — 🟡
"Build a custom CSV report in seconds" — messages driving sales, engagement metrics, product performance. "Create custom report." **Postlys has per-campaign CSV + finance-style reports**; a generic custom-report builder is a nice-to-have.

---

## ADVANCED + footer

### AF. Personalization  (`/personalization`)  — 🟡 (strong overlap!)
**"Four decisions, made for each customer"** — Klaviyo's AI personalization hub. The 4 pillars:
1. **WHO** — send to people who'll want it, skip likely-unsubscribers. Audience optimization + **RFM segments (Champions, Loyal, At Risk, Lapsed…)**.
2. **WHAT** — show each customer the product they're most likely to buy next; next-best-product in email/text/WhatsApp; personalized copy in brand voice (Beta).
3. **WHEN** — reach each person at their best hour; **personalized send time**; best cross-sell date.
4. **CONTROL** — preview every message before send, turn any feature off, see how each model decides.
Plus **results hub**: "Revenue from Personalization $18,420 (+12.4% vs control), $4.82/recipient vs $4.29 control" + **Your next best moves** (Win back At-Risk 1,240 profiles · Turn on personalized send time · Add product picks to welcome flow). Sample-customer preview (Loyal/New/Lapsed → decided product, discount affinity, channel affinity, send time).
**POSTLYS ALREADY HAS MUCH OF THIS:** RFM smart segments (Rfm.cs), per-contact send-time optimization (SendTimeScanner/ScheduledSends), best-time insight, product blocks, AI content. We could **package these under one "Personalization" hub page** with the control-group revenue readout + next-best-moves — a strong differentiator that mostly reuses shipped features. **Good P2 candidate.**

### AG. Grow with Klaviyo → Growth strategies  (`/growth-strategies`)  — ⬜ 🔜
Education/Academy hub: "Ready to become a better marketer?" Explore Academy (external), **Recommended for you** (Enable onsite tracking 20min, Send first campaign 30min, Get started with reviews), Top resources (courses: sign-up forms, campaigns, reviews). Content/education — low priority; could be a simple static resources page. Stub.

### AH. Media & brand  (`/brand-library/brand`)  — ✅ (have)
Brand assets: **Business info, Colors (pink #E6007E shown for Sterlin Glams), Media, Styles (Primary button), Typography (Inter)**. "Edit brand." Feeds Composer + templates. **Postlys has Branding settings** (logo, primary/secondary colors, fonts, Branding.Wrap email shell) — equivalent exists; could surface as a visual "brand library" card view.

### AI. Integrations  (`/integrations`)  — 🟡
App marketplace: My apps / Approved apps / Created apps / Developer tools / Import via CSV / SFTP data transfer / Set up web tracking. Popular: **Meta Ads, Google Ads, Gorgias, Stripe, Square, Recharge, Rebuy, ViralSweep.** "Explore apps." **Postlys has Integrations (ESP keys, Retainful, etc.) + CSV import**; the marketplace concept + web-tracking setup + SFTP are additions. Web tracking (onsite tracking pixel) is the notable gap — needed for abandoned-browse/cart on a custom store.

**AI.1 — "Enable onsite tracking" wizard** (two steps: *Enable* → *Confirm*). This is the onsite-tracking-pixel install flow. Enables forms/flows to work on the site + tracks visitor browsing activity.
- **Step "Enable" — how do you want to enable onsite tracking?** two options:
  1. *Set up manually* — "You'll need access to your website's code." → shows the snippet to paste.
  2. *Integrate with your website platform* — "Automatically adds the Onsite JavaScript." Platform dropdown with icons: **Shopify, WooCommerce, BigCommerce, Wix, Square, Magento 2, Prestashop, Salesforce Commerce Cloud, Spree, Shift4Shop** (more below fold). Picking a platform drives a platform-specific install.
- **Step "Confirm" — add the onsite JS to your site.** *Step 1:* copyable snippet (the async `klaviyo.js?company_id=XXXX` loader + the `window.klaviyo` Proxy init IIFE — exactly what the user pasted), "add before `</body>`; auto-added to every page." + "Copy" button + "Learn more about onsite tracking" link. Right side: illustration of the snippet sitting before `</body>` with green ticks. *Step 2:* "Confirm onsite tracking is enabled" → **Website URL** input + **Confirm** button. If the pixel isn't detected: red banner *"Unable to detect onsite tracking… click 'Run test' to open your website in a new window…"* + **Run test** button (opens the site, re-checks).
- **Postlys build note:** per-tenant loader `pl_track.js?company_id=<tenantKey>` served from our domain, exposing `window.postlys` with `identify()` + `track()` (viewed-product, started-checkout) → feeds Live Carts + abandoned-browse automations. The tenant already has a `pl_live_…` site key (shown in the dashboard "Connect your site" strip), so reuse it as `company_id`. Needs: the JS loader + ingest endpoint, a **Set up web tracking** wizard mirroring the two steps above (Manual snippet / platform picker → Confirm with URL + detection test), and a "detected / not detected" status. Prereq for abandoned-browse (I) and several storefront flows.

### AJ. Products & usage  (`/dashboard` modal)  — ✅ (have)
Account usage meter: Composer (weekly reset), Billing period, **Profiles (1 of 250 active), Email (0 of 500 sends), Mobile ($ spend)** + a "Products" tryout list (Social Marketing, Customer Hub, Customer Agent, CDP, Personalization — each "Try for free"). **Postlys has a usage meter + /billing/usage** — equivalent exists.

### AK. Notifications  (`/` popover)  — ⬜ (trivial)
"You're up to date! You don't have any new notifications." Simple in-app notification center. Postlys could add a lightweight one; low priority.

### AL. Account menu  (bottom-left)  — ✅ (have)
Workspace switcher → Create account, What's new?, Billing, Settings, Log out, Legal. Postlys has profile/settings/billing/team — equivalent exists.

---

## Priority read (my recommendation, pending owner)
1. **Onboarding wizard** (Part 1) — the actual ask; build first.
2. ✅ **Home recommendations rail + per-channel performance summary** (A) — ties onboarding answers to action. **BUILT 2026-12-08** (personalised dismissible rec cards from the onboarding profile + a Performance card: attributed revenue / conversions / % from Postlys vs the previous 30 days + Campaigns/Automations/Direct breakdown).
3. ✅ **Personalization hub** (AF) — **BUILT 2026-12-08** at `/personalization` (nav item added). Repackages shipped features into one branded hub: WHO (RFM smart segments + live counts) · WHAT (AI email writing + catalogue) · WHEN (per-subscriber send-time optimisation + best hour/day insight) · CONTROL (preview/test-send/opt-outs). Honest results readout = **real attributed revenue** (campaign/automation, last 30d) + per-order + per-recipient — deliberately NO fabricated "vs control" uplift. Plus data-driven "Your next best moves" from RFM counts / send-time usage / catalogue. Pure surfacing — no new DB columns, no schema risk.
4. **Sign-up form builder** (F) + **Growth tools launcher** (O) + **web tracking** (AI) — the real list-growth / onsite gap, no storefront dependency.
5. **Universal content blocks** (U), **Flows goal-gallery + "core flows missing"** (E), **Campaigns quick-actions/folders** (D), **Deliverability score + never-engaged action** (AD), **named Dashboards + channel-performance view** (Z) — polish on things we already have.
6. **Seed default segments/lists** (P) on signup; richer **template gallery** (T).
7. Everything storefront/IG/ads/location-dependent (Customer Hub, Reviews, all Social, Customer Agent, Artifacts ad dashboards, Objects, Benchmarks, Geofences/Locations/Live Events, service-automations/quizzes) → **"coming soon"** stubs until we have those integrations. **Web tracking** (AI) is the one that unlocks several of these — worth prioritizing if we want abandoned-browse.

## Postlys gap summary (net-new to build vs already shipped)
**Already have (reuse/repackage):** Campaigns, Flows/automations, Profiles/Contacts, Coupons, Products+blocks, Inbox, Branding, Usage/Billing, Segments+RFM, Send-time optimization, A/B, SES deliverability, CSV reports, Account/Team/Settings.
**Net-new, no external dependency (build candidates):** Onboarding wizard · Home recommendations rail · Personalization hub page · Sign-up form builder · Growth-tools launcher · Universal content blocks · Web tracking pixel · Named dashboards/channel-performance view · Deliverability score UI · Seeded default segments · Template gallery · Notifications center.
**Coming-soon (needs storefront/IG/ads/location/cross-tenant data):** Customer Hub · Reviews · Social (auto-reply/content/performance) · Customer Agent · Objects · Benchmarks · Geofences/Locations/Live Events · Artifacts ad dashboards · service-automation quizzes.
