#!/usr/bin/env bash
# Seed v1 (A-10): demo founders, investors and products, loaded through the gateway only.
#
#   deploy/seed/seed.sh                                  # defaults below
#   GATEWAY=http://host:8080 deploy/seed/seed.sh
#   SEED_FILE=path/to/other.json deploy/seed/seed.sh
#
# For every user in the seed file it registers the account (or logs in when the e-mail is already
# taken, so the script can be run again), saves the profile, waits about a second for
# identity.profile-updated.v1 to reach matching-network, adds the founders' products (skipped when a
# product with the same name exists; Idempotency-Key "seed-v1-<key>" guards against a lost response),
# and prints the investors ranked for each founder. A 429 from the gateway's rate limiter is retried
# after its Retry-After. Needs curl and jq. Exit code 0 only if every step succeeded.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
GATEWAY="${GATEWAY:-http://localhost:8080}"
SEED_FILE="${SEED_FILE:-$here/seed-v1.json}"
EVENT_WAIT_SECONDS="${EVENT_WAIT_SECONDS:-1}"   # pause after the last profile, for the matching event
MATCH_RETRY_SECONDS="${MATCH_RETRY_SECONDS:-20}" # how long to retry a 409 from matching-network
MAX_429_RETRIES="${MAX_429_RETRIES:-5}"

for tool in curl jq; do command -v "$tool" >/dev/null || { echo "seed: $tool is required" >&2; exit 2; }; done
[ -f "$SEED_FILE" ] || { echo "seed: $SEED_FILE not found" >&2; exit 2; }

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
failures=0
version="$(jq -r '.version' "$SEED_FILE")"
password="$(jq -r '.password' "$SEED_FILE")"

log()  { printf '%s\n' "$*"; }
fail() { printf '   FAIL %s\n' "$*"; failures=$((failures + 1)); }

# call METHOD PATH [BODY] [extra curl args...]; sets $code; body in $tmp/body, headers in $tmp/headers.
# Retries a 429 after Retry-After (at most MAX_429_RETRIES times).
call() {
  local method="$1" path="$2" body="${3:-}"
  shift 3 || shift $#
  local args=(-sS -o "$tmp/body" -D "$tmp/headers" -w '%{http_code}' -X "$method" "$GATEWAY$path" -H 'Accept: application/json')
  [ -n "${TOKEN:-}" ] && args+=(-H "Authorization: Bearer $TOKEN")
  [ -n "$body" ] && args+=(-H 'Content-Type: application/json' --data "$body")
  local attempt=0 wait
  while :; do
    code="$(curl "${args[@]}" "$@" || echo 000)"
    [ "$code" = 429 ] && [ "$attempt" -lt "$MAX_429_RETRIES" ] || return 0
    wait="$(awk 'tolower($1)=="retry-after:" {gsub("\r",""); print $2}' "$tmp/headers")"
    wait="${wait:-10}"
    attempt=$((attempt + 1))
    log "   429 from the gateway rate limiter on $method $path, waiting ${wait}s (retry $attempt/$MAX_429_RETRIES)"
    sleep "$wait"
  done
}
problem() { head -c 400 "$tmp/body"; }

code="$(curl -sS -o /dev/null -w '%{http_code}' "$GATEWAY/readyz" || echo 000)"
[ "$code" = 200 ] || { echo "seed: gateway $GATEWAY/readyz answered $code; start the stack first" >&2; exit 1; }
log "Seeding $version through $GATEWAY from $SEED_FILE"

# ---------------------------------------------------------------------------------------------
# 1. Accounts and profiles. Tokens are kept per user index in $tmp/token.<i>.
count="$(jq '.users | length' "$SEED_FILE")"
declare -A account_state
for i in $(seq 0 $((count - 1))); do
  user="$(jq -c ".users[$i]" "$SEED_FILE")"
  email="$(jq -r '.email' <<<"$user")"; name="$(jq -r '.displayName' <<<"$user")"; role="$(jq -r '.role' <<<"$user")"
  log ""
  log "== $name ($role, $email)"
  TOKEN=""
  call POST /api/identity/register "$(jq -c --arg p "$password" '{email, password: $p, displayName, role}' <<<"$user")"
  case "$code" in
    201) account_state[$i]="registered"; log "   registered -> 201" ;;
    409)
      call POST /api/identity/login "$(jq -c --arg p "$password" '{email, password: $p}' <<<"$user")"
      if [ "$code" = 200 ]; then account_state[$i]="existed"; log "   already registered, logged in -> 200"
      else fail "login -> $code: $(problem)"; continue; fi ;;
    *) fail "register -> $code: $(problem)"; continue ;;
  esac
  TOKEN="$(jq -r '.accessToken // empty' "$tmp/body")"
  [ -n "$TOKEN" ] || { fail "no accessToken in the response"; continue; }
  printf '%s' "$TOKEN" >"$tmp/token.$i"

  call PUT /api/identity/profile "$(jq -c --arg n "$name" '.profile + {displayName: $n}' <<<"$user")"
  if [ "$code" = 200 ]; then log "   profile saved -> 200 (completeness $(jq -r '.completeness' "$tmp/body"))"
  else fail "PUT /api/identity/profile -> $code: $(problem)"; fi
