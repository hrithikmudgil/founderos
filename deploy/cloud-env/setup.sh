#!/bin/bash
# Setup script for the Claude Code cloud environment that runs FounderOS sessions.
#
# Where it goes: claude.ai/code > environment selector > edit the environment > Setup script
# (paste this text). It runs as root on Ubuntu 24.04 before a new session starts.
#
# Rules for this script:
#   - It must exit 0, or the session will not start.
#   - It should finish in under about five minutes, so the environment cache can be built.
#   - No secrets: anyone who uses the environment can read it.
#
# Already pre-installed in cloud sessions: Go, Node 22, Docker with Compose, PostgreSQL 16,
# Redis 7, Python, Java 21, git, gh. The .NET SDK is NOT, so we install it here.

export DEBIAN_FRONTEND=noninteractive

apt-get update -qq || echo "WARN: apt-get update failed"
apt-get install -y -qq dotnet-sdk-10.0 || echo "WARN: .NET SDK install failed"

dotnet --version || echo "WARN: dotnet is not available in this session"
exit 0
