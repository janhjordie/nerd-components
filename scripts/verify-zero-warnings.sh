#!/usr/bin/env bash
# Fails if Components.sln build reports warnings (Release, --no-incremental).
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-/usr/local/share/dotnet}"
export PATH="$DOTNET_ROOT:$PATH"

log="$(mktemp)"
echo "==> TheNerdCollective.Components.sln"
if dotnet build "$repo_root/TheNerdCollective.Components.sln" -c Release --no-incremental >"$log" 2>&1; then
  warns="$(rg -o '[0-9]+ Warning\(s\)' "$log" | tail -1 | rg -o '^[0-9]+' || echo 0)"
  errors="$(rg -o '[0-9]+ Error\(s\)' "$log" | tail -1 | rg -o '^[0-9]+' || echo 0)"
  if [[ "${warns:-0}" -gt 0 ]] || [[ "${errors:-0}" -gt 0 ]]; then
    echo "✗ Components.sln: $errors error(s), $warns warning(s)" >&2
    rg ' warning | error ' "$log" | head -30 >&2 || true
    rm -f "$log"
    exit 1
  fi
  echo "✓ Components.sln: 0 warnings, 0 errors"
else
  echo "✗ Components.sln: build failed" >&2
  tail -40 "$log" >&2
  rm -f "$log"
  exit 1
fi
rm -f "$log"