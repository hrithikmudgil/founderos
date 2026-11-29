#!/usr/bin/env bash
# Smoke test for the `apps` Compose profile (A-09). Run after
#   docker compose --profile apps up -d --build
# It waits until every container is healthy, then goes through the gateway only:
# register and log in (investor and founder), save both profiles, list lookups, add a product,
# read it back, wait for the welcome notification and e-mail, wait for the investor to be ranked
# for the founder (identity -> RabbitMQ -> matching-network), start an AI analysis, and load the web app.
#
# Needs curl and jq. Exit code 0 only if every step passed. Each step prints the HTTP status it got.
#
#   deploy/compose-smoke.sh                 # defaults below
#   GATEWAY=http://host:8080 deploy/compose-smoke.sh
set -euo pipefail

GATEWAY="${GATEWAY:-http://localhost:8080}"
WEB="${WEB:-http://localhost:5173}"
MAILPIT="${MAILPIT:-http://localhost:8025}"
WAIT_SECONDS="${WAIT_SECONDS:-240}"
APPS=(identity-profile product-feedback ai-advisor notification matching-network gateway web)

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
failures=0

step() { printf '\n== %s\n' "$*"; }
pass() { printf '   PASS %s\n' "$*"; }
fail() { printf '   FAIL %s\n' "$*"; failures=$((failures + 1)); }

# call METHOD PATH [BODY] [extra curl args...]; sets $code, body in $tmp/body
call() {
  local method="$1" path="$2" body="${3:-}"
  shift 3 || shift $#
  local args=(-sS -o "$tmp/body" -w '%{http_code}' -X "$method" "$GATEWAY$path" -H 'Accept: application/json')
  [ -n "${TOKEN:-}" ] && args+=(-H "Authorization: Bearer $TOKEN")
  [ -n "$body" ] && args+=(-H 'Content-Type: application/json' --data "$body")
  code="$(curl "${args[@]}" "$@" || echo 000)"
}

expect() { # expect CODE LABEL
  if [ "$code" = "$1" ]; then pass "$2 -> $code"; else fail "$2 -> $code (expected $1): $(head -c 400 "$tmp/body")"; fi
}

