namespace MinifyBenchmark.Site.Components;

public sealed record Feature(string Icon, string Title, string Text, string Link);
public sealed record Metric(string Value, string Label);
public sealed record NavLink(string Label, string Href);
public sealed record PriceTier(string Name, string Blurb, int Monthly, int Yearly, string Cta, bool Featured, string[] Features);
public sealed record Faq(string Id, string Question, string Answer);
public sealed record Quote(string Text, string Name, string Role, string Initials);
public sealed record CompareRow(string Metric, string Prism, string Vendor1, string Vendor2, string Vendor3, int Percent);
public sealed record Guide(string Id, string Title, string Text, string Level, string Minutes);
public sealed record CodeTab(string Id, string Label, string File, string Intro, string Html);

/// <summary>Static copy and data for the sample site. Kept in one place so the Razor components stay about markup.</summary>
public static class SiteContent
{
    public static readonly NavLink[] Nav =
    [
        new("Platform", "/#features"), new("Developers", "/#showcase"), new("Benchmarks", "/#benchmarks"),
        new("Guides", "/guides/"), new("Pricing", "/pricing/")
    ];

    public static readonly string[] Logos = ["Acme Labs", "Northwind", "Globex", "Initech", "Umbrella", "Hooli"];

    public static readonly Metric[] Stats =
    [
        new("300+", "edge locations"), new("<5 ms", "cold start"), new("99.99%", "uptime SLA")
    ];

    public static readonly Metric[] Metrics =
    [
        new("42 ms", "median API latency worldwide"), new("11 s", "median build for a 200-route site"),
        new("2.4 M", "deploys shipped every week"), new("0", "servers for your team to patch")
    ];

    public static readonly Feature[] Features =
    [
        new("bolt", "Edge functions", "Run TypeScript, Rust or WebAssembly next to your users. Functions start in under five milliseconds and scale to zero when idle, so you only pay for requests served.", "Explore the runtime"),
        new("database", "Managed Postgres", "Serverless Postgres with instant branching, point-in-time recovery and built-in connection pooling. Create a copy of production for every pull request in seconds.", "Read the database guide"),
        new("git", "Deploy from Git", "Connect a repository and every push builds, tests and ships. Roll back to any previous deployment with a single click or a single CLI command.", "See the Git workflow"),
        new("eye", "Observability", "Logs, metrics and distributed traces in one place. Ingest OpenTelemetry directly and follow a request from the edge to the database without stitching tools together.", "Set up tracing"),
        new("shield", "Security by default", "Automatic TLS, DDoS protection and a web application firewall are included on every plan. Secrets are encrypted per environment and never baked into images.", "Review the security model"),
        new("globe", "Global routing", "Anycast networking routes each request to the nearest healthy region. Failover is automatic, and traffic rules let you split releases by percentage or header.", "Configure routing"),
        new("branch", "Preview environments", "Every pull request gets an isolated URL with its own database branch and seeded data, so reviewers can click through real behavior instead of reading diffs.", "Enable previews"),
        new("users", "Team collaboration", "Roles, single sign-on and audit logs keep larger teams organized. Comment directly on deployments and share a link that opens exactly what you saw.", "Manage your team"),
        new("chart", "Cost controls", "Budgets, alerts and per-project usage reports show where money goes before the invoice does. Hard limits stop runaway workloads automatically.", "Understand billing")
    ];

