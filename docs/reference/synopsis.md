# Synopsis (reference copy)

Reference only. This is the text of the project synopsis, written before the schedule was shortened. Open the section you need, not the whole file. Where it disagrees with `CLAUDE.md`, `docs/plan.md` or an ADR, those win; the differences are listed under "Deviations from the synopsis" in [../product-brief.md](../product-brief.md). Figures are not included, and section numbers mentioned in the text (for example "Section 6.8") refer to the Word document.

# Title

**A Microservices-Based Platform for Entrepreneur Product Feedback, Matching and Growth Planning**

The working name of the system is *FounderOS*. The title reflects the central loop of the platform: an entrepreneur submits a product, receives perspective-wise feedback from AI and from real entrepreneurs, is matched with people who can help, and leaves with a growth action plan.

# Introduction

Early-stage entrepreneurs have to decide on product design, pricing, target market, funding and legal compliance with very little information and few trusted advisers. In practice they manage finances in spreadsheets, keep investor lists in scattered documents, track compliance ad hoc, and collect feedback from a small circle of friends. What they actually need is a view of the product from several perspectives (design, technical, price, sustainability and others), concrete suggestions for changes and betterment techniques, honest feedback on every update, and a credible market analysis. Lean-startup and business-model thinking likewise stress validating a product against customers, markets and finances early \[1\], \[2\].

General-purpose AI chatbots can produce suggestions quickly, but they cannot offer the lived experience of other business owners, cannot introduce an entrepreneur to a possible co-founder, supplier or investor, and keep no structured record of feedback. The proposed platform therefore combines three ingredients that form its unique selling proposition (USP): **AI-powered intelligence, real entrepreneurial experience and meaningful business connections**. A chatbot gives suggestions; this platform also connects the entrepreneur with real people who can help grow the business.

The project is also a vehicle for studying production-grade distributed systems at M.Tech level. The platform is built as a small set of independently deployable microservices \[3\], \[4\] written in two languages (.NET and Go). It must cope with problems that real systems face: read-heavy workloads that benefit from caching, data owned by different services, asynchronous communication, failures of individual services \[5\], \[6\], and a slow, quota-limited external AI service. Each of these problems is turned into a measurable experiment (Section 3.1), so that the project contributes evidence and not only an implementation.

The work is planned in four stages that follow the project procedure: this synopsis (September 2026), the first-month progress report (end of October 2026), the second-month progress report (end of November 2026) and the final working project with its report (end of December 2026).

# Objectives

The project has the following five objectives:

1.  To design and develop a polyglot microservices platform (.NET services, one Go service and a Vue.js frontend) in which an entrepreneur can submit a product and receive structured, perspective-wise feedback from both AI and real entrepreneurs.

2.  To build a matching and networking engine that connects entrepreneurs with investors, collaborators and experienced founders through ranked, explainable matching of what they offer and what they need, with a connection-request workflow and event-driven notifications.

3.  To provide AI-assisted product analysis and a growth action plan using a free-tier language model behind a provider abstraction, with asynchronous processing, result caching, rate limiting and a fallback chain, so that the feature stays available under quota limits and failures.

4.  To implement an Investor Readiness Score and, together with Redis caching of read-heavy services, to compare design alternatives experimentally (no cache, cache-aside and event-invalidated cache; API composition and an event-driven read model) in terms of latency, throughput, hit ratio and availability.

5.  To deliver production-grade engineering: database-per-service, containerisation, Kubernetes deployment, CI/CD, observability, security hardening, resilience patterns validated by failure injection, and documentation (architecture decision records and a README) that lets others run the system in about ten minutes.

## Research Questions

The objectives are evaluated through four research questions, each answered by a controlled experiment (Section 6.8):

1.  **Caching.** How much do cache-aside caching and event-driven invalidation improve p95 latency, throughput and hit ratio of read-heavy endpoints (matching and price calculations) compared with no caching?

2.  **Resilience.** How do timeouts, retries with back-off, circuit breakers, rate limiting and idempotency keys affect availability and latency when a service is killed or degraded?

3.  **Composition versus events.** For a score that needs data owned by several services, how do synchronous API composition and an event-driven read model compare in p95 latency and availability when a dependency is down?

4.  **AI dependency.** How do asynchronous job queues, result caching by input hash, rate limiting and circuit breakers with a rule-based fallback affect latency, quota consumption and availability when the AI provider is slow or unavailable?

# Scope of the Project

## In Scope

The scope is organised into three tiers so that the core is delivered with certainty and extensions are added only when time allows (Table 1).

**Table 1:** Scope tiers of the project

