# web (Vue 3, Vite, TypeScript, Pinia, Vue Router, Tailwind), dev port 5173

Minimal UI. It talks only to the gateway (`VITE_API_BASE_URL=http://localhost:8080`). Effort goes into the backend; keep screens plain and working.

The thirteen-step journey in four phases:

| Phase | Screens | Backlog |
|---|---|---|
| 1. Onboard | landing, login and register, profile | A-08 |
| 2. Describe product | add product (category, target market, goals as dropdowns) | A-08 |
| 3. Analyse and get feedback | AI analysis, select perspectives, matches, receive feedback, connection requests | B-07 |
| 4. Act | AI growth action plan, personal dashboard (readiness score, notifications) | B-07, C-02 |

Auth: keep the access token in memory and refresh through `/api/identity/refresh`; do not put tokens in `localStorage` unless a later ADR says so.
