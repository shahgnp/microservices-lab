#!/usr/bin/env bash
#
# Load generator for Lab 1.
#
# Hammers /Reports/Daily (the deliberately expensive in-memory aggregation)
# with several concurrent background workers while simultaneously measuring
# order-submission latency through the Orders API. The point is to show that
# one module's heavy page measurably degrades another module's request
# latency when they share one process and one connection pool.
#
# Requires only curl and a running instance of the app (default http://localhost:5000).
#
# Usage:
#   ./load-test.sh [base_url]
#

set -u

BASE="${1:-http://localhost:5000}"
REPORT="$BASE/Reports/Daily"
ORDERS_API="$BASE/api/orders"
WORKERS="${WORKERS:-32}"
DURATION_SECONDS="${DURATION_SECONDS:-12}"
SAMPLE_COUNT="${SAMPLE_COUNT:-20}"

# ---- helpers --------------------------------------------------------------

now_ms() {
    python3 -c 'import time; print(int(time.time()*1000))' 2>/dev/null \
        || date +%s%3N
}

# Continuous background hammering of the report page.
start_load() {
    local duration_ms=$1
    local run_until=$(( $(now_ms) + duration_ms ))
    while (( $(now_ms) < run_until )); do
        local i
        for ((i = 0; i < WORKERS; i++)); do
            curl -s -o /dev/null "$REPORT" > /dev/null &
        done
        wait
    done &
    LOAD_PID=$!
}

stop_load() {
    [ -n "${LOAD_PID:-}" ] && kill "$LOAD_PID" 2>/dev/null
    wait 2>/dev/null
}

# Median latency over SAMPLE_COUNT order submissions, in ms.
sample_latency() {
    local times=()
    local i
    for ((i = 0; i < SAMPLE_COUNT; i++)); do
        local start end
        start=$(now_ms)
        curl -s -o /dev/null -X POST "$ORDERS_API" \
            -H "Content-Type: application/json" \
            -d '{"trader":"Load Probe","commodity":"Intraday","volume":10,"price":99.0,"side":"Buy"}'
        end=$(now_ms)
        times+=($((end - start)))
    done
    printf '%s\n' "${times[@]}" | sort -n | \
        awk '{ a[NR]=$1 } END { if (NR%2) print a[(NR+1)/2]; else print (a[NR/2]+a[NR/2+1])/2 }'
}

# ---- main -----------------------------------------------------------------

echo "== Electricity Trading Platform load test =="
echo "Base URL : $BASE"
echo "Workers  : $WORKERS (concurrent /Reports/Daily requests)"
echo ""

echo "Warming up..."
curl -s -o /dev/null "$BASE/health" || { echo "App not reachable at $BASE"; exit 1; }
curl -s -o /dev/null "$REPORT"

echo ""
echo "--- Baseline: order-submission latency (no report load) ---"
baseline=$(sample_latency)
echo "Median order submission latency: ${baseline} ms"

echo ""
echo "--- Under load: order latency sampled while /Reports/Daily is hammered for ${DURATION_SECONDS}s ---"
start_load $((DURATION_SECONDS * 1000))
during=$(sample_latency)
stop_load

echo "Median order submission latency: ${during} ms"

echo ""
echo "== Result =="
awk -v b="$baseline" -v d="$during" '
BEGIN {
    ratio = (b > 0) ? d / b : 0
    printf "Baseline median : %s ms\n", b
    printf "Under-load      : %s ms\n", d
    printf "Slowdown        : %.2fx\n", ratio
    if (ratio >= 1.5) print "Measurable degradation confirmed."
    else print "No significant degradation observed (try more WORKERS or a longer DURATION_SECONDS)."
}'