<table>
<colgroup>
<col style="width: 22%" />
<col style="width: 77%" />
</colgroup>
<thead>
<tr class="header">
<th><strong>Tier</strong></th>
<th><strong>Features</strong></th>
</tr>
</thead>
<tbody>
<tr class="odd">
<td><p><strong>Tier 1 – Core</strong></p>
<p>(committed)</p></td>
<td><ul>
<li><p>Authentication and roles (Founder, Investor, Mentor); entrepreneur profile</p></li>
<li><p>Product submission wizard; category, target market and business goals as dropdown fields</p></li>
<li><p>Perspective requests and structured feedback; price-perspective calculators (runway, burn rate, break-even, unit economics)</p></li>
<li><p>AI product analysis and AI growth action plan</p></li>
<li><p>Investor matching and founder matching (complementary Offers/Asks) with discovery filters (sector, stage, city); connection requests with notifications</p></li>
<li><p>Investor Readiness Score and personal dashboard</p></li>
<li><p>Redis caching, event-driven communication, Kubernetes deployment, observability and benchmarks</p></li>
</ul></td>
</tr>
<tr class="even">
<td><p><strong>Tier 2 – Extended</strong></p>
<p>(if time permits after Month 2)</p></td>
<td><ul>
<li><p>Product voting (Redis sorted sets)</p></li>
<li><p>Collaboration Hub and partnership opportunities (people who can help manufacture, market or distribute a product)</p></li>
<li><p>Market analysis: TAM/SAM/SOM calculator and competitor tracker</p></li>
<li><p>Customer validation tracker (interview log, surveys and feedback, waitlist count, NPS-style score)</p></li>
<li><p>Compliance checklist by business type (for India: incorporation, GST, trademark, DPIIT/Startup India recognition, verified against current rules)</p></li>
<li><p>Community Q&amp;A board</p></li>
</ul></td>
</tr>
<tr class="odd">
<td><p><strong>Tier 3 – Future work</strong></p>
<p>(documented, not built)</p></td>
<td><ul>
<li><p>Real-time chat, mentor booking and mentor reviews, full community and mentorship programmes, AI-generated pitch feedback (Section 11)</p></li>
</ul></td>
</tr>
</tbody>
</table>

## Boundaries and Limitations

- The system is a prototype evaluated on a single-node Kubernetes cluster (kind or minikube); the benchmarks show the relative behaviour of design alternatives, not absolute production capacity.

- AI features use a free-tier model whose quotas are small and may change. All load and failure tests use a mock provider, and only synthetic or demo data is sent to the real provider because free-tier prompts may be used by the provider to improve its products.

- Matching and scoring use transparent weighted rules on seeded data (a few thousand synthetic investor and founder records); no custom machine-learning model is trained.

- Only one service (Matching and Network, in Go) is written outside .NET, which demonstrates polyglot microservices without doubling the CI and debugging effort.

- The frontend is kept minimal; effort is concentrated on backend architecture, evaluation and deployment.

- Compliance content is informational and is not legal or financial advice.

## Risks and Mitigation

**Table 2:** Main risks and their mitigation

| **Risk**                     | **Mitigation**                                                                                                       |
|------------------------------|----------------------------------------------------------------------------------------------------------------------|
| AI scope creep               | All model access sits behind one interface (IAnalysisProvider) with one hosted provider; no custom models are built. |
| Cold start of human feedback | Seeded, realistic profiles; classmates recruited as users for the demonstration.                                     |
| Low feedback quality         | Structured forms (a rating per perspective plus one suggested change) instead of free-form chat.                     |
| Free-tier quota exhaustion   | Result cache, token-bucket limiter, fallback chain and a mock provider for all tests.                                |
| Schedule overrun             | Tiered scope; steps 5–7 of the user journey are dropdown fields; vertical slice first; Tier 2 is dropped first.      |

# Literature Review

The literature relevant to the project falls into five areas. For each, the key findings are summarised and the gap that this project addresses is identified.

## Microservices Architecture and Service Boundaries

Microservices structure an application as small, independently deployable services organised around business capabilities, each owning its data \[3\], \[4\]. Dragoni et al. \[7\] trace the evolution from monoliths and service-oriented architecture and discuss the benefits (independent deployment and scaling, technology heterogeneity) and the costs (distributed data management, operational complexity). Taibi et al. \[8\] report from practitioner interviews that maintainability and scalability drive adoption, while decomposing the system and handling distributed complexity are the main difficulties. Villamizar et al. \[9\] compared monolithic and microservice deployments of a web application in the cloud and found the microservice style to be a viable option in terms of cost and response time. Domain-driven design \[10\] supplies the idea of bounded contexts, which this project uses to justify each service boundary by data ownership, scaling profile or security isolation.

## Caching, Tail Latency and Resilience

Nishtala et al. \[11\] describe how caching served a read-heavy workload at very large scale and how invalidation and consistency dominate the design effort. Dean and Barroso \[12\] show that tail latency, not the average, shapes user experience in large systems, which is why this project reports 95th- and 99th-percentile latency. Nygard \[6\] catalogues stability patterns such as timeouts, retries, circuit breakers and bulkheads that stop failures from cascading, and Beyer et al. \[13\] describe monitoring and service-level objectives for operating services reliably. Kleppmann \[5\] explains derived data, event logs and the trade-offs between caches and read models, and Hohpe and Woolf \[14\] document messaging patterns such as the idempotent receiver. These works describe the patterns well; what is less common is a side-by-side measurement of the patterns, under controlled failure injection, in one application that also depends on an external AI service.

## Matching and Recommendation

