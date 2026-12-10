#!/usr/bin/env bash
# Generates demo lender files and drops them into the inbox (<INBOX>/<LENDERCODE>/), then waits for the
# API's inbox watcher to pick them up. Used by the `seed` service in docker-compose.yml.
set -euo pipefail

inbox="${INBOX:-/data/inbox}"
rows="${SEED_ROWS:-2000}"
error_rate="${SEED_ERROR_RATE:-0.03}"
seed="${SEED:-42}"
timeout_s="${SEED_WAIT_SECONDS:-180}"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

dotnet /app/LoanTracker.DataGen.dll --lender all --rows "$rows" --error-rate "$error_rate" --seed "$seed" --out "$work"

dropped=()
for file in "$work"/*; do
  name="$(basename "$file")"
  case "$name" in *.truth*) continue ;; esac # ground-truth manifests stay out of the inbox
  code="${name%%_*}"
  mkdir -p "$inbox/$code"
  # Write under a dot-name the watcher ignores, then rename: the watcher never sees a half-written file.
  cp "$file" "$inbox/$code/.$name.part"
  mv "$inbox/$code/.$name.part" "$inbox/$code/$name"
  dropped+=("$inbox/$code/$name")
  echo "seed: dropped $name into $inbox/$code/"
done

echo "seed: waiting up to ${timeout_s}s for the API inbox watcher to import ${#dropped[@]} files..."
for ((i = 0; i < timeout_s; i++)); do
  remaining=0
  for f in "${dropped[@]}"; do [[ -e "$f" ]] && remaining=$((remaining + 1)); done
  if ((remaining == 0)); then
    echo "seed: all files picked up. Results:"
    find "$inbox" -mindepth 3 -maxdepth 3 -newer "$work" -type f ! -name '*.error.txt' -printf '  %P\n' | sort
    exit 0
  fi
  sleep 1
done

echo "seed: timed out; $remaining file(s) still in the inbox. Is Inbox__Enabled=true on the api service?" >&2
exit 1
