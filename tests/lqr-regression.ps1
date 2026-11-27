param(
    [string]$McpExe = "",
    [string]$TelemetryLogs = $env:WHEEL_ROBOT_TELEMETRY_LOGS
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if ([string]::IsNullOrWhiteSpace($McpExe)) {
    $McpExe = Join-Path $root "bin\Release\net48\RobotDebugStation.Mcp.exe"
}
if ([string]::IsNullOrWhiteSpace($TelemetryLogs)) {
    throw "Set -TelemetryLogs or WHEEL_ROBOT_TELEMETRY_LOGS to the directory containing t32_p2c.csv, t32_long.csv and t30_final_dryrun.csv."
}
$p2c = Join-Path $TelemetryLogs "t32_p2c.csv"
$p2 = Join-Path $TelemetryLogs "t32_p2.csv"
$long = Join-Path $TelemetryLogs "t32_long.csv"
$legacy152 = Join-Path $TelemetryLogs "t30_final_dryrun.csv"
foreach ($path in @($McpExe, $p2c, $p2, $long, $legacy152)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required file not found: $path"
    }
}

function Get-Health([string]$Path) {
    $escaped = $Path.Replace("\", "\\")
    $message = '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"health_check","arguments":{"path":"' +
        $escaped + '"}}}'
    $response = $message | & $McpExe --mcp-stdio | ConvertFrom-Json
    return $response.result.structuredContent
}

function Find-Check($Health, [string]$Name) {
    return $Health.health.checks | Where-Object { $_.name -eq $Name } | Select-Object -First 1
}

$healthyLike = Get-Health $p2c
$healthy = Get-Health $p2
$drift = Get-Health $long
$legacy = Get-Health $legacy152

if ($healthy.health.state -ne "Healthy") {
    throw "t32_p2 should be HEALTHY, got $($healthy.health.state)."
}
if ([math]::Abs($healthy.lqr_trend.signed_displacement_mm / 10.0) -gt 0.1) {
    throw "t32_p2 signed displacement is unexpectedly large."
}
if ($healthyLike.health.lqr_score -lt 70) {
    throw "t32_p2c LQR score is unexpectedly low: $($healthyLike.health.lqr_score)"
}
if ($healthyLike.lqr_trend.active_ratio -lt 0.95) {
    throw "t32_p2c LQR active ratio is too low."
}
if ($healthyLike.lqr_trend.scale_zero_ratio -ne 0) {
    throw "t32_p2c contains PID frames in the startup window."
}
$position = Find-Check $healthyLike "稳态位置饱和/越界"
if ($null -eq $position -or -not $position.passed) {
    throw "t32_p2c should pass the bounded-position check."
}
if ($healthyLike.health.state -ne "Degraded") {
    throw "t32_p2c should be DEGRADED because Pitch sigma exceeds 0.5 degrees."
}
$p2cPitch = Find-Check $healthyLike "Pitch 波动"
if ($null -eq $p2cPitch -or $p2cPitch.passed) {
    throw "t32_p2c Pitch warning is missing."
}
$shortDisplacement = Find-Check $healthyLike "短测绝对位移"
if ($null -eq $shortDisplacement -or -not $shortDisplacement.passed) {
    throw "t32_p2c short-test signed displacement should pass."
}
if ([math]::Abs($healthyLike.lqr_trend.signed_displacement_mm / 10.0 - 0.05) -gt 0.03) {
    throw "t32_p2c integral displacement regression: $($healthyLike.lqr_trend.signed_displacement_mm / 10.0) cm"
}

$longDrift = Find-Check $drift "位移速率"
$longPosition = Find-Check $drift "稳态位置饱和/越界"
if ($null -eq $longDrift -or $longDrift.passed) {
    throw "t32_long should fail the displacement-rate check."
}
if ($null -eq $longPosition -or $longPosition.passed) {
    throw "t32_long should fail the bounded-position check."
}
if (-not $drift.lqr_trend.diverging) {
    throw "t32_long divergence flag is missing."
}
if ([math]::Abs($drift.lqr_trend.signed_displacement_mm / 10.0 + 11.55) -gt 0.25) {
    throw "t32_long integral displacement regression: $($drift.lqr_trend.signed_displacement_mm / 10.0) cm"
}
if ([math]::Abs($drift.lqr_trend.displacement_rate_cm_min + 7.37) -gt 0.2) {
    throw "t32_long displacement-rate regression: $($drift.lqr_trend.displacement_rate_cm_min) cm/min"
}
if ($null -ne $legacy.lqr_trend -and $legacy.lqr_trend.available) {
    throw "Legacy 152 data was incorrectly treated as live LQR."
}

Write-Host "PASS t32_p2 HEALTHY with integral displacement"
Write-Host "PASS t32_p2c LQR operational window ($([math]::Round($healthyLike.lqr_trend.active_ratio * 100, 1))% active)"
Write-Host "PASS t32_p2c bounded position ($($position.measured))"
Write-Host "PASS t32_long displacement failure ($($longDrift.measured))"
Write-Host "PASS t32_long position failure ($($longPosition.measured))"
Write-Host "PASS legacy 152 data remains non-LQR"
Write-Host "INFO t32_p2c overall state: $($healthyLike.health.state), score $($healthyLike.health.score)"