Recommender-system research distinguishes content-based, collaborative and hybrid approaches \[15\]. Collaborative methods need interaction history, which a new platform does not have (the cold-start problem), so content-based scoring over explicit profile attributes is more suitable here. Pizzato et al. \[16\] show that reciprocal recommendation, where both parties must be interested in each other, differs from recommending products; this fits founder-to-founder and founder-to-investor matching. Ranking with weighted scores is a standard information-retrieval tool \[17\]. The gap is a lightweight, explainable, two-sided matching approach built on what entrepreneurs offer and what they ask for.

## Entrepreneurial Networks and Startup Assessment

Granovetter \[18\] shows that weak ties give access to information and opportunities that close contacts cannot, and Hoang and Antoncic \[19\] review network-based entrepreneurship research and discuss how networks affect the resources and information available to entrepreneurs. Lean-startup and business-model frameworks \[1\], \[2\] emphasise early validation against customers, markets and finances, which motivates a perspective-wise evaluation. Krishna et al. \[20\] applied machine-learning models to structured company and investor attributes to predict startup outcomes, which supports the idea of scoring a startup from structured features such as the Investor Readiness Score. The gap is that these results are not packaged in a tool that lets an entrepreneur see the product through an investor’s eyes and then act on the gaps.

## Large Language Models as a Service Dependency

Large language models can perform analysis and planning tasks from prompts alone \[21\], which allows the platform to offer AI analysis without training a custom model. Chen et al. \[22\] show that caching completions and cascading from cheaper to more expensive models can cut cost substantially while keeping quality. This project adapts both ideas to availability rather than cost: results are cached by input hash, and a provider chain degrades gracefully from a hosted model to a local model and then to rules. Few studies treat a quota-limited free-tier model as a distributed-systems dependency that needs queues, rate limiting and circuit breakers; this project evaluates exactly that.

## Existing Solutions and Research Gap

**Table 3:** Categories of existing solutions and their limitations

| **Category**                            | **What it offers**                | **Limitation**                                                                   |
|-----------------------------------------|-----------------------------------|----------------------------------------------------------------------------------|
| General-purpose AI chatbots             | Fast suggestions and analysis     | No accountable human experience or introductions; no structured feedback history |
| Social networks and startup communities | Reach and open discussion         | Unstructured; no perspective-wise product evaluation or growth plan              |
| Spreadsheets and financial planners     | Runway, burn rate and projections | Isolated from feedback, matching and readiness insight                           |
| Investor and startup directories        | Lists of investors                | Limited explainable matching; no readiness guidance                              |

To the best of our knowledge, there is limited work that (i) combines AI analysis, structured human feedback and matching in one platform for entrepreneurs, and (ii) evaluates the underlying microservice design choices (caching, event-driven read models, resilience and AI-provider fallback) with reproducible measurements. This project addresses both.

# Proposed System/Implementation

## System Overview and User Journey

The platform follows one product story: the entrepreneur submits a product, selects the perspectives to be examined, receives feedback from AI and from real entrepreneurs, and ends with a growth action plan. The thirteen-step website journey, from landing page to personal dashboard, is grouped into four phases and implemented as a wizard in a Vue.js 3 single-page application (Table 4). Steps 5–7 (category, target market, business goals) are dropdown fields rather than separate features.

**Table 4:** User journey grouped into four phases

| **Phase**                       | **Journey steps**                                                                      | **Realised by**                                                                    |
|---------------------------------|----------------------------------------------------------------------------------------|------------------------------------------------------------------------------------|
| **1. Onboard**                  | Landing page; login / sign up; entrepreneur profile                                    | Vue application; Identity & Profile service                                        |
| **2. Describe product**         | Add your product; select product category; select target market; choose business goals | Product & Feedback service                                                         |
| **3. Analyse and get feedback** | AI product analysis; select perspectives; match with entrepreneurs; receive feedback   | AI Advisor; Product & Feedback; Matching & Network; Notification                   |
| **4. Act**                      | AI growth action plan; personal dashboard                                              | AI Advisor; Product & Feedback (readiness score, price calculators); Vue dashboard |

## Perspectives and Feedback

The platform shows a founder how the startup looks from another person’s chair. Table 5 lists the perspectives and the feature that serves each.

**Table 5:** Perspectives, the question each answers and the supporting feature

| **Perspective**           | **Question answered**                        | **Feature**                                                                          |
|---------------------------|----------------------------------------------|--------------------------------------------------------------------------------------|
| **Design**                | Is the product usable and appealing?         | Peer ratings and suggestions; AI critique                                            |
| **Technical**             | Is it feasible and scalable?                 | Peer and AI review of feasibility, stack and risks                                   |
| **Price / Financial**     | Will the finances survive?                   | Runway, burn rate, break-even and unit economics (CAC, LTV, LTV:CAC) calculators     |
| **Sustainability**        | Is it viable in the long term?               | Structured review checklist and AI comments                                          |
| **Investor**              | Would an investor fund me today?             | Investor Readiness Score with a list of gaps                                         |
| **Customer**              | Does anyone want this?                       | Validation tracker: interview log, surveys, waitlist count, NPS-style score (Tier 2) |
| **Market and competitor** | How big is the market and who else is in it? | AI market summary, TAM/SAM/SOM calculator and competitor tracker (Tier 2)            |
| **Regulatory**            | What am I legally missing?                   | Compliance checklist by business type (Tier 2)                                       |
| **Mentor**                | What would an expert fix first?              | Structured mentor review (future scope)                                              |

