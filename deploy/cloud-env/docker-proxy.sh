#!/usr/bin/env bash
# Claude Code cloud sessions only. Prepares Docker so `docker compose --profile apps up -d --build` can
# build the images in a session (A-09). Not needed on a laptop or in GitHub Actions.
#
# Why: in a session, outbound HTTPS goes through a local proxy (HTTPS_PROXY=http://127.0.0.1:<port>) that
# re-signs TLS with its own CA. Build containers cannot reach NuGet, npm or the Go proxy directly, do not
# see 127.0.0.1 of the host, and do not trust that CA.
#
# What it does (local Docker only, nothing is pushed):
#   1. starts dockerd if it is not running;
#   2. rebuilds the three build-stage base images under their own tags with the proxy CA added
#      (mcr.microsoft.com/dotnet/sdk:10.0, golang:1.24-alpine, node:22-alpine);
#   3. tells you to add deploy/cloud-env/compose.proxy.yml, which builds on the host network and passes
#      HTTPS_PROXY as a build argument.
#
#   deploy/cloud-env/docker-proxy.sh
#   docker compose -f docker-compose.yml -f deploy/cloud-env/compose.proxy.yml --profile apps up -d --build
set -euo pipefail

CA="${PROXY_CA_FILE:-/root/.ccr/agent-proxy-ca.crt}"
[ -n "${HTTPS_PROXY:-}" ] || { echo "HTTPS_PROXY is not set: this is not a cloud session, nothing to do."; exit 0; }
[ -f "$CA" ] || { echo "Proxy CA not found at $CA (set PROXY_CA_FILE)."; exit 1; }

if ! docker info >/dev/null 2>&1; then
  echo "Starting dockerd"
  (dockerd >/tmp/dockerd.log 2>&1 &)
  for _ in $(seq 1 30); do docker info >/dev/null 2>&1 && break; sleep 1; done
  docker info >/dev/null 2>&1 || { echo "dockerd did not start; see /tmp/dockerd.log"; exit 1; }
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
cp "$CA" "$work/proxy-ca.crt"

cat > "$work/Dockerfile.debian" <<'DOCKERFILE'
ARG BASE
FROM ${BASE}
COPY proxy-ca.crt /usr/local/share/ca-certificates/proxy-ca.crt
RUN update-ca-certificates
DOCKERFILE

cat > "$work/Dockerfile.alpine" <<'DOCKERFILE'
ARG BASE
FROM ${BASE}
COPY proxy-ca.crt /usr/local/share/ca-certificates/proxy-ca.crt
RUN cat /usr/local/share/ca-certificates/proxy-ca.crt >> /etc/ssl/certs/ca-certificates.crt \
 && (cat /usr/local/share/ca-certificates/proxy-ca.crt >> /etc/ssl/cert.pem || true)
ENV NODE_EXTRA_CA_CERTS=/usr/local/share/ca-certificates/proxy-ca.crt
DOCKERFILE

patch() { # patch IMAGE debian|alpine
  echo "Adding the proxy CA to $1"
  docker pull -q "$1" >/dev/null
  docker build -q -f "$work/Dockerfile.$2" --build-arg BASE="$1" -t "$1" "$work" >/dev/null
}
patch mcr.microsoft.com/dotnet/sdk:10.0 debian
patch golang:1.24-alpine alpine
patch node:22-alpine alpine
# Runtime images need no network at build time; pull them once so the build does not have to.
for img in mcr.microsoft.com/dotnet/aspnet:10.0-alpine alpine:3.22 nginxinc/nginx-unprivileged:1.27-alpine; do
  docker pull -q "$img" >/dev/null
done

echo "Done. Now run:"
echo "  docker compose -f docker-compose.yml -f deploy/cloud-env/compose.proxy.yml --profile apps up -d --build"
