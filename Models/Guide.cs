namespace MailFlows.Models;

public record Guide(string Slug, string Title, string Subtitle, string Icon, string Category, string Meta, string BodyHtml);

public static class Brand
{
    static readonly Dictionary<string, string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        ["wordpress"] = "wordpress", ["woocommerce"] = "woocommerce", ["shopify"] = "shopify", ["zapier"] = "zapier",
        ["dotnet"] = "dotnet", ["php"] = "php", ["nodejs"] = "nodedotjs", ["node"] = "nodedotjs", ["python"] = "python",
        ["make"] = "make", ["supabase"] = "supabase", ["clerk"] = "clerk", ["framer"] = "framer", ["segment"] = "segment",
        ["webflow"] = "webflow", ["stripe"] = "stripe", ["posthog"] = "posthog", ["auth0"] = "auth0",
    };
    public static string? Logo(string? key) => key != null && Files.TryGetValue(key, out var f) ? $"/logos/{f}.svg" : null;
}

public static class GuideLibrary
{
    public static Guide? Find(string? slug) => All.FirstOrDefault(g => g.Slug == slug);
    public static int IndexOf(string slug) => All.FindIndex(g => g.Slug == slug);

    public static readonly List<Guide> All = new()
    {
        new Guide("api-key", "Get your API key", "The one key that connects every site, store and app to your workspace.", "🔑", "Start", "1 min",
"""
<p class="text-stone-600 leading-relaxed">Every workspace gets an API key the moment you sign up. It authenticates each request so contacts land in <em>your</em> account. Treat it like a password — put it in an environment variable, never in public code.</p>
<ol class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">1</span>Sign in and open <b>Connect</b> in the left menu of your dashboard.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">2</span>Copy the key that starts with <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">pl_live_…</code> — or generate a fresh one per site.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">3</span>Send it on every request in the <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">X-Api-Key</code> header.</li>
</ol>
<div class="mt-5 rounded-xl bg-amber-50 border border-amber-200 px-4 py-3 text-sm text-amber-800"><b>Tip:</b> Rotate a key anytime from <b>Connect</b>. The old one stops working immediately, so update your sites after rotating.</div>
"""),

        new Guide("wordpress", "WordPress", "Add every new WordPress user to a list automatically — no plugin required.", "🟦", "No-code", "5 min",
"""
<p class="text-stone-600 leading-relaxed">Paste one snippet into your theme and every new WordPress user flows into a Postlys list.</p>
<ol class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">1</span>In WP Admin, go to <b>Appearance → Theme File Editor</b> and open <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">functions.php</code> (or use a Code Snippets plugin).</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">2</span>Paste the snippet below and replace <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">pl_live_xxx</code> with your key.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">3</span>Save. Register a test account — it appears in your <b>Contacts</b> instantly.</li>
</ol>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">functions.php — fires on every new user</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">add_action('user_register', function ($user_id) {
  $u = get_userdata($user_id);
  wp_remote_post('https://app.postlys.com/api/v1/contacts', [
    'headers' => ['X-Api-Key' => 'pl_live_xxx'],
    'body'    => [
      'email' => $u->user_email,
      'name'  => $u->display_name,
      'list'  => 'Subscribers',
    ],
  ]);
});</pre>
</div>
<div class="mt-4 rounded-xl bg-stone-50 border border-stone-200 px-4 py-3 text-sm text-stone-600"><b>Newsletter form?</b> Point any form plugin (Contact Form 7, WPForms) to the same endpoint, or use the <a href="/guides/zapier" class="grad-text font-semibold">Zapier recipe</a>.</div>
"""),

        new Guide("woocommerce", "WooCommerce", "Sync every customer who checks out into a Customers list.", "🛒", "No-code", "5 min",
"""
<p class="text-stone-600 leading-relaxed">Follow up buyers with receipts, win-backs and offers — every WooCommerce checkout lands in your <b>Customers</b> list.</p>
<ol class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">1</span>Open <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">functions.php</code> as in the <a href="/guides/wordpress" class="grad-text font-semibold">WordPress guide</a>.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">2</span>Paste the hook below — it runs when WooCommerce creates a customer at checkout.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">3</span>Place a test order — the buyer lands in your <b>Customers</b> list.</li>
</ol>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">functions.php — on new customer</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">add_action('woocommerce_created_customer', function ($customer_id) {
  $u = get_userdata($customer_id);
  wp_remote_post('https://app.postlys.com/api/v1/contacts', [
    'headers' => ['X-Api-Key' => 'pl_live_xxx'],
    'body'    => [
      'email' => $u->user_email,
      'name'  => $u->first_name . ' ' . $u->last_name,
      'list'  => 'Customers',
    ],
  ]);
});</pre>
</div>
"""),

        new Guide("shopify", "Shopify", "Forward each new customer to Postlys with Shopify Flow or a Zap.", "🛍️", "No-code", "10 min",
"""
<p class="text-stone-600 leading-relaxed">Shopify can't post to a custom header on its own, so bridge it with <b>Shopify Flow</b> or a Zap. Both forward each new customer to Postlys.</p>
<p class="mt-5 font-semibold text-sm text-stone-800">Option A — Shopify Flow (Plus plans)</p>
<ol class="mt-2 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">1</span>Create a workflow with the trigger <b>Customer created</b>.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">2</span>Add the <b>Send HTTP request</b> action → <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">POST https://app.postlys.com/api/v1/contacts</code>.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">3</span>Header <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">X-Api-Key: pl_live_xxx</code>; JSON body with the customer's email and name.</li>
</ol>
<p class="mt-5 font-semibold text-sm text-stone-800">Option B — any plan, via Zapier</p>
<p class="mt-1 text-sm text-stone-600">Use the <a href="/guides/zapier" class="grad-text font-semibold">Zapier recipe</a> with the <b>New Customer in Shopify</b> trigger.</p>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Flow — HTTP request body (JSON)</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">{
  "email": "{{customer.email}}",
  "name":  "{{customer.firstName}} {{customer.lastName}}",
  "list":  "Customers"
}</pre>
</div>
"""),

        new Guide("zapier", "Zapier / Make", "Connect 6,000+ tools with a no-code webhook — no Postlys app needed.", "⚡", "No-code", "5 min",
"""
<p class="text-stone-600 leading-relaxed">The built-in <b>Webhooks</b> action connects Postlys to 6,000+ tools — Typeform, Stripe, Calendly, Google Sheets and more.</p>
<ol class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">1</span>Create a Zap with your trigger (new form entry, new order, new row…).</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">2</span>Add the action <b>Webhooks by Zapier → POST</b>.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">3</span>URL <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">https://app.postlys.com/api/v1/contacts</code>, header <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">X-Api-Key</code>, and map <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">email</code> / <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">name</code> / <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">list</code> from the trigger.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">4</span>Test the step and turn the Zap on. In <b>Make</b>, use the <b>HTTP → Make a request</b> module the same way.</li>
</ol>
"""),

        new Guide("dotnet", ".NET / C#", "A few lines with the built-in HttpClient.", "🟪", "Developers", "2 min",
"""
<p class="text-stone-600 leading-relaxed">Register an <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">HttpClient</code> once with the API key and call it wherever a customer is created.</p>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Program.cs / a service</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">using var http = new HttpClient();
http.DefaultRequestHeaders.Add("X-Api-Key", "pl_live_xxx");

await http.PostAsJsonAsync(
    "https://app.postlys.com/api/v1/contacts",
    new { email = customer.Email, name = customer.FullName, list = "Customers" });</pre>
</div>
<div class="mt-4 rounded-xl bg-stone-50 border border-stone-200 px-4 py-3 text-sm text-stone-600"><b>Tip:</b> Register a typed <code class="text-xs bg-white px-1.5 py-0.5 rounded">HttpClient</code> in DI and read the key from <code class="text-xs bg-white px-1.5 py-0.5 rounded">appsettings.json</code> / environment, so it's reused and never hard-coded.</div>
"""),

        new Guide("php", "PHP / Laravel", "Plain cURL anywhere, or a one-liner in Laravel.", "🐘", "Developers", "2 min",
"""
<p class="text-stone-600 leading-relaxed">Plain cURL works anywhere. In Laravel, the HTTP client is a one-liner.</p>
<div class="mt-5 grid md:grid-cols-2 gap-4">
  <div class="rounded-2xl overflow-hidden border border-stone-200">
    <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Laravel</div>
    <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">Http::withHeaders([
    'X-Api-Key' => config('services.mailflows.key'),
])->post('https://app.postlys.com/api/v1/contacts', [
    'email' => $user->email,
    'name'  => $user->name,
    'list'  => 'Customers',
]);</pre>
  </div>
  <div class="rounded-2xl overflow-hidden border border-stone-200">
    <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Plain PHP (cURL)</div>
    <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">$ch = curl_init('https://app.postlys.com/api/v1/contacts');
curl_setopt_array($ch, [
  CURLOPT_HTTPHEADER => ['X-Api-Key: pl_live_xxx'],
  CURLOPT_POSTFIELDS => http_build_query([
    'email' => $email, 'name' => $name, 'list' => 'Customers',
  ]),
  CURLOPT_RETURNTRANSFER => true,
]);
curl_exec($ch);</pre>
  </div>
</div>
"""),

        new Guide("nodejs", "Node.js / Next.js", "Native fetch — no dependency.", "🟩", "Developers", "2 min",
"""
<p class="text-stone-600 leading-relaxed">Call native <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">fetch</code> from an API route or server action.</p>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">app/api/subscribe/route.js</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">await fetch('https://app.postlys.com/api/v1/contacts', {
  method: 'POST',
  headers: {
    'Content-Type': 'application/json',
    'X-Api-Key': process.env.POSTLYS_KEY,
  },
  body: JSON.stringify({ email, name, list: 'Subscribers' }),
});</pre>
</div>
<div class="mt-4 rounded-xl bg-stone-50 border border-stone-200 px-4 py-3 text-sm text-stone-600"><b>Keep it server-side.</b> Call Postlys from a server route or action, never the browser — that would expose your key.</div>
"""),

        new Guide("python", "Python / Django", "The requests library, or a Django signal.", "🐍", "Developers", "2 min",
"""
<p class="text-stone-600 leading-relaxed">The <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">requests</code> library (or a Django <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">post_save</code> signal) gets you there in a handful of lines.</p>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Python</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">import requests, os

requests.post(
    "https://app.postlys.com/api/v1/contacts",
    headers={"X-Api-Key": os.environ["POSTLYS_KEY"]},
    json={"email": user.email, "name": user.get_full_name(), "list": "Customers"},
)</pre>
</div>
"""),

        new Guide("curl", "cURL / any client", "If your tool can make an HTTP request, it can send with Postlys.", "🧩", "Developers", "1 min",
"""
<p class="text-stone-600 leading-relaxed">The API accepts <b>both</b> form-encoded and JSON bodies, so any HTTP client works.</p>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Terminal</div>
  <pre class="bg-[#2a130c] text-orange-100 p-5 text-xs leading-relaxed font-mono overflow-x-auto">curl https://app.postlys.com/api/v1/contacts \
  -H "X-Api-Key: pl_live_xxx" \
  -d email=jane@acme.com \
  -d name="Jane Doe" \
  -d list="Customers"</pre>
</div>
<div class="mt-5 rounded-2xl overflow-hidden border border-stone-200">
  <div class="px-4 py-2.5 border-b border-stone-100 bg-white text-xs font-semibold text-stone-500">Endpoints</div>
  <div class="p-5 text-sm space-y-2.5 bg-white">
    <div class="flex items-center gap-3"><span class="text-[11px] font-bold text-emerald-600 bg-emerald-50 px-1.5 py-0.5 rounded">POST</span><code class="text-stone-700">/api/v1/contacts</code><span class="text-stone-400 text-xs">— add one contact</span></div>
    <div class="flex items-center gap-3"><span class="text-[11px] font-bold text-emerald-600 bg-emerald-50 px-1.5 py-0.5 rounded">POST</span><code class="text-stone-700">/api/v1/contacts/bulk</code><span class="text-stone-400 text-xs">— add many at once</span></div>
    <div class="flex items-center gap-3"><span class="text-[11px] font-bold text-emerald-600 bg-emerald-50 px-1.5 py-0.5 rounded">POST</span><code class="text-stone-700">/api/v1/campaigns/{id}/send</code><span class="text-stone-400 text-xs">— trigger a send</span></div>
    <div class="flex items-center gap-3"><span class="text-[11px] font-bold text-amber-600 bg-amber-50 px-1.5 py-0.5 rounded">GET</span><code class="text-stone-700">/api/v1/ping</code><span class="text-stone-400 text-xs">— verify your key</span></div>
  </div>
</div>
"""),

        new Guide("send-campaign", "Send a campaign", "Broadcast to a segment or list in a few clicks.", "✉️", "Best practices", "3 min",
"""
<p class="text-stone-600 leading-relaxed">Once contacts are flowing in, broadcasting to them takes three steps.</p>
<ol class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">1</span>Open <b>Campaigns → New campaign</b>.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">2</span>Set a subject, pick a list, and write your HTML. Use <code class="text-xs bg-stone-100 px-1.5 py-0.5 rounded">{{name}}</code> to personalise — the live preview updates as you type.</li>
  <li class="flex gap-3"><span class="shrink-0 w-6 h-6 rounded-full bg-orange-100 text-orange-700 font-bold text-xs inline-flex items-center justify-center">3</span>Save the draft, then hit <b>Send</b> on the campaigns list. Postlys paces delivery to your subscribed contacts.</li>
</ol>
<div class="mt-5 rounded-xl bg-stone-50 border border-stone-200 px-4 py-3 text-sm text-stone-600">Prefer to trigger sends from code? <code class="text-xs bg-white px-1.5 py-0.5 rounded">POST /api/v1/campaigns/{id}/send</code> does the same thing.</div>
"""),

        new Guide("deliverability", "Land in the inbox", "A short checklist to keep your mail out of spam folders.", "📬", "Best practices", "4 min",
"""
<p class="text-stone-600 leading-relaxed">A few basics keep your mail out of spam folders:</p>
<ul class="mt-5 space-y-2.5 text-sm text-stone-700">
  <li class="flex gap-3"><span class="text-orange-500">✓</span><span><b>Authenticate your domain.</b> Add the SPF and DKIM records for your sending domain so mailbox providers trust you.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">✓</span><span><b>Send from a real address</b> on your own domain, not a free Gmail/Yahoo one.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">✓</span><span><b>Only mail people who opted in.</b> Postlys skips unsubscribed and bounced contacts automatically.</span></li>
  <li class="flex gap-3"><span class="text-orange-500">✓</span><span><b>Warm up gradually.</b> Ramp volume over a week or two on a brand-new domain.</span></li>
</ul>
"""),
    };
}
