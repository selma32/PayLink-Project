param(
    [string]$Url = "http://localhost:8080/api/admin/settings",
    [int]$TargetRps = 100,
    [int]$DurationSeconds = 10
)

Write-Host "Load test: $Url | Target: $TargetRps req/s for ${DurationSeconds}s"

$totalRequests = $TargetRps * $DurationSeconds
$results = [System.Collections.Concurrent.ConcurrentBag[psobject]]::new()
$overallWatch = [System.Diagnostics.Stopwatch]::StartNew()

$runspacePool = [runspacefactory]::CreateRunspacePool(1, 50)
$runspacePool.Open()
$jobs = @()

for ($sec = 0; $sec -lt $DurationSeconds; $sec++) {
    $secStart = $overallWatch.ElapsedMilliseconds
    for ($i = 0; $i -lt $TargetRps; $i++) {
        $ps = [powershell]::Create()
        $ps.RunspacePool = $runspacePool
        [void]$ps.AddScript({
            param($targetUrl, $bag)
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            $code = 0
            $ok = $false
            try {
                $resp = Invoke-WebRequest -Uri $targetUrl -Method Get -UseBasicParsing -TimeoutSec 10
                $code = [int]$resp.StatusCode
                $ok = ($code -ge 200 -and $code -lt 300)
            }
            catch {
                if ($_.Exception.Response) {
                    $code = [int]$_.Exception.Response.StatusCode
                }
            }
            finally {
                $sw.Stop()
                $bag.Add([pscustomobject]@{
                    Ok        = $ok
                    Status    = $code
                    LatencyMs = $sw.Elapsed.TotalMilliseconds
                })
            }
        }).AddArgument($Url).AddArgument($results)

        $jobs += [pscustomobject]@{ PS = $ps; Handle = $ps.BeginInvoke() }
    }

    $elapsedInSec = $overallWatch.ElapsedMilliseconds - $secStart
    $sleepMs = 1000 - $elapsedInSec
    if ($sleepMs -gt 0 -and $sec -lt ($DurationSeconds - 1)) {
        Start-Sleep -Milliseconds $sleepMs
    }
}

foreach ($j in $jobs) {
    $j.PS.EndInvoke($j.Handle) | Out-Null
    $j.PS.Dispose()
}
$overallWatch.Stop()
$runspacePool.Close()
$runspacePool.Dispose()

$all = $results.ToArray()
$succeeded = ($all | Where-Object { $_.Ok }).Count
$failed = $all.Count - $succeeded
$actualRps = [math]::Round($all.Count / $overallWatch.Elapsed.TotalSeconds, 2)
$latencies = $all.LatencyMs | Sort-Object

function Percentile($arr, $p) {
    if ($arr.Count -eq 0) { return 0 }
    $idx = [math]::Ceiling(($p / 100.0) * $arr.Count) - 1
    if ($idx -lt 0) { $idx = 0 }
    return [math]::Round($arr[$idx], 1)
}

Write-Host ""
Write-Host "=== Load Test Results ==="
Write-Host "URL:             $Url"
Write-Host "Total Requests:  $($all.Count) (target: $totalRequests)"
Write-Host "Elapsed Time:    $([math]::Round($overallWatch.Elapsed.TotalSeconds, 2)) s"
Write-Host "Throughput:      $actualRps req/s"
Write-Host "Succeeded (2xx): $succeeded"
Write-Host "Failed:          $failed ($([math]::Round(($failed / [math]::Max($all.Count, 1)) * 100, 2))%)"
Write-Host "Latency p50:     $(Percentile $latencies 50) ms"
Write-Host "Latency p95:     $(Percentile $latencies 95) ms"
Write-Host "Latency p99:     $(Percentile $latencies 99) ms"
Write-Host "Latency max:     $(Percentile $latencies 100) ms"