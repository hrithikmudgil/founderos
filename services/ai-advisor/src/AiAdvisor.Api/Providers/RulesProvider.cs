using AiAdvisor.Domain;

namespace AiAdvisor.Providers;

/// <summary>
/// Rule-based analysis from fixed templates: the last tier of the chain, always available, no network, no key
/// (ADR-0004). Advice is chosen from the category, target market, goals and simple signals in the text (missing
/// tagline, no numbers, short description). Deterministic: the same input always gives the same result.
/// </summary>
public sealed class RulesProvider : IAnalysisProvider
{
    public const int ShortDescription = 200;

    public string Name => ProviderNames.Rules;

    public Task<AnalysisResult> AnalyzeAsync(AnalysisInput input, CancellationToken ct) => Task.FromResult(Analyze(input));

    public static AnalysisResult Analyze(AnalysisInput input)
    {
        var signals = Signals.From(input);
        var perspectives = input.Perspectives.Select(p => p switch
        {
            Perspectives.Design => Design(input, signals),
            Perspectives.Technical => Technical(input),
            Perspectives.Price => Price(input),
            Perspectives.Sustainability => Sustainability(input),
            Perspectives.Investor => Investor(input, signals),
            _ => new PerspectiveAnalysis(p, [], []),
        }).ToList();

        var summary = $"{input.Name} is a product in {CategoryLabel(input.Category)} for {MarketLabel(input.TargetMarket)}. " +
                      (input.Goals.Count > 0
                          ? $"Advice is weighted towards your goals: {string.Join(", ", input.Goals.Select(GoalLabel))}."
                          : "No business goals were selected, so the advice is general.") +
                      " This analysis comes from rule-based templates, not a language model.";

        return new AnalysisResult(summary, MarketSummary(input), perspectives);
    }

    private sealed record Signals(bool NoTagline, bool NoNumbers, bool ShortText)
    {
        public static Signals From(AnalysisInput input) => new(
            input.Tagline is null,
            !input.Description.Any(char.IsDigit),
            input.Description.Length < ShortDescription);
    }

    private static PerspectiveAnalysis Design(AnalysisInput input, Signals s)
    {
        var changes = new List<string>();
        if (s.NoTagline) changes.Add("Add a one-line tagline that says who it is for and what it does.");
        if (s.ShortText) changes.Add("Describe the main user journey in three or four steps so reviewers can picture it.");
        changes.Add(IsConsumer(input.TargetMarket)
            ? "Make the first screen show the main benefit within five seconds, on a low-end phone."
            : "Show the buyer's main workflow first and keep set-up to a few minutes.");
        if (input.TargetMarket == "rural") changes.Add("Support local languages and keep screens usable on slow networks.");

        return new PerspectiveAnalysis(Perspectives.Design, changes,
        [
            "Run five-user usability tests on the core task and fix the top three problems.",
            "Write down one clear value proposition and use it the same way on every screen.",
        ]);
    }

    private static PerspectiveAnalysis Technical(AnalysisInput input)
    {
        var changes = new List<string> { "List the three riskiest technical assumptions and how you will test each one." };
        changes.Add(input.Category switch
        {
            "hardware-iot" => "Plan for manufacturing, certification and firmware updates in the field early.",
            "fintech" => "Design for audit logs, data protection and payment-partner integration from day one.",
            "healthtech" => "Keep health data encrypted and access-controlled, and plan for clinical validation.",
            "saas" => "Keep tenants' data separate and expose an API early; buyers will ask for integrations.",
            "marketplace" or "ecommerce" => "Make search, payments and order tracking reliable before adding features.",
            _ => "Build the smallest version that proves the core value, then measure before scaling.",
        });

        return new PerspectiveAnalysis(Perspectives.Technical, changes,
        [
            "Automate builds, tests and deployment so every change can ship safely.",
            "Add basic monitoring (errors, latency, uptime) before the first paying customer.",
        ]);
    }