Feedback is collected through structured forms – a rating for each selected perspective plus one suggested change – and optional comments, which keeps quality high. Entrepreneurs can post product updates and collect appraisals, reactions and comments on them. The AI analysis adds suggested changes and betterment techniques, and a market-analysis summary, for each perspective.

## Microservice Architecture

Figure 1 shows the architecture and Table 6 lists the six components and the reason for each boundary. The system is multi-tenant: every record carries a tenant identifier taken from the JWT, and each service owns its own database. Five to six well-justified services are preferred to many shallow ones; for example, financial planning is a module of the Product & Feedback service that serves the price perspective, not a separate service.

<img src="media/3e244ad70e7ac89e124c87b46c79c3f42c09022d.png" title="Architecture" style="width:5.77083in;height:5in" alt="High-level microservices architecture of the proposed platform" />

**Figure 1:** High-level architecture of the proposed platform

**Table 6:** Services, responsibilities and justification of boundaries

<table>
<colgroup>
<col style="width: 25%" />
<col style="width: 43%" />
<col style="width: 31%" />
</colgroup>
<thead>
<tr class="header">
<th><strong>Service (stack)</strong></th>
<th><strong>Responsibility</strong></th>
<th><strong>Why separate</strong></th>
</tr>
</thead>
<tbody>
<tr class="odd">
<td><p><strong>API Gateway</strong></p>
<p>(.NET, YARP)</p></td>
<td>Single entry point: routing, JWT validation and rate limiting</td>
<td>Keeps cross-cutting concerns out of the services</td>
</tr>
<tr class="even">
<td><p><strong>Identity &amp; Profile</strong></p>
<p>(.NET, PostgreSQL)</p></td>
<td>Sign-up, login, OAuth2/JWT, roles (Founder, Investor, Mentor); entrepreneur profile, team and documents</td>
<td>Security isolation; owns user and profile data</td>
</tr>
<tr class="odd">
<td><p><strong>Product &amp; Feedback</strong></p>
<p>(.NET, PostgreSQL, Redis)</p></td>
<td>Products, perspective requests, structured feedback, voting, price calculators, validation data, readiness score</td>
<td>Core domain data; read-heavy and compute-heavy, so the main caching target</td>
</tr>
<tr class="even">
<td><p><strong>AI Advisor</strong></p>
<p>(.NET, Redis)</p></td>
<td>AI product analysis and growth action plan; asynchronous worker, provider chain, result cache</td>
<td>Slow, quota-limited, failure-prone dependency needing isolation and its own scaling</td>
</tr>
<tr class="odd">
<td><p><strong>Matching &amp; Network</strong></p>
<p>(Go, PostgreSQL, Redis)</p></td>
<td>Investor and founder matching, discovery filters, connection requests</td>
<td>CPU- and concurrency-heavy ranking; small footprint and fast start-up of Go</td>
</tr>
<tr class="even">
<td><p><strong>Notification</strong></p>
<p>(.NET, PostgreSQL)</p></td>
<td>Event-driven e-mail and in-app alerts</td>
<td>Asynchronous by nature; must not slow the request path</td>
</tr>
</tbody>
</table>

## Communication, Data Management and Patterns

- **Synchronous calls:** REST/JSON through the gateway \[23\], described with OpenAPI.

- **Asynchronous events:** RabbitMQ with versioned JSON Schema contracts shared by the .NET and Go services; the choice of broker and the polyglot contract are recorded in architecture decision records (ADRs).

- **Data:** database-per-service on PostgreSQL; no cross-database joins; consistency between services is achieved through events.

- **Reliability patterns:** outbox pattern for reliable event publication, idempotency keys on state-changing requests, timeouts, retries with exponential back-off, circuit breakers and rate limiting at the gateway \[4\], \[6\], \[14\].

- **Caching:** cache-aside with Redis for price calculations, matching results, readiness scores and AI results, with event-driven invalidation.

## Matching and Network Engine (Go)

Investor matching and founder matching are the same problem – ranking candidates against a profile – so one Go engine with two scoring strategies is built instead of two services. Each candidate is ranked by a weighted score S between 0 and 100, in which every factor lies between 0 and 1 and the weights sum to 1:

*S*<sub>inv</sub>(*f*, *i*) = 100 × (*w*<sub>1</sub>·Sector + *w*<sub>2</sub>·Stage + *w*<sub>3</sub>·TicketFit + *w*<sub>4</sub>·Geography)

*S*<sub>fnd</sub>(*a*, *b*) = 100 × (*w*<sub>1</sub>·OA(*a*, *b*) + *w*<sub>2</sub>·Sector + *w*<sub>3</sub>·Stage + *w*<sub>4</sub>·City)

OA(*a*, *b*) = ½ \[ \|Offers(*a*) ∩ Asks(*b*)\| / \|Asks(*b*)\| + \|Offers(*b*) ∩ Asks(*a*)\| / \|Asks(*a*)\| \]

