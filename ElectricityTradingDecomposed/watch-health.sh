#!/usr/bin/env bash
#
# Side-by-side health monitor for the decomposition demo (Demo 5).
#
# Polls the monolith's /health and one or two Pricing service /health
# endpoints once a second and prints them side by side in the terminal.
#
# Usage:
#   ./watch-health.sh [monolith] [pricing-1] [pricing-2]
#
# Defaults:
#   monolith  -> http://localhost:5000
#   pricing-1 -> http://localhost:5200
#   pricing-2 -> (optional) e.g. http://localhost:5201 for the scaling demo
#
# Stop with Ctrl+C.

set -u

MONO="${1:-http://localhost:5000}"
PRICING_1="${2:-http://localhost:5200}"
PRICING_2="${3:-}"

probe() {
    curl -s -m 2 "$1/health" 2>/dev/null || echo "DOWN (unreachable)"
}

printf '%-9s | %-55s | %-55s | %-55s\n' "time" "MONOLITH" "PRICING-1" "PRICING-2"
printf -- '----------------------------------------------------------------------------------------------------------------------------------------------------------------\n'

while true; do
    now=$(date +%H:%M:%S)
    m=$(probe "$MONO")
    p1=$(probe "$PRICING_1")

    if [ -n "$PRICING_2" ]; then
        p2=$(probe "$PRICING_2")
    else
        p2="(not started)"
    fi

    printf '%-9s | %-55s | %-55s | %-55s\n' "$now" "$m" "$p1" "$p2"
    sleep 1
done