done

log ""
log "Waiting ${EVENT_WAIT_SECONDS}s for identity.profile-updated.v1 to reach matching-network"
sleep "$EVENT_WAIT_SECONDS"

# ---------------------------------------------------------------------------------------------
# 2. Products of every founder.
products_created=0; products_existing=0
for i in $(seq 0 $((count - 1))); do
  [ -f "$tmp/token.$i" ] || continue
  n="$(jq ".users[$i].products // [] | length" "$SEED_FILE")"
  [ "$n" -gt 0 ] || continue
  TOKEN="$(cat "$tmp/token.$i")"
  log ""
  log "== Products of $(jq -r ".users[$i].displayName" "$SEED_FILE")"
  call GET "/api/products?limit=100" ""
  [ "$code" = 200 ] || { fail "GET /api/products -> $code: $(problem)"; continue; }
  cp "$tmp/body" "$tmp/existing"
  for j in $(seq 0 $((n - 1))); do
    product="$(jq -c ".users[$i].products[$j]" "$SEED_FILE")"
    pname="$(jq -r '.name' <<<"$product")"; key="$(jq -r '.key' <<<"$product")"
    existing_id="$(jq -r --arg n "$pname" '[.items[] | select(.name == $n)][0].id // empty' "$tmp/existing")"
    if [ -n "$existing_id" ]; then
      products_existing=$((products_existing + 1)); log "   $pname: already there ($existing_id)"; continue
    fi
    call POST /api/products "$(jq -c 'del(.key)' <<<"$product")" -H "Idempotency-Key: $version-$key"
    if [ "$code" = 201 ]; then
      products_created=$((products_created + 1)); log "   $pname: created -> 201 ($(jq -r '.id' "$tmp/body"))"
    else fail "POST /api/products ($pname) -> $code: $(problem)"; fi
  done
done

# ---------------------------------------------------------------------------------------------
# 3. Investors ranked for each founder (proves the profiles reached matching-network).
for i in $(seq 0 $((count - 1))); do
  [ -f "$tmp/token.$i" ] || continue
  [ "$(jq -r ".users[$i].role" "$SEED_FILE")" = Founder ] || continue
  TOKEN="$(cat "$tmp/token.$i")"
  name="$(jq -r ".users[$i].displayName" "$SEED_FILE")"
  deadline=$((SECONDS + MATCH_RETRY_SECONDS))
  while :; do
    call GET "/api/matching/investors?limit=3" ""
    [ "$code" = 409 ] && [ $SECONDS -lt $deadline ] || break
    sleep 1
  done
  log ""
  if [ "$code" = 200 ]; then
    log "== Investors ranked for $name (top 3 of $(jq -r '.total' "$tmp/body"))"
    jq -r '.items[] | "   \(.score | tostring | .[0:6])\t\(.displayName)\t(sector \(.factors.sector), stage \(.factors.stage), geography \(.factors.geography))"' "$tmp/body"
  else
    fail "GET /api/matching/investors for $name -> $code: $(problem)"
  fi
done

# ---------------------------------------------------------------------------------------------
registered=0; existed=0
for s in "${account_state[@]}"; do [ "$s" = registered ] && registered=$((registered + 1)) || existed=$((existed + 1)); done
log ""
log "Summary: $count users ($registered registered, $existed already there), products $products_created created, $products_existing already there"
log "Log in at the web app with any of these e-mails and the password '$password':"
jq -r '.users[] | "   \(.role)\t\(.email)"' "$SEED_FILE"
if [ "$failures" -eq 0 ]; then log "SEED OK"; else log "SEED FAILED: $failures step(s)"; exit 1; fi