The term OA measures complementary fit in both directions \[16\]: for example, one founder offers backend development help or GST/compliance experience, and the other asks for it. The engine also provides:

- discovery filters (sector, stage, city) and an explanation of the factors behind every score;

- connection requests (send, accept, reject) that publish events and trigger notifications;

- the same Offers/Asks model for collaboration categories such as manufacture, market and distribute (Collaboration Hub and partnership opportunities, Tier 2);

- PostgreSQL search with Redis caching; Elasticsearch is considered in an ADR and adopted only if required.

## Investor Readiness Score

The score answers the question “Would an investor fund me today?”. It is a value from 0 to 100, with a list of specific gaps to fix, computed as RS = Σ *w*<sub>k</sub>·*c*<sub>k</sub>, where each component *c*<sub>k</sub> (0–100) comes from data owned by a different part of the system. The initial weights, to be calibrated during implementation, are:

- profile completeness and team (Identity & Profile service) – 20%;

- financial health: runway, burn rate and unit economics (price module) – 30%;

- validation and traction: customer-validation data, accepted connections and votes – 30%;

- peer feedback ratings (Product & Feedback service) – 20%.

Because these data live in different databases, the score cannot be obtained by a join. Two designs are implemented and compared (RQ3). In **API composition**, the scoring component calls the owning services on every request. In the **event-driven read model**, a CQRS-style design \[5\], services publish events (for example ProfileUpdated, FinancialsUpdated, FeedbackAdded, ConnectionAccepted), the scoring component maintains a local read model, and the computed score is cached in Redis.

## AI Advisor

The AI Advisor produces the **AI product analysis** (strengths, risks, suggested changes and betterment techniques per perspective, and a market-analysis summary) and the **AI growth action plan** (prioritised actions linked to the entrepreneur’s business goals). Because language-model calls are slow, quota-limited and failure-prone, the service is designed as follows:

- **Provider abstraction:** all model access is behind one interface (IAnalysisProvider) with three implementations – a Gemini Flash-class model on the free tier (primary), a small local model served by Ollama (secondary) and a rule-based template engine (last resort) – so that analysis never fails outright.

- **Asynchronous processing:** the API accepts a request and returns a job identifier at once; a background worker calls the model; completion raises an event and an in-app notification.

- **Result caching:** results are cached in Redis under a hash of the normalised product input, so repeated submissions consume no quota.

- **Quota protection:** a token-bucket limiter keeps calls just below the provider’s per-minute limit, and HTTP 429 responses are retried with exponential back-off.

- **Circuit breaker:** after repeated failures or timeouts the worker moves to the next provider in the chain and probes the failed one later.

- **Testability:** a mock provider with configurable latency and error rate is used for all load and failure tests, so no real quota is consumed; the real provider is used only for the demonstration and a small quality sample.

- **Data protection:** prompts sent to a free-tier provider may be used to improve its products, so only seeded or demonstration data is sent.

## Evaluation Design

A seeded dataset of a few thousand synthetic investor and founder records makes the benchmarks meaningful. Load is generated with k6 against a Kubernetes deployment (kind or minikube); latency is reported as p50, p95 and p99 together with throughput, cache hit ratio and availability. Failures are injected by killing a service and by adding latency and errors. Table 7 lists the four experiments.

**Table 7:** Experiments mapped to the research questions

<table>
<colgroup>
<col style="width: 26%" />
<col style="width: 39%" />
<col style="width: 33%" />
</colgroup>
<thead>
<tr class="header">
<th><strong>Experiment</strong></th>
<th><strong>Configurations compared</strong></th>
<th><strong>Metrics</strong></th>
</tr>
</thead>
<tbody>
<tr class="odd">
<td><p><strong>E1 (RQ1)</strong></p>
<p>Caching of matching and price-calculation endpoints</p></td>
<td>No cache; cache-aside with TTL; cache-aside with event-driven invalidation</td>
<td>p50/p95/p99 latency; throughput; hit ratio; stale reads</td>
</tr>
<tr class="even">
<td><p><strong>E2 (RQ2)</strong></p>
<p>Resilience under failure</p></td>
<td>No protection; timeouts and retries; plus circuit breaker; plus rate limiting and idempotency keys</td>
<td>Availability; error rate; p95 latency; recovery time</td>
</tr>
<tr class="odd">
<td><p><strong>E3 (RQ3)</strong></p>
<p>Readiness score</p></td>
<td>API composition; event-driven read model with Redis</td>
<td>p95 latency; availability when a dependency is down; staleness</td>
</tr>
<tr class="even">
<td><p><strong>E4 (RQ4)</strong></p>
<p>AI pipeline (mock provider)</p></td>
<td>Synchronous calls; asynchronous queue; plus result cache; plus circuit breaker with fallback chain</td>
<td>Time to result; hit ratio; share of answers per provider tier; requests served per unit of quota; success rate when the provider is slow or down</td>
</tr>
</tbody>
</table>

## Production Readiness

- **Containers and deployment:** each service is containerised with Docker; Docker Compose is used in Month 1 and Kubernetes (kind or minikube) with an ingress in the final stage \[24\].

