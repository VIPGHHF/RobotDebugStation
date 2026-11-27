param(
    [string]$McpExe = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if ([string]::IsNullOrWhiteSpace($McpExe)) {
    $McpExe = Join-Path $root "bin\Release\net48\RobotDebugStation.Mcp.exe"
}
if (-not (Test-Path -LiteralPath $McpExe -PathType Leaf)) {
    throw "MCP executable not found: $McpExe"
}

$sample = Join-Path $root "Samples\baseline_now.csv"
$escaped = $sample.Replace("\", "\\")
$messages = @(
    '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}',
    '{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}',
    '{"jsonrpc":"2.0","id":3,"method":"resources/list","params":{}}',
    ('{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"list_channels","arguments":{}}}'),
    ('{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"analyze_csv","arguments":{"path":"' + $escaped + '","channels":["pitch","gyroY"],"start_s":3,"end_s":8}}}'),
    '{"jsonrpc":"2.0","id":6,"method":"resources/read","params":{"uri":"robotdebug://channels"}}'
)

$lines = $messages | & $McpExe --mcp-stdio
if ($LASTEXITCODE -ne 0) { throw "MCP exited with $LASTEXITCODE" }
$responses = @($lines | ForEach-Object { $_ | ConvertFrom-Json })

if ($responses.Count -lt 6) { throw "Expected 6 MCP responses, got $($responses.Count)." }
if ($responses[0].result.serverInfo.name -ne "robot-debug-station") { throw "initialize failed." }
if ($responses[0].result.serverInfo.version -ne "0.3.0") { throw "Unexpected MCP version: $($responses[0].result.serverInfo.version)" }
if ($responses[1].result.tools.Count -lt 6) { throw "tools/list returned too few tools." }
if ($responses[2].result.resources.Count -lt 3) { throw "resources/list returned too few resources." }

$channelJson = $responses[3].result.structuredContent | ConvertTo-Json -Depth 20
if ($channelJson -notmatch 'q1_cmd') { throw "q1 command normalization missing." }
if ($channelJson -notmatch 'vel1_out') { throw "derived wheel speed missing." }
if ($channelJson -notmatch 'trim_int') { throw "T33 adaptive trim field missing." }
if ($channelJson -notmatch 'lqr_active') { throw "LQR derived state missing." }

$analysis = $responses[4].result.structuredContent
$pitch = $analysis.stats | Where-Object { $_.key -eq "pitch" }
if ($null -eq $pitch) { throw "pitch statistics missing." }
if ([math]::Abs([double]$pitch.sigma - 0.17435) -gt 0.005) {
    throw "pitch sigma regression: expected ~0.17435, got $($pitch.sigma)"
}
if ($analysis.spectra[0].peaks.Count -lt 1) { throw "FFT returned no peak." }
if ($null -eq $analysis.health.score) { throw "Explainable health score missing." }
if ($null -eq $analysis.lqr_trend) { throw "LQR trend object missing." }
if ($responses[5].result.contents[0].text -notmatch 'q1_cmd') { throw "resources/read failed." }

Write-Host "PASS initialize"
Write-Host "PASS tools/list ($($responses[1].result.tools.Count) tools)"
Write-Host "PASS resources/list ($($responses[2].result.resources.Count) resources)"
Write-Host "PASS channel registry"
Write-Host "PASS explainable health score $($analysis.health.score)"
Write-Host "PASS LQR trend object"
Write-Host "PASS pitch sigma $([math]::Round([double]$pitch.sigma, 6))"
Write-Host "PASS FFT peak $([math]::Round([double]$analysis.spectra[0].peaks[0].frequency_hz, 3)) Hz"
Write-Host "PASS resources/read"