    private static PerspectiveAnalysis Price(AnalysisInput input)
    {
        var changes = new List<string>
        {
            IsConsumer(input.TargetMarket)
                ? "Test two or three price points with real users before fixing a price."
                : "Price on the value the customer gets (time or money saved), not on your costs.",
            "Work out runway, burn rate and break-even with the price calculators and keep them current.",
        };
        if (input.Goals.Contains("reduce-costs")) changes.Add("Cut or delay any cost that does not move the next milestone.");

        return new PerspectiveAnalysis(Perspectives.Price, changes,
        [
            "Track unit economics: aim for an LTV:CAC ratio of at least 3 with CAC paid back within 12 months.",
            "Review the price after every ten customers and when costs change.",
        ]);
    }

    private static PerspectiveAnalysis Sustainability(AnalysisInput input)
    {
        var changes = new List<string>
        {
            "Name the repeat behaviour that keeps customers coming back and measure it monthly.",
            input.Category is "cleantech" or "agritech" or "social-impact"
                ? "Measure and report the environmental or social impact with one or two clear numbers."
                : "Check that the business still works if the largest customer or supplier leaves.",
        };

        return new PerspectiveAnalysis(Perspectives.Sustainability, changes,
        [
            "Keep a simple risk register (market, team, regulation, money) and review it each quarter.",
            "Prefer revenue that recurs over one-off sales where the product allows it.",
        ]);
    }

    private static PerspectiveAnalysis Investor(AnalysisInput input, Signals s)
    {
        var changes = new List<string>();
        if (s.NoNumbers) changes.Add("Add traction numbers (users, revenue, growth rate, retention) to the description.");
        changes.Add("State the problem, your solution, why now and why your team in four short sentences.");
        if (input.Goals.Contains("raise-funding"))
        {
            changes.Add("Prepare a ten-slide deck and a data room before contacting investors.");
        }

        return new PerspectiveAnalysis(Perspectives.Investor, changes,
        [
            "Show the market size bottom-up (customers you can reach times what they pay).",
            "Use the Investor Readiness Score gaps to decide what to fix before the next meeting.",
        ]);
    }

    private static string MarketSummary(AnalysisInput input)
    {
        var market = input.TargetMarket switch
        {
            "b2c" or "d2c" => "Consumer markets reward a strong brand and low acquisition cost; expect high churn until the product becomes a habit.",
            "b2b-smb" => "Small businesses decide fast but are price-sensitive; self-serve onboarding and a simple monthly price help.",
            "b2b-enterprise" => "Enterprises pay well but buy slowly; plan for pilots, security reviews and sales cycles of six months or more.",
            "b2b2c" => "Selling through businesses to consumers needs a partner who gains clearly from the product.",
            "b2g" => "Public-sector buyers use tenders and long cycles; certifications and references matter most.",
            "rural" => "Rural markets need low prices, local languages, offline support and trusted local partners for distribution.",
            "global" => "Export markets add regulation, payments and support across time zones; start with one country.",
            _ => "Define the first customer segment narrowly and win it before widening.",
        };
        return $"{market} Competition in {CategoryLabel(input.Category)} is usually crowded, so name two or three direct competitors and the one thing you do better.";
    }

    private static bool IsConsumer(string market) => market is "b2c" or "d2c" or "rural";

    private static string CategoryLabel(string code) => code switch
    {
        "agritech" => "AgriTech",
        "cleantech" => "CleanTech",
        "consumer-goods" => "consumer goods",
        "ecommerce" => "e-commerce",
        "edtech" => "EdTech",
        "fintech" => "FinTech",
        "foodtech" => "food and beverage",
        "hardware-iot" => "hardware and IoT",
        "healthtech" => "HealthTech",
        "saas" => "SaaS",
        "social-impact" => "social impact",
        _ => code.Replace('-', ' '),
    };

    private static string MarketLabel(string code) => code switch
    {
        "b2c" => "consumers",
        "d2c" => "consumers, sold directly",
        "b2b-smb" => "small and medium businesses",
        "b2b-enterprise" => "enterprises",
        "b2b2c" => "businesses that serve consumers",
        "b2g" => "the public sector",
        "rural" => "rural markets",
        "global" => "global markets",
        _ => code.Replace('-', ' '),
    };

    private static string GoalLabel(string code) => code.Replace('-', ' ');
}
