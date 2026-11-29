# Demo script (Sprint A, v0.1)

A five-minute walk through what runs today: the whole stack in Docker Compose, demo data loaded through the gateway, and the web app. Later sprints extend this script (feedback, calculators, connections, AI plan, readiness score); D-04 turns it into the final viva demo.

## 1. Start the stack and load the demo data

```bash
cp .env.example .env
docker compose --profile apps up -d --build      # first build takes a few minutes
docker compose --profile apps ps                 # all 11 containers "healthy"
deploy/seed/seed.sh                              # demo founders, investors and products (A-10)
```

The seed script ([deploy/seed/seed.sh](../deploy/seed/seed.sh), data in [deploy/seed/seed-v1.json](../deploy/seed/seed-v1.json)) goes through the gateway only, like a real client. It needs `curl` and `jq` and takes about 3 seconds on a fresh stack. It can be run again: existing accounts log in instead of registering, and products that already exist are skipped. A re-run makes 16 calls to the auth endpoints, so with the default `RATE_LIMIT_AUTH_PER_MINUTE=10` it waits once for the gateway's `Retry-After` (about a minute). The script prints that wait.

Every demo account uses the password **`Demo-Passw0rd!`** (dev-only, synthetic people):

| Role | E-mail | Startup or focus | City |
|---|---|---|---|
| Founder | `asha.verma@demo.founderos.test` | AgriSense, AgriTech, MVP; 2 products | Rohtak |
| Founder | `rohan.mehta@demo.founderos.test` | LedgerLite, FinTech, seed; 1 product | Gurugram |
| Founder | `priya.nair@demo.founderos.test` | VidyaPath, EdTech, pre-seed; 1 product | Bengaluru |
| Founder | `karan.singh@demo.founderos.test` | GreenCart, CleanTech, idea; 1 product | Delhi |
| Investor | `neha.kapoor@demo.founderos.test` | AgriTech, FoodTech; MVP to seed | Gurugram |
| Investor | `vikram.rao@demo.founderos.test` | FinTech, SaaS; seed, Series A | Bengaluru |
| Investor | `meera.iyer@demo.founderos.test` | EdTech, CleanTech, AgriTech; idea, pre-seed | Chennai |
| Investor | `arjun.malhotra@demo.founderos.test` | FinTech, EdTech, HealthTech; Series A, B | Mumbai |

The data is built so that every founder has exactly one perfect investor match (score 100) and the others rank lower for a visible reason. The script prints the top three for each founder, for example:

```
== Investors ranked for Asha Verma (top 3 of 4)
   100	Neha Kapoor	(sector 1, stage 1, geography 1)
   50	Meera Iyer	(sector 1, stage 0, geography 0)
   0	Arjun Malhotra	(sector 0, stage 0, geography 0)
```

## 2. Walk through the web app

Open http://localhost:5173.

1. **Landing page**, then **Log in** as `asha.verma@demo.founderos.test` / `Demo-Passw0rd!`.
2. **Profile**: the founder section is filled (AgriSense, AgriTech, MVP, Offers and Asks), completeness 100 %. Saving it publishes `identity.profile-updated.v1` again.
3. **Products**: AgriSense Soil Kit and AgriSense Advisory, with category, target market and goals shown by their labels. **Add product** shows the dropdowns from `/api/lookups`.
4. **Notifications** (badge 1): the welcome notification created from `identity.user-registered.v1`.
5. Log out and log in as `rohan.mehta@demo.founderos.test`: only LedgerLite is listed (products are private to a tenant).
6. **Sign up** a new account to show registration live; the welcome e-mail appears in **Mailpit** at http://localhost:8025 next to the eight demo e-mails.

The web app keeps tokens in memory only, so reloading the page logs out (by design, see [web/README.md](../web/README.md)). Use the links in the top bar instead of the address bar.

## 3. Show matching (API only in v0.1)

The matching page arrives with B-03 and B-07. Until then, show the ranking through the gateway:

```bash
TOKEN=$(curl -s localhost:8080/api/identity/login -H 'Content-Type: application/json' \
  -d '{"email":"priya.nair@demo.founderos.test","password":"Demo-Passw0rd!"}' | jq -r .accessToken)
curl -s localhost:8080/api/matching/investors -H "Authorization: Bearer $TOKEN" \
  | jq '.items[] | {displayName, score, factors}'
```

Explain the score: sector 0.5, stage 0.3, geography (founder city in the investor's geographies) 0.2, each factor 0 or 1 ([services/matching-network/README.md](../services/matching-network/README.md)). Change Priya's city on the Profile page to Mumbai, save, run the `curl` again: Meera Iyer drops from 100 to 80 and Arjun Malhotra rises from 50 to 70, which shows the event-driven projection in matching-network.

## 4. Behind the scenes (optional)

- RabbitMQ UI at http://localhost:15672 (`founderos` / `founderos_dev`): exchange `founderos.events`, queues `notification` and `matching-network`.
- `curl -s localhost:8080/metrics | grep founderos_` and the same on each service port (8081 to 8085).
- `deploy/compose-smoke.sh` runs the full smoke test (30 checks) through the gateway.
