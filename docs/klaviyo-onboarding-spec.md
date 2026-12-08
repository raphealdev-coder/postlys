# Postlys Onboarding Wizard — spec (modelled on Klaviyo's account-setup flow)

> **Status: WORK IN PROGRESS.** Captured from Klaviyo's live `/account-setup/*` flow on 2026-12-08.
> More screens to be added as they are shared. This is the implementation blueprint — we build the
> Postlys equivalent, not a copy of Klaviyo branding.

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