# ---------------------------------------------------------------------------------------------
step "Wait for every container in the apps profile to be healthy (up to ${WAIT_SECONDS}s)"
deadline=$((SECONDS + WAIT_SECONDS))
while :; do
  unhealthy=()
  for app in "${APPS[@]}"; do
    id="$(docker compose ps -q "$app" 2>/dev/null || true)"
    state="$( [ -n "$id" ] && docker inspect -f '{{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}}' "$id" 2>/dev/null || echo missing)"
    [ "$state" = "healthy" ] || unhealthy+=("$app=$state")
  done
  [ ${#unhealthy[@]} -eq 0 ] && break
  if [ $SECONDS -ge $deadline ]; then
    fail "not healthy: ${unhealthy[*]}"
    docker compose --profile apps ps
    for app in "${APPS[@]}"; do echo "--- logs $app"; docker compose logs --tail 30 "$app" || true; done
    exit 1
  fi
  sleep 3
done
docker compose --profile apps ps --format 'table {{.Service}}\t{{.Status}}'
pass "all ${#APPS[@]} app containers healthy"

step "Gateway health"
code="$(curl -sS -o "$tmp/body" -w '%{http_code}' "$GATEWAY/healthz" || echo 000)"; expect 200 "GET /healthz"
code="$(curl -sS -o "$tmp/body" -w '%{http_code}' "$GATEWAY/readyz" || echo 000)"; expect 200 "GET /readyz"
TOKEN=""; call GET /api/products ""; expect 401 "GET /api/products without a token"

run="$(date +%s)-$RANDOM"
password="smoke-Passw0rd!"

# ---------------------------------------------------------------------------------------------
step "Investor: register, log in, save profile"
call POST /api/identity/register "{\"email\":\"investor-$run@example.test\",\"password\":\"$password\",\"displayName\":\"Smoke Investor\",\"role\":\"Investor\"}"
expect 201 "POST /api/identity/register (investor)"
call POST /api/identity/login "{\"email\":\"investor-$run@example.test\",\"password\":\"$password\"}"
expect 200 "POST /api/identity/login (investor)"
TOKEN="$(jq -r '.accessToken // empty' "$tmp/body")"
call PUT /api/identity/profile '{"city":"Rohtak","bio":"Seed investor","investor":{"sectors":["AgriTech"],"stages":["mvp","seed"],"ticketMin":1000000,"ticketMax":5000000,"geographies":["India"]}}'
expect 200 "PUT /api/identity/profile (investor)"

step "Founder: register, log in, me, save profile"
TOKEN=""
call POST /api/identity/register "{\"email\":\"founder-$run@example.test\",\"password\":\"$password\",\"displayName\":\"Smoke Founder\",\"role\":\"Founder\"}"
expect 201 "POST /api/identity/register (founder)"
call POST /api/identity/login "{\"email\":\"founder-$run@example.test\",\"password\":\"$password\"}"
expect 200 "POST /api/identity/login (founder)"
TOKEN="$(jq -r '.accessToken // empty' "$tmp/body")"
[ -n "$TOKEN" ] && pass "access token received" || fail "no accessToken in the login response"
call GET /api/identity/me ""; expect 200 "GET /api/identity/me"
call PUT /api/identity/profile '{"city":"Rohtak","bio":"Soil sensors for small farms.","founder":{"startupName":"AgriSense","sector":"AgriTech","stage":"mvp","teamSize":4,"offers":["IoT hardware"],"asks":["Seed funding"]}}'
expect 200 "PUT /api/identity/profile (founder)"

# ---------------------------------------------------------------------------------------------
step "Product: lookups, add product, read back"
call GET /api/lookups ""; expect 200 "GET /api/lookups"
category="$(jq -r '.categories[0].code // empty' "$tmp/body")"
market="$(jq -r '.targetMarkets[0].code // empty' "$tmp/body")"
goal="$(jq -r '.businessGoals[0].code // empty' "$tmp/body")"
echo "   using category=$category targetMarket=$market goal=$goal"
product="{\"name\":\"AgriSense $run\",\"tagline\":\"Soil sensors for small farms\",\"description\":\"Cheap soil moisture sensors with an SMS dashboard.\",\"category\":\"$category\",\"targetMarket\":\"$market\",\"goals\":[\"$goal\"]}"
call POST /api/products "$product" -H "Idempotency-Key: smoke-$run"
expect 201 "POST /api/products"
product_id="$(jq -r '.id // empty' "$tmp/body")"
echo "   product id: $product_id"
call POST /api/products "$product" -H "Idempotency-Key: smoke-$run" -D "$tmp/headers"
expect 201 "POST /api/products replay with the same Idempotency-Key"
grep -qi '^Idempotent-Replayed: true' "$tmp/headers" && pass "replay marked Idempotent-Replayed: true" || fail "replay header missing"
call GET "/api/products/$product_id" ""; expect 200 "GET /api/products/{id}"
call GET /api/products ""; expect 200 "GET /api/products"
[ "$(jq --arg id "$product_id" '[.. | objects | select(.id? == $id)] | length' "$tmp/body")" -ge 1 ] \
  && pass "new product is in the list" || fail "new product missing from the list"

# ---------------------------------------------------------------------------------------------
step "Notification: welcome notification (identity.user-registered.v1 -> notification)"
ok=""
for _ in $(seq 1 20); do
  call GET /api/notifications ""
  if [ "$code" = 200 ] && [ "$(jq 'length' "$tmp/body")" -ge 1 ]; then ok=1; break; fi
  sleep 1
done
[ -n "$ok" ] && pass "GET /api/notifications -> $code, $(jq -r '.[0].title' "$tmp/body")" || fail "no notification after 20 s (last $code: $(head -c 300 "$tmp/body"))"

ok=""
for _ in $(seq 1 20); do
  if curl -sS "$MAILPIT/api/v1/search?query=to:founder-$run@example.test" 2>/dev/null | jq -e '.messages_count >= 1' >/dev/null 2>&1; then ok=1; break; fi
  sleep 1
done
[ -n "$ok" ] && pass "welcome e-mail in Mailpit" || fail "no welcome e-mail in Mailpit after 20 s"

# ---------------------------------------------------------------------------------------------
step "Matching: investor ranked for the founder (identity.profile-updated.v1 -> matching-network)"
ok=""
for _ in $(seq 1 20); do
  call GET /api/matching/investors ""
  if [ "$code" = 200 ] && jq -e --arg n "Smoke Investor" '[.. | objects | select(.displayName? == $n)] | length >= 1' "$tmp/body" >/dev/null; then ok=1; break; fi
  sleep 1
done
[ -n "$ok" ] && pass "GET /api/matching/investors -> 200, investor listed" || fail "investor not ranked after 20 s (last $code: $(head -c 300 "$tmp/body"))"

# ---------------------------------------------------------------------------------------------
step "AI advisor: create an analysis job and read it"
call POST /api/ai/analyses "{\"productId\":\"$product_id\",\"name\":\"AgriSense\",\"tagline\":\"Soil sensors for small farms\",\"description\":\"Cheap soil moisture sensors with an SMS dashboard.\",\"category\":\"$category\",\"targetMarket\":\"$market\",\"goals\":[\"$goal\"]}" -H "Idempotency-Key: smoke-ai-$run"
if [ "$code" = 202 ] || [ "$code" = 200 ]; then pass "POST /api/ai/analyses -> $code"; else fail "POST /api/ai/analyses -> $code: $(head -c 300 "$tmp/body")"; fi
job_id="$(jq -r '.id // empty' "$tmp/body")"
status=""
for _ in $(seq 1 20); do
  call GET "/api/ai/analyses/$job_id" ""
  status="$(jq -r '.status // empty' "$tmp/body")"
  [ "$status" = completed ] || [ "$status" = failed ] && break
  sleep 1
done
[ "$status" = completed ] && pass "analysis completed by $(jq -r '.provider // .result.provider // "?"' "$tmp/body")" || fail "analysis status '$status' ($code)"

# ---------------------------------------------------------------------------------------------
step "Web app"
code="$(curl -sS -o "$tmp/body" -w '%{http_code}' "$WEB/" || echo 000)"; expect 200 "GET $WEB/"
grep -q 'id="app"' "$tmp/body" && pass "index.html has the app mount point" || fail "index.html has no #app"
code="$(curl -sS -o "$tmp/body" -w '%{http_code}' "$WEB/login" || echo 000)"; expect 200 "GET $WEB/login (SPA fallback)"
asset="$(grep -o '/assets/[^"]*\.js' "$tmp/body" | head -n 1)"
if [ -n "$asset" ] && curl -sS "$WEB$asset" | grep -q "${GATEWAY#*//}"; then pass "bundle points at $GATEWAY"; else fail "bundle does not contain $GATEWAY"; fi
code="$(curl -sS -o /dev/null -w '%{http_code}' -X OPTIONS "$GATEWAY/api/identity/login" -H "Origin: $WEB" -H 'Access-Control-Request-Method: POST' -H 'Access-Control-Request-Headers: content-type' || echo 000)"
[ "$code" = 204 ] || [ "$code" = 200 ] && pass "CORS preflight from $WEB -> $code" || fail "CORS preflight from $WEB -> $code"

printf '\n'
if [ "$failures" -eq 0 ]; then echo "SMOKE PASSED"; else echo "SMOKE FAILED: $failures step(s)"; exit 1; fi