- **CI/CD:** GitHub Actions builds, tests and publishes images and deploys to the cluster.

- **Observability:** metrics (Prometheus, Grafana), distributed traces (OpenTelemetry, Jaeger) and structured logs \[13\].

- **Security:** OAuth2/JWT, role-based authorisation, token validation at the gateway, input validation, rate limiting, secrets kept outside the code and tenant isolation.

- **Documentation:** ADRs (service boundaries, Go for matching, RabbitMQ versus Kafka, composition versus read model, caching strategy, LLM provider abstraction), OpenAPI specifications and a README that lets another person run the system in about ten minutes.

# Tools and Technologies

Most services share one familiar platform (.NET); a single Go service demonstrates that microservices can be written in different languages behind the same contracts.

**Table 8:** Tools, languages and technologies

| **Layer**                        | **Technologies**                                                                                                                                                               |
|----------------------------------|--------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| **Frontend**                     | Vue.js 3, Pinia, Vue Router                                                                                                                                                    |
| **.NET services**                | ASP.NET Core Web API on the current .NET LTS release, Entity Framework Core, YARP (gateway), Polly resilience policies                                                         |
| **Go service**                   | Go with its standard library and a lightweight HTTP router (Matching & Network)                                                                                                |
| **Data stores**                  | PostgreSQL (one database per service); Redis (cache-aside, sorted sets for voting, AI result cache and job store); Elasticsearch only if PostgreSQL search proves insufficient |
| **Messaging and contracts**      | RabbitMQ (Kafka evaluated in an ADR); versioned JSON Schema event contracts; OpenAPI/Swagger for REST                                                                          |
| **AI**                           | Google Gemini API free tier (Google AI Studio) as primary; Ollama with a small local model as secondary; rule-based template engine; mock provider for tests                   |
| **Containers and orchestration** | Docker, Docker Compose, Kubernetes (kind or minikube)                                                                                                                          |
| **CI/CD**                        | GitHub Actions                                                                                                                                                                 |
| **Observability**                | Prometheus, Grafana, OpenTelemetry, Jaeger                                                                                                                                     |
| **Testing and benchmarking**     | xUnit, Go testing, k6 (load and failure tests), Swagger UI                                                                                                                     |
| **Design and documentation**     | Architecture decision records, draw.io or Mermaid diagrams, Git and GitHub                                                                                                     |

# Project Timeline

The plan follows the four submissions of the project procedure, from September to December 2026 (Table 9). The work is built vertically: one thin end-to-end flow first, then widened service by service. Each report shows concrete evidence – diagrams, running services and benchmark graphs – and not only a description of effort. Figure 2 shows the flow of the plan, including a schedule check after each report at which Tier 2 items are dropped if the plan slips.

**Table 9:** Milestones, activities and deliverables

<table>
<colgroup>
<col style="width: 22%" />
<col style="width: 47%" />
<col style="width: 30%" />
</colgroup>
<thead>
<tr class="header">
<th><strong>Milestone and deadline</strong></th>
<th><strong>Key activities</strong></th>
<th><strong>Deliverables</strong></th>
</tr>
</thead>
<tbody>
<tr class="odd">
<td><p><strong>Project Synopsis</strong></p>
<p>End of September 2026</p></td>
<td><ul>
<li><p>Problem definition and literature survey</p></li>
<li><p>Requirement analysis and research questions</p></li>
<li><p>Architecture and technology decisions (ADRs)</p></li>
<li><p>Repository and CI skeleton</p></li>
</ul></td>
<td><ul>
<li><p>Synopsis</p></li>
<li><p>High-level architecture diagram</p></li>
<li><p>Initial ADRs</p></li>
</ul></td>
</tr>
<tr class="even">
<td><p><strong>First-Month Progress Report</strong></p>
<p>End of October 2026</p></td>
<td><ul>
<li><p>API Gateway; Identity &amp; Profile service with JWT and roles</p></li>
<li><p>Product core: product submission, category, target market, goals</p></li>
<li><p>PostgreSQL schema per service; Docker Compose</p></li>
<li><p>Vue login, profile and add-product screens</p></li>
<li><p>GitHub Actions CI; seed data; first end-to-end flow</p></li>
</ul></td>
<td><ul>
<li><p>Services running in Docker Compose</p></li>
<li><p>CI pipeline and schemas</p></li>
<li><p>Progress report with diagrams and screenshots</p></li>
</ul></td>
</tr>
<tr class="odd">
<td><p><strong>Second-Month Progress Report</strong></p>
<p>End of November 2026</p></td>
<td><ul>
<li><p>AI Advisor: async pipeline, provider chain, cache, rate limiter, circuit breaker, mock provider</p></li>
<li><p>Go Matching &amp; Network: investor and founder strategies, connection requests</p></li>
<li><p>RabbitMQ events, outbox, Notification service</p></li>
<li><p>Redis cache-aside; perspectives, structured feedback, price calculators</p></li>
<li><p>Prometheus and Grafana dashboards</p></li>
</ul></td>
<td><ul>
<li><p>AI, matching and notification flows working end to end</p></li>
<li><p>Event bus and dashboards</p></li>
<li><p>Progress report</p></li>
</ul></td>
</tr>
<tr class="even">
<td><p><strong>Final Working Project and Report</strong></p>
<p>End of December 2026, before the final examination</p></td>
<td><ul>
<li><p>Investor Readiness Score (composition and read model)</p></li>
<li><p>Tier 2 features as time allows</p></li>
<li><p>Kubernetes deployment; OpenTelemetry and Jaeger; security hardening</p></li>
<li><p>k6 benchmarks E1–E4 and failure injection</p></li>
<li><p>Final report, README and demonstration</p></li>
</ul></td>
<td><ul>
<li><p>Complete functional system</p></li>
<li><p>Benchmark graphs</p></li>
<li><p>Final project report and ADR set</p></li>
<li><p>Demonstration</p></li>
</ul></td>
</tr>
</tbody>
</table>

