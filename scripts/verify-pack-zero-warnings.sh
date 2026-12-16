#!/usr/bin/env bash
# Packs publishable projects (Release) and fails on MSBuild warnings/errors.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export DOTNET_ROOT="${DOTNET_ROOT:-/usr/local/share/dotnet}"
export PATH="$DOTNET_ROOT:$PATH"

out="$repo_root/artifacts/pack-verify"
rm -rf "$out"
mkdir -p "$out"

failures=0
pack_one() {
  local rel="$1"
  local csproj="$repo_root/$rel"
  [[ -f "$csproj" ]] || return 0
  local label="$(dirname "$rel")"
  local log
  log="$(mktemp)"
  echo "==> pack $label"
  if dotnet pack "$csproj" -c Release -o "$out" --no-restore >"$log" 2>&1; then
    :
  else
    dotnet restore "$csproj" >/dev/null
    if ! dotnet pack "$csproj" -c Release -o "$out" >"$log" 2>&1; then
      echo "✗ $label: pack failed" >&2
      tail -25 "$log" >&2
      failures=$((failures + 1))
      rm -f "$log"
      return
    fi
  fi
  local warns errors
  warns="$(rg -o '[0-9]+ Warning\(s\)' "$log" | tail -1 | rg -o '^[0-9]+' || echo 0)"
  errors="$(rg -o '[0-9]+ Error\(s\)' "$log" | tail -1 | rg -o '^[0-9]+' || echo 0)"
  if [[ "${warns:-0}" -gt 0 ]] || [[ "${errors:-0}" -gt 0 ]]; then
    echo "✗ $label: $errors error(s), $warns warning(s)" >&2
    rg ' warning | error ' "$log" | head -20 >&2 || true
    failures=$((failures + 1))
  else
    echo "✓ $label"
  fi
  rm -f "$log"
}

# Representative publish matrix (full list mirrors publish-packages.yml)
pack_one "src/TheNerdCollective.MudComponents.DesignTokens/TheNerdCollective.MudComponents.DesignTokens.csproj"
pack_one "src/TheNerdCollective.MudComponents.Shared/TheNerdCollective.MudComponents.Shared.csproj"
pack_one "src/TheNerdCollective.Blazor.Observability/TheNerdCollective.Blazor.Observability.csproj"
pack_one "src/TheNerdCollective.Services/TheNerdCollective.Services.csproj"

if [[ "$failures" -gt 0 ]]; then
  echo "verify-pack-zero-warnings failed ($failures project(s))." >&2
  exit 1
fi

echo "verify-pack-zero-warnings: sample pack targets OK."