    public static readonly CodeTab[] Tabs =
    [
        new("tab-edge", "Edge function", "api/hello.ts", "Handle a request at the edge with the standard Fetch API. No framework required.",
            """
            <span class="tok-k">import</span> { <span class="tok-f">geolocation</span> } <span class="tok-k">from</span> <span class="tok-s">"@prism/edge"</span>;

            <span class="tok-c">// Runs in the region closest to the caller.</span>
            <span class="tok-k">export default async function</span> <span class="tok-f">handler</span>(request: Request) {
              <span class="tok-k">const</span> { city, country } = <span class="tok-f">geolocation</span>(request);
              <span class="tok-k">const</span> body = JSON.<span class="tok-f">stringify</span>({
                greeting: <span class="tok-s">`Hello from ${city ?? "somewhere"}, ${country ?? "Earth"}`</span>,
                servedAt: <span class="tok-k">new</span> <span class="tok-f">Date</span>().<span class="tok-f">toISOString</span>(),
                cacheTtl: <span class="tok-n">60</span>
              });

              <span class="tok-k">return new</span> <span class="tok-f">Response</span>(body, {
                headers: {
                  <span class="tok-s">"content-type"</span>: <span class="tok-s">"application/json"</span>,
                  <span class="tok-s">"cache-control"</span>: <span class="tok-s">"public, s-maxage=60"</span>
                }
              });
            }
            """),
        new("tab-db", "Database", "db/branch.sh", "Branch production data for a pull request, run migrations, and throw it away when you merge.",
            """
            <span class="tok-c"># Create an isolated copy of production in about two seconds</span>
            prism db branch create pr-482 --from main

            <span class="tok-c"># Point the preview deployment at the new branch</span>
            prism env set DATABASE_URL \
              --scope preview \
              --value <span class="tok-s">"$(prism db url pr-482 --pooled)"</span>

            <span class="tok-c"># Apply migrations only to the branch</span>
            prism db migrate --branch pr-482 --dir ./migrations

            <span class="tok-c"># Clean up when the pull request closes</span>
            prism db branch delete pr-482 --yes
            """),
        new("tab-config", "Configuration", "prism.json", "One declarative file describes builds, routes, regions and limits. It lives next to your code.",
            """
            {
              <span class="tok-s">"name"</span>: <span class="tok-s">"storefront"</span>,
              <span class="tok-s">"framework"</span>: <span class="tok-s">"auto"</span>,
              <span class="tok-s">"regions"</span>: [<span class="tok-s">"iad"</span>, <span class="tok-s">"fra"</span>, <span class="tok-s">"sin"</span>],
              <span class="tok-s">"build"</span>: {
                <span class="tok-s">"command"</span>: <span class="tok-s">"npm run build"</span>,
                <span class="tok-s">"output"</span>: <span class="tok-s">"dist"</span>,
                <span class="tok-s">"cache"</span>: [<span class="tok-s">"node_modules"</span>, <span class="tok-s">".next/cache"</span>]
              },
              <span class="tok-s">"routes"</span>: [
                { <span class="tok-s">"src"</span>: <span class="tok-s">"/api/*"</span>, <span class="tok-s">"function"</span>: <span class="tok-s">"api/hello"</span> },
                { <span class="tok-s">"src"</span>: <span class="tok-s">"/old-pricing"</span>, <span class="tok-s">"redirect"</span>: <span class="tok-s">"/pricing"</span>, <span class="tok-s">"status"</span>: <span class="tok-n">301</span> }
              ],
              <span class="tok-s">"limits"</span>: { <span class="tok-s">"memoryMb"</span>: <span class="tok-n">256</span>, <span class="tok-s">"timeoutSeconds"</span>: <span class="tok-n">30</span> }
            }
            """)
    ];

    public static readonly string[] CompareHeaders = ["Metric", "Prism", "Vendor A", "Vendor B", "Vendor C"];

    public static readonly CompareRow[] Compare =
    [
        new("Cold start (p50)", "4 ms", "120 ms", "85 ms", "310 ms", 98),
        new("API latency (p99)", "96 ms", "240 ms", "188 ms", "402 ms", 76),
        new("Build time, 200 routes", "11 s", "46 s", "38 s", "72 s", 90),
        new("Deploy to global", "6 s", "41 s", "25 s", "95 s", 94),
        new("Regions included", "300+", "18", "26", "12", 100),
        new("Preview environments", "Unlimited", "Paid add-on", "Limited", "Not available", 100),
        new("Database branching", "Included", "Not available", "Paid add-on", "Not available", 100),
        new("Egress per month", "1 TB", "100 GB", "250 GB", "100 GB", 100)
    ];

    public static readonly PriceTier[] Tiers =
    [
        new("Hobby", "For side projects and learning the platform.", 0, 0, "Start for free", false,
            ["1 team member", "100 GB bandwidth", "Unlimited preview deployments", "Community support", "Shared Postgres, 500 MB"]),
        new("Team", "For product teams that ship every day.", 24, 19, "Start a 14-day trial", true,
            ["Unlimited team members", "1 TB bandwidth included", "Database branching", "Role-based access control", "Email support, 1 business day", "Usage budgets and alerts"]),
        new("Enterprise", "For organizations with governance needs.", 0, 0, "Talk to sales", false,
            ["Single sign-on (SAML, SCIM)", "Audit log export", "Dedicated regions", "99.99% uptime SLA", "24/7 support, 30 minute response", "Custom contracts and invoicing"])
    ];

