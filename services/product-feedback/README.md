# product-feedback (.NET), port 8082

Owns products, perspective feedback, price calculators and the readiness score. Database `product_db`, role `svc_product`. Uses Redis for caching.

**Endpoints** (through the gateway):

| Path | Purpose | Backlog |
|---|---|---|
| `/api/products` (CRUD) | tenant-scoped products with category, target market, goals | A-04 |
| `/api/lookups` | categories, target markets, business goals, perspectives (design, technical, price, sustainability, investor) | A-04 |
| `/api/products/{id}/feedback-requests`, `/api/products/{id}/feedback` | structured feedback: 1 to 5 rating per perspective, one suggested change, optional comment | B-01 |
| `/api/calculators/runway`, `burn-rate`, `break-even`, `unit-economics` | pure functions; results cached by input | B-02 |
| `/api/readiness/{productId}` | Investor Readiness Score with gaps; `READINESS_MODE=composition\|readmodel` | C-02 |

**Readiness score:** `RS = sum(w_k * c_k)`, components 0 to 100, weights 20 profile and team, 30 financial health, 30 validation and traction, 20 peer feedback. `composition` calls the owning services on each request; `readmodel` keeps a local model built from events and caches the result in Redis. Both must return the same score for the same data.

**Caching:** `CACHE_MODE=off|ttl|event` (C-01).

**Events published:** `product.created.v1`, `product.financials-updated.v1`, `feedback.added.v1`. **Consumes:** `identity.profile-updated.v1`, `network.connection-accepted.v1` (readiness read model).
