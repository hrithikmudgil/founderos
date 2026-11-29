# loadtest

k6 scripts and the runner for experiments E1 to E4 (details in `docs/plan.md`). Created in Sprint D (backlog D-01), with failure-injection helpers from C-07.

**Protocol:** warm-up 30 s, measured run 120 s, 3 runs per configuration, same machine for every configuration, hardware recorded with the results. Raw output goes to `loadtest/out/` (git-ignored); summaries and graphs go to `docs/results/`.

**Rules:**

- The AI experiment (E4) uses the mock provider only, never the real Gemini API.
- Seed the same dataset (a few thousand synthetic records, backlog B-06) before every configuration.
- Switch configurations only through the environment variables listed in `CLAUDE.md`.

**Planned layout:** `e1-caching.js`, `e2-resilience.js`, `e3-readiness.js`, `e4-ai.js`, `run-all.sh`.
