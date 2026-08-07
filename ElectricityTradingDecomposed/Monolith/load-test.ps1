# PowerShell load generator for Lab 1.
#
# Repeatedly hits /Reports/Daily (the deliberately expensive in-memory
# aggregation) with several concurrent background requests and measures
# order-submission latency through the Orders API before and during the load.
# Uses only Invoke-WebRequest. See load-test.sh for the equivalent bash version.
#
# Usage:
#   ./load-test.ps1 [-BaseUrl http://localhost:5000]
#

param(
    [string]$BaseUrl = "http://localhost:5000",
    [int]$Workers = 24,
    [int]$DurationSeconds = 15,
    [int]$SampleCount = 20
)

$Report = "$BaseUrl/Reports/Daily"
$OrdersApi = "$BaseUrl/api/orders"
$DurationMs = $DurationSeconds * 1000

function Measure-Median-Latency {
    $times = @()
    for ($i = 0; $i -lt $SampleCount; $i++) {
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $body = '{"trader":"Load Probe","commodity":"Intraday","volume":10,"price":99.0,"side":"Buy"}'
        Invoke-WebRequest -Uri $OrdersApi -Method Post `
            -ContentType "application/json" -Body $body | Out-Null
        $sw.Stop()
        $times += $sw.ElapsedMilliseconds
    }
    $sorted = $times | Sort-Object
    $n = $sorted.Count
    if ($n % 2 -eq 1) { return $sorted[($n - 1) / 2] }
    return ($sorted[$n / 2 - 1] + $sorted[$n / 2]) / 2
}

function Invoke-LoadWave {
    $jobs = for ($i = 0; $i -lt $Workers; $i++) {
        Start-Job -ScriptBlock {
            param($u)
            try { Invoke-WebRequest -Uri $u -UseBasicParsing | Out-Null } catch { }
        } -ArgumentList $Report
    }
    $jobs | Wait-Job | Out-Null
    $jobs | Remove-Job -Force
}

Write-Host "== Electricity Trading Platform load test =="
Write-Host "Base URL : $BaseUrl"
Write-Host "Workers  : $Workers"
Write-Host ""

Write-Host "Warming up..."
Invoke-WebRequest -Uri "$BaseUrl/health" -UseBasicParsing | Out-Null
Invoke-WebRequest -Uri $Report -UseBasicParsing | Out-Null

Write-Host ""
Write-Host "--- Baseline: order-submission latency (no report load) ---"
$baseline = Measure-Median-Latency
Write-Host "Median order submission latency: $baseline ms"

Write-Host ""
Write-Host "--- Under load: hammering /Reports/Daily for ${DurationSeconds}s ---"
$deadline = (Get-Date).AddMilliseconds($DurationMs)
while ((Get-Date) -lt $deadline) {
    Invoke-LoadWave
}

Write-Host ""
Write-Host "--- Under load: order-submission latency ---"
$during = Measure-Median-Latency
Write-Host "Median order submission latency: $during ms"

Write-Host ""
Write-Host "== Result =="
$ratio = if ($baseline -gt 0) { $during / $baseline } else { 0 }
Write-Host "Baseline median : $baseline ms"
Write-Host "Under-load      : $during ms"
Write-Host "Slowdown        : $([math]::Round($ratio, 2))x"
if ($ratio -ge 1.5) {
    Write-Host "Measurable degradation confirmed."
} else {
    Write-Host "No significant degradation observed (try more Workers or longer Duration)."
}