<img src="media/c6073fc39acc946ed549406c9808842e41106fc2.png" title="Timeline flowchart" style="width:5.77083in;height:7.61458in" alt="Flowchart of the project plan from September to December 2026" />

**Figure 2:** Flowchart of the project timeline (September–December 2026)

# Expected Outcome

At the end of the project the following outcomes are expected:

- A working platform of six components (five in .NET and one in Go) and a Vue.js 3 application that realise the full thirteen-step journey and can be deployed on Kubernetes.

- Perspective-wise feedback, AI product analysis and an AI growth action plan that remain available when the AI provider is slow or out of quota.

- Ranked, explainable investor and founder matches, connection requests and notifications over a seeded dataset of a few thousand records.

- An Investor Readiness Score with a list of gaps, implemented both by API composition and by an event-driven read model.

- Measured answers to RQ1–RQ4: p50, p95 and p99 latency, throughput, cache hit ratio, availability under failure and AI-quota consumption, presented as tables and graphs.

- Engineering artefacts: ADRs, OpenAPI specifications, event schemas, a CI/CD pipeline, dashboards and a README for a ten-minute set-up.

It is expected that cache-aside caching will lower p95 latency and raise throughput for read-heavy endpoints, that circuit breakers and fallbacks will keep availability high during injected failures, and that the event-driven read model will keep the readiness score available when a dependency is down, at the price of eventual consistency. These are hypotheses to be tested, not assumed results.

# Significance of the Project

For entrepreneurs, the platform replaces scattered tools and one-off advice with a single place that provides advice, feedback and introductions. Table 10 relates the needs identified in the problem study to the features of the platform.

**Table 10:** Entrepreneur needs and how the platform addresses them

| **Entrepreneur need**                                                             | **How the platform addresses it**                                                                |
|-----------------------------------------------------------------------------------|--------------------------------------------------------------------------------------------------|
| Real advice from other business owners; connection with experienced entrepreneurs | Structured feedback from real entrepreneurs; matching with experienced founders and mentors      |
| Honest feedback on the product                                                    | Perspective-wise ratings and one suggested change per perspective, supported by AI analysis      |
| People to work with; new business opportunities; potential investors and partners | Offers/Asks founder matching, investor matching, Collaboration Hub and partnership opportunities |
| Ideas from different industries                                                   | Discovery filters across sectors and stages; community Q&A board                                 |
| Understanding what customers actually want                                        | Customer validation tracker and product voting                                                   |
| Help with marketing and sales                                                     | Growth action plan and collaborators who can market or distribute the product                    |
| Turning ideas into real business growth                                           | AI growth action plan, readiness-score gaps and a personal dashboard                             |

For investors and mentors, the platform offers a structured way to discover promising ventures. For the academic and engineering community, it provides a reproducible case study of a polyglot microservices system with measured results on caching, event-driven design, resilience and dependence on an AI service under free-tier limits. For the Indian startup ecosystem, the compliance checklist draws attention to formalities such as incorporation, GST, trademark and Startup India recognition.

# Future Scope

The following enhancements are documented as future work and are not part of the committed scope:

- Real-time chat between connected entrepreneurs (for example with SignalR).

- Mentorship: mentor booking, structured mentor reviews of pitches and programmes that connect beginners with experienced entrepreneurs.

- A fuller entrepreneur community: discussion forums, large-scale product voting and a partnership marketplace.

- AI-generated pitch feedback, retrieval-augmented analysis, and learning-to-rank for matching that uses accepted connections as a signal.

- Scalability studies: Kafka-based streaming, a service mesh, autoscaling, multi-region deployment and a comparison with a monolithic baseline.

- Elasticsearch-based search and recommendation of collaborators for manufacturing, marketing and distribution.

- Country-specific compliance rule sets that are kept up to date.

Areas for further research include cache-invalidation strategies under high write rates, quota-aware scheduling of language-model calls, and a comparison of the quality of AI feedback with that of human feedback.

# Conclusion

Early-stage entrepreneurs need several perspectives on their product, concrete suggestions, honest feedback and real connections, which chatbots and scattered tools do not provide together. This synopsis proposes a microservices-based platform that combines AI analysis, structured human feedback, ranked matching and a growth action plan in one product-centred journey. It is implemented with six independently deployable components in .NET and Go and a Vue.js frontend, and it is evaluated through four experiments on caching, resilience, readiness scoring and AI-provider dependence under free-tier limits. The plan fits the four submissions between September and December 2026, and a tiered scope protects the core. The project therefore delivers both a useful system for entrepreneurs and measured engineering evidence, which together justify it as an M.Tech project.

