# Side-by-side health monitor for the decomposition demo (Demo 5).
#
# Polls the monolith's /health and one or two Pricing service /health
# endpoints once a second and prints them side by side in the terminal.
#
# Usage:
#   .\watch-health.ps1 [[-Monolith] url] [[-Pricing1] url] [[-Pricing2] url]
#
# Defaults:
#   Monolith  -> http://localhost:5000
#   Pricing1  -> http://localhost:5200
#   Pricing2  -> (optional) e.g. http://localhost:5201 for the scaling demo
#
# Stop with Ctrl+C.

param(
    [string]$Monolith = "http://localhost:5000",
    [string]$Pricing1 = "http://localhost:5200",
    [string]$Pricing2 = ""
)

function Probe([string]$baseUrl) {
    try {
        $r = Invoke-WebRequest -Uri "$baseUrl/health" -UseBasicParsing -TimeoutSec 2
        return $r.Content
    } catch {
        return "DOWN (unreachable)"
    }
}

Write-Host ("{0,-9} | {1,-55} | {2,-55} | {3,-55}" -f "time", "MONOLITH", "PRICING-1", "PRICING-2")
Write-Host "----------------------------------------------------------------------------------------------------------------------------------------------------------------"

while ($true) {
    $now = Get-Date -Format "HH:mm:ss"
    $m = Probe $Monolith
    $p1 = Probe $Pricing1
    $p2 = if ($Pricing2) { Probe $Pricing2 } else { "(not started)" }

    Write-Host ("{0,-9} | {1,-55} | {2,-55} | {3,-55}" -f $now, $m, $p1, $p2)
    Start-Sleep -Seconds 1
}
