namespace MailFlows.Models;

public record DocArticle(string Slug, string Title, string Subtitle, string Category, string Icon, string BodyHtml);

public static class DocLibrary
{
    public static DocArticle? Find(string? slug) => All.FirstOrDefault(d => d.Slug == slug);
    public static int IndexOf(string slug) => All.FindIndex(d => d.Slug == slug);

    // Sidebar / index order
    public static readonly string[] Categories = { "Start here", "Guides", "API" };

    public static readonly List<DocArticle> All = new()
    {
        new DocArticle("quickstart", "Quickstart", "Go from signup to your first send in five steps.", "Start here", "🚀",
"""
<p class="text-stone-600 leading-relaxed">Postlys sends marketing, lifecycle and transactional email from one place. Here's the shortest path to a first send.</p>
<ol class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">1</span><b>Create a workspace.</b> Sign up — your workspace, your first list ("Subscribers") and an API key are created automatically.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">2</span><b>Add contacts.</b> Add them by hand, paste a list, or push from your site — see <a href="/guides" class="grad-text font-semibold">the connection guides</a>.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">3</span><b>Write a campaign.</b> Open <b>Campaigns → New</b>, set a subject and pick a list.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">4</span><b>Preview.</b> Use <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">{{name}}</code> to personalise; the preview updates live.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">5</span><b>Send.</b> Save the draft, then hit <b>Send</b> — Postlys paces delivery to your subscribed contacts.</li>
</ol>
<div class="mt-5 rounded-xl bg-amber-50 border border-amber-200 px-4 py-3 text-sm text-amber-800"><b>Before a big send:</b> authenticate your sending domain so you land in the inbox. See <a href="/docs/sending-domain" class="font-semibold underline">Set up your sending domain</a>.</div>
"""),

        new DocArticle("concepts", "Core concepts", "Workspaces, contacts, lists and campaigns — the four things to know.", "Start here", "🧱",
"""
<p class="text-stone-600 leading-relaxed">Four objects make up Postlys. Once these click, everything else follows.</p>
<div class="mt-5 space-y-3">
  <div class="rounded-xl border border-stone-200 bg-white p-4"><p class="font-semibold">Workspace</p><p class="mt-1 text-sm text-stone-600">Your account. Holds your contacts, lists, campaigns and API key. Everything is scoped to it.</p></div>
  <div class="rounded-xl border border-stone-200 bg-white p-4"><p class="font-semibold">Contact</p><p class="mt-1 text-sm text-stone-600">One person — an email, an optional name, and a status (subscribed, unsubscribed, bounced). Postlys never mails the last two.</p></div>
  <div class="rounded-xl border border-stone-200 bg-white p-4"><p class="font-semibold">List</p><p class="mt-1 text-sm text-stone-600">A named group of contacts — "Customers", "Newsletter". A contact can be on many lists.</p></div>
  <div class="rounded-xl border border-stone-200 bg-white p-4"><p class="font-semibold">Campaign</p><p class="mt-1 text-sm text-stone-600">One email sent to a list. It has a subject, from-address, HTML body, and a status (draft, sent, failed).</p></div>
</div>
"""),

        new DocArticle("editing-emails", "Editing emails", "Compose with the live-preview editor and merge tags.", "Guides", "✍️",
"""
<p class="text-stone-600 leading-relaxed">The campaign editor takes HTML and shows a live preview as you type, so what you see is what sends.</p>
<ul class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="text-orange-500">•</span><span><b>Subject & from.</b> Set a clear subject and a from-address on your own domain.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">•</span><span><b>Merge tags.</b> Drop <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">{{name}}</code> or <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">{{email}}</code> anywhere — each recipient gets their own value, with a sensible fallback when a field is blank.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">•</span><span><b>Live preview.</b> The panel on the right re-renders your HTML on every keystroke.</span></li>
</ul>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">A simple, mobile-friendly body</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">&lt;h1&gt;Hi {{name}} 👋&lt;/h1&gt;
&lt;p&gt;Thanks for being with us. Here's 10% off your next order.&lt;/p&gt;
&lt;a href="https://example.com/shop"&gt;Shop now&lt;/a&gt;</pre>
</div>
<div class="mt-4 rounded-xl bg-stone-50 border border-stone-200 px-4 py-3 text-sm text-stone-600"><b>Tip:</b> Keep the width under ~600px and use inline styles — some mailbox clients strip <code class="text-xs bg-white px-1.5 py-0.5 rounded">&lt;style&gt;</code> blocks.</div>
"""),

        new DocArticle("sending-domain", "Set up your sending domain", "Authenticate SPF & DKIM so mailbox providers trust you.", "Guides", "🌐",
"""
<p class="text-stone-600 leading-relaxed">Authentication tells Gmail, Outlook and the rest that you're allowed to send as your domain. Without it, your mail is far more likely to land in spam.</p>
<ol class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">1</span><b>Pick a from-address</b> on a domain you control, e.g. <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">hello@yourbrand.com</code>.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">2</span><b>Add an SPF record</b> — a TXT record authorising your relay to send for the domain.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">3</span><b>Add DKIM</b> — a public key as a TXT record so each message carries a verifiable signature.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">4</span><b>Verify</b> and wait for DNS to propagate (minutes to a few hours).</li>
</ol>
<div class="mt-5 rounded-xl bg-amber-50 border border-amber-200 px-4 py-3 text-sm text-amber-800"><b>Later:</b> add a DMARC policy once SPF and DKIM pass, to tell providers what to do with mail that fails both.</div>
"""),

        new DocArticle("inbox-placement", "Improve inbox placement", "A short deliverability checklist to stay out of spam.", "Guides", "📬",
"""
<p class="text-stone-600 leading-relaxed">Deliverability is reputation. These basics keep yours healthy:</p>
<ul class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="text-orange-500">✓</span><span><b>Authenticate your domain</b> (SPF + DKIM). The single biggest lever — see <a href="/docs/sending-domain" class="grad-text font-semibold">the domain guide</a>.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">✓</span><span><b>Mail only people who opted in.</b> Postlys auto-skips unsubscribed and bounced contacts.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">✓</span><span><b>Warm up new domains</b> by ramping volume over a week or two.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">✓</span><span><b>Keep lists clean.</b> Remove hard bounces and long-inactive addresses.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">✓</span><span><b>Make unsubscribing easy.</b> A one-click opt-out beats a spam complaint every time.</span></li>
</ul>
"""),

        new DocArticle("transactional", "Send transactional email", "Receipts, resets and confirmations straight from your code.", "Guides", "🧾",
"""
<p class="text-stone-600 leading-relaxed">Transactional mail is triggered by an action — an order, a password reset — and goes to one person. Send it from your backend with the same API key.</p>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Trigger a one-off send</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">curl https://app.postlys.com/api/v1/send \
  -H "X-Api-Key: pl_live_xxx" \
  -d to=jane@acme.com \
  -d subject="Your receipt" \
  -d html="&lt;p&gt;Thanks for your order!&lt;/p&gt;"</pre>
</div>
<div class="mt-4 rounded-xl bg-stone-50 border border-stone-200 px-4 py-3 text-sm text-stone-600">Full language snippets live in the <a href="/guides" class="grad-text font-semibold">connection guides</a> (.NET, PHP, Node, Python).</div>
"""),

        new DocArticle("lists-contacts", "Lists & contacts", "Organise subscribers and keep your lists clean.", "Guides", "🗂️",
"""
<p class="text-stone-600 leading-relaxed">Lists are how you decide who gets what. A contact can belong to several.</p>
<ul class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="text-orange-500">•</span><span><b>Create lists</b> in <b>Contacts</b> — e.g. "Customers", "Newsletter", "VIP".</span></li>
  <li class="flex gap-3"><span class="text-orange-500">•</span><span><b>Add contacts</b> one at a time, by bulk paste, or via the API with a <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">list</code> field.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">•</span><span><b>Statuses are respected automatically</b> — unsubscribed and bounced contacts are never mailed.</span></li>
</ul>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Add to a specific list via the API</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">curl https://app.postlys.com/api/v1/contacts \
  -H "X-Api-Key: pl_live_xxx" \
  -d email=jane@acme.com -d name="Jane" -d list="VIP"</pre>
</div>
"""),

        new DocArticle("api-introduction", "API introduction", "Base URL, authentication and request formats.", "API", "⚙️",
"""
<p class="text-stone-600 leading-relaxed">One base URL, one key. Every request is authenticated with your workspace API key in a header.</p>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-5 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500 flex items-center justify-between"><span>Base URL</span><code class="text-stone-700">https://app.postlys.com/api/v1</code></div>
  <div class="px-5 py-3 text-sm text-stone-600 bg-white">Send your key on every request:<br><code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded mt-1 inline-block">X-Api-Key: pl_live_xxx</code></div>
</div>
<ul class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="text-orange-500">•</span><span><b>Form or JSON.</b> Endpoints accept both <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">application/x-www-form-urlencoded</code> and <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">application/json</code>.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">•</span><span><b>Responses are JSON.</b> Success returns <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">{ "ok": true, … }</code>; errors return a <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">4xx</code> with a message.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">•</span><span><b>Verify your key</b> any time with <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">GET /api/v1/ping</code>.</span></li>
</ul>
"""),

        new DocArticle("api-reference", "API reference", "Every endpoint, its parameters and responses.", "API", "📘",
"""
<p class="text-stone-600 leading-relaxed">All endpoints are relative to <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">https://app.postlys.com/api/v1</code> and take your key in <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">X-Api-Key</code>.</p>
<div class="mt-5 space-y-4">
  <div class="rounded-2xl overflow-hidden border border-stone-200 bg-white">
    <div class="px-5 py-3 border-b border-stone-100 flex items-center gap-3"><span class="text-[11px] font-bold text-emerald-600 bg-emerald-50 px-1.5 py-0.5 rounded">POST</span><code class="text-stone-700 text-sm">/contacts</code></div>
    <div class="px-5 py-3 text-sm text-stone-600">Add one contact. Params: <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">email</code> (required), <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">name</code>, <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">list</code>.</div>
  </div>
  <div class="rounded-2xl overflow-hidden border border-stone-200 bg-white">
    <div class="px-5 py-3 border-b border-stone-100 flex items-center gap-3"><span class="text-[11px] font-bold text-emerald-600 bg-emerald-50 px-1.5 py-0.5 rounded">POST</span><code class="text-stone-700 text-sm">/contacts/bulk</code></div>
    <div class="px-5 py-3 text-sm text-stone-600">Add many at once. Body: a JSON array of <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">{ email, name }</code>, plus an optional <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">list</code>.</div>
  </div>
  <div class="rounded-2xl overflow-hidden border border-stone-200 bg-white">
    <div class="px-5 py-3 border-b border-stone-100 flex items-center gap-3"><span class="text-[11px] font-bold text-emerald-600 bg-emerald-50 px-1.5 py-0.5 rounded">POST</span><code class="text-stone-700 text-sm">/campaigns/{id}/send</code></div>
    <div class="px-5 py-3 text-sm text-stone-600">Trigger a saved campaign to send to its list.</div>
  </div>
  <div class="rounded-2xl overflow-hidden border border-stone-200 bg-white">
    <div class="px-5 py-3 border-b border-stone-100 flex items-center gap-3"><span class="text-[11px] font-bold text-amber-600 bg-amber-50 px-1.5 py-0.5 rounded">GET</span><code class="text-stone-700 text-sm">/ping</code></div>
    <div class="px-5 py-3 text-sm text-stone-600">Verify your API key is live. Returns <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">{ "ok": true }</code>.</div>
  </div>
</div>
"""),

        new DocArticle("webhooks", "Webhooks", "Receive a callback when events happen in your workspace.", "API", "🪝",
"""
<p class="text-stone-600 leading-relaxed">Point a URL at Postlys and we'll POST a JSON event to it whenever something happens — a send completes, a contact unsubscribes, a message bounces.</p>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Example payload</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">{
  "event": "campaign.sent",
  "campaign_id": 42,
  "sent": 1280,
  "failed": 3,
  "at": "2026-11-30T09:14:00Z"
}</pre>
</div>
<ul class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="text-orange-500">•</span><span>Respond <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">200</code> within a few seconds; we retry failures with backoff.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">•</span><span>Verify the signature header before trusting a payload.</span></li>
</ul>
"""),

        new DocArticle("changelog", "Changelog", "What's new in the Postlys API.", "API", "🗒️",
"""
<div class="space-y-5">
  <div class="flex gap-4"><div class="text-xs font-semibold text-stone-400 w-24 shrink-0 pt-0.5">Nov 2026</div><div><p class="font-semibold text-stone-800">Bulk contacts + JSON</p><p class="text-sm text-stone-600 mt-0.5"><code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">/contacts/bulk</code> added; all endpoints now accept JSON as well as form bodies.</p></div></div>
  <div class="flex gap-4"><div class="text-xs font-semibold text-stone-400 w-24 shrink-0 pt-0.5">Oct 2026</div><div><p class="font-semibold text-stone-800">Campaign send API</p><p class="text-sm text-stone-600 mt-0.5"><code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">/campaigns/{id}/send</code> lets you trigger sends from code.</p></div></div>
  <div class="flex gap-4"><div class="text-xs font-semibold text-stone-400 w-24 shrink-0 pt-0.5">Sep 2026</div><div><p class="font-semibold text-stone-800">Public API v1</p><p class="text-sm text-stone-600 mt-0.5">First release — API keys, <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">/contacts</code> and <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">/ping</code>.</p></div></div>
</div>
"""),
    };
}