    public static readonly Faq[] Faqs =
    [
        new("faq-migrate", "How hard is it to migrate from another platform?", "Most teams migrate in an afternoon. Prism detects common frameworks automatically, imports environment variables from a file or from your current provider, and can run in parallel with your existing hosting so you can move traffic gradually using weighted DNS."),
        new("faq-lock", "Will I be locked in to Prism?", "No. Your code uses standard web APIs such as Fetch, Streams and Web Crypto, and our database is plain Postgres. The configuration file is optional, and you can export logs, data and deployment artifacts at any time without contacting support."),
        new("faq-residency", "Where is my data stored, and can I choose a region?", "You choose the primary region for each database and function group. Data never leaves that region unless you enable replication. Enterprise plans can pin workloads to specific countries and receive a data processing agreement."),
        new("faq-uptime", "What uptime do you guarantee?", "Team and Enterprise plans include a 99.99 percent monthly uptime SLA with service credits. Our status page shows live and historical availability per region, and incident reports are published within five business days."),
        new("faq-limits", "What happens if I exceed my plan limits?", "We warn you at 80 and 100 percent of included usage. Nothing is shut off automatically unless you set a hard budget. Overage is billed at the published per-unit rate, and you can cap spending for every project."),
        new("faq-security", "How do you handle security and compliance?", "Prism is SOC 2 Type II audited and supports GDPR requirements. All traffic uses TLS 1.3, secrets are encrypted with per-tenant keys, and every deployment runs in an isolated sandbox. Penetration test summaries are available on request."),
        new("faq-support", "How do I get help when something goes wrong?", "Every plan has access to documentation and community forums. Team plans add email support with a one business day response, and Enterprise plans include a dedicated channel with a 30 minute response target for critical incidents."),
        new("faq-oss", "Do you support open source projects?", "Yes. Qualifying open source projects receive the Team plan at no cost. Apply with a link to your repository and a short description of the project, and we usually respond within two business days.")
    ];

    public static readonly Quote[] Quotes =
    [
        new("We moved forty services in a single sprint. Preview environments with their own database branch changed how our reviewers work: they test behavior instead of reading diffs.", "Priya Raman", "VP Engineering, Acme Labs", "PR"),
        new("Cold starts used to be the first thing customers noticed. After switching to Prism our p99 dropped below a hundred milliseconds in every region we serve.", "Marcus Lindqvist", "CTO, Northwind", "ML"),
        new("The cost controls alone paid for the migration. We finally see spend per project, and the budget alerts caught a runaway job before it became an invoice.", "Dana Okafor", "Head of Platform, Globex", "DO")
    ];

    public static readonly Guide[] Guides =
    [
        new("getting-started", "Getting started with Prism", "Install the CLI, authenticate and deploy your first service in under five minutes. Covers project detection, the local development server and your first production release.", "Beginner", "8 min"),
        new("deploy-from-git", "Deploy from Git", "Connect a repository, configure build commands and understand how branches map to environments. Includes monorepo setups and ignored build steps.", "Beginner", "10 min"),
        new("observability", "Observability and tracing", "Send logs, metrics and OpenTelemetry traces to Prism, build dashboards and create alerts that page the right person without waking the whole team.", "Intermediate", "14 min"),
        new("custom-domains", "Custom domains and TLS", "Add a domain, create the DNS records and let Prism issue and renew certificates. Explains apex domains, wildcards and redirects between hostnames.", "Beginner", "6 min"),
        new("secrets", "Environment variables and secrets", "Scope secrets per environment, rotate them safely and read them from edge functions without ever writing them to disk or logs.", "Intermediate", "9 min"),
        new("previews", "Preview environments", "Create an isolated environment for every pull request, seed its database branch and clean everything up automatically when the work merges.", "Intermediate", "12 min"),
        new("access-control", "Roles, SSO and audit logs", "Model your organization with teams and roles, connect a SAML identity provider and export audit events to your SIEM.", "Advanced", "16 min"),
        new("migration", "Migrating from another platform", "Checklists for moving from containers, serverless functions or static hosts, including how to run both platforms side by side during cutover.", "Advanced", "18 min")
    ];

    public static readonly (string Title, NavLink[] Links)[] FooterColumns =
    [
        ("Product", [new("Edge functions", "/#features"), new("Managed Postgres", "/#features"), new("Observability", "/#features"), new("Pricing", "/pricing/"), new("Changelog", "/guides/")]),
        ("Developers", [new("Documentation", "/guides/"), new("CLI reference", "/guides/"), new("API reference", "/guides/"), new("Status", "/#benchmarks"), new("Open source", "/#faq")]),
        ("Company", [new("About", "/#features"), new("Customers", "/#testimonials"), new("Careers", "/#features"), new("Blog", "/guides/"), new("Contact", "/pricing/")]),
        ("Legal", [new("Privacy policy", "/pricing/"), new("Terms of service", "/pricing/"), new("Security", "/#faq"), new("Data processing", "/#faq"), new("Cookies", "/pricing/")])
    ];
}