# References

1.  E. Ries, *The Lean Startup: How Today’s Entrepreneurs Use Continuous Innovation to Create Radically Successful Businesses*. New York, NY, USA: Crown Business, 2011.

2.  A. Osterwalder and Y. Pigneur, *Business Model Generation: A Handbook for Visionaries, Game Changers, and Challengers*. Hoboken, NJ, USA: John Wiley & Sons, 2010.

3.  S. Newman, *Building Microservices: Designing Fine-Grained Systems*, 2nd ed. Sebastopol, CA, USA: O’Reilly Media, 2021.

4.  C. Richardson, *Microservices Patterns: With Examples in Java*. Shelter Island, NY, USA: Manning Publications, 2018.

5.  M. Kleppmann, *Designing Data-Intensive Applications*. Sebastopol, CA, USA: O’Reilly Media, 2017.

6.  M. T. Nygard, *Release It! Design and Deploy Production-Ready Software*, 2nd ed. Raleigh, NC, USA: The Pragmatic Bookshelf, 2018.

7.  N. Dragoni *et al.*, “Microservices: Yesterday, today, and tomorrow,” in *Present and Ulterior Software Engineering*, M. Mazzara and B. Meyer, Eds. Cham, Switzerland: Springer, 2017, pp. 195–216.

8.  D. Taibi, V. Lenarduzzi, and C. Pahl, “Processes, motivations, and issues for migrating to microservices architectures: An empirical investigation,” *IEEE Cloud Comput.*, vol. 4, no. 5, pp. 22–32, Sep./Oct. 2017.

9.  M. Villamizar *et al.*, “Evaluating the monolithic and the microservice architecture pattern to deploy web applications in the cloud,” in *Proc. 10th Computing Colombian Conf. (10CCC)*, Bogotá, Colombia, Sep. 2015, pp. 583–590.

10. E. Evans, *Domain-Driven Design: Tackling Complexity in the Heart of Software*. Boston, MA, USA: Addison-Wesley, 2003.

11. R. Nishtala *et al.*, “Scaling Memcache at Facebook,” in *Proc. 10th USENIX Symp. Networked Systems Design and Implementation (NSDI)*, Lombard, IL, USA, Apr. 2013, pp. 385–398.

12. J. Dean and L. A. Barroso, “The tail at scale,” *Commun. ACM*, vol. 56, no. 2, pp. 74–80, Feb. 2013.

13. B. Beyer, C. Jones, J. Petoff, and N. R. Murphy, Eds., *Site Reliability Engineering: How Google Runs Production Systems*. Sebastopol, CA, USA: O’Reilly Media, 2016.

14. G. Hohpe and B. Woolf, *Enterprise Integration Patterns: Designing, Building, and Deploying Messaging Solutions*. Boston, MA, USA: Addison-Wesley, 2003.

15. F. Ricci, L. Rokach, and B. Shapira, Eds., *Recommender Systems Handbook*, 2nd ed. New York, NY, USA: Springer, 2015.

16. L. Pizzato, T. Rej, T. Chung, I. Koprinska, and J. Kay, “RECON: A reciprocal recommender for online dating,” in *Proc. 4th ACM Conf. Recommender Systems (RecSys)*, Barcelona, Spain, Sep. 2010, pp. 207–214.

17. C. D. Manning, P. Raghavan, and H. Schütze, *Introduction to Information Retrieval*. Cambridge, U.K.: Cambridge Univ. Press, 2008.

18. M. S. Granovetter, “The strength of weak ties,” *Amer. J. Sociol.*, vol. 78, no. 6, pp. 1360–1380, May 1973.

19. H. Hoang and B. Antoncic, “Network-based research in entrepreneurship: A critical review,” *J. Bus. Venturing*, vol. 18, no. 2, pp. 165–187, Mar. 2003.

20. A. Krishna, A. Agrawal, and A. Choudhary, “Predicting the outcome of startups: Less failure, more success,” in *Proc. IEEE 16th Int. Conf. Data Mining Workshops (ICDMW)*, Barcelona, Spain, Dec. 2016, pp. 798–805.

21. T. B. Brown *et al.*, “Language models are few-shot learners,” in *Advances in Neural Information Processing Systems (NeurIPS)*, vol. 33, 2020, pp. 1877–1901.

22. L. Chen, M. Zaharia, and J. Zou, “FrugalGPT: How to use large language models while reducing cost and improving performance,” arXiv:2305.05176, 2023.

23. R. T. Fielding, “Architectural styles and the design of network-based software architectures,” Ph.D. dissertation, Dept. Inf. Comput. Sci., Univ. California, Irvine, CA, USA, 2000.

24. B. Burns, B. Grant, D. Oppenheimer, E. Brewer, and J. Wilkes, “Borg, Omega, and Kubernetes,” *ACM Queue*, vol. 14, no. 1, pp. 70–93, 2016.
