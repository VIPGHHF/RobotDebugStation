$ErrorActionPreference = "Stop"
$dist = Split-Path -Parent $MyInvocation.MyCommand.Path
$mcp = (Join-Path $dist "RobotDebugStation.Mcp.exe").Replace("\", "/")
if (-not (Test-Path -LiteralPath $mcp -PathType Leaf)) {
    throw "RobotDebugStation.Mcp.exe not found next to this script."
}

$codex = @"
[mcp_servers.robot_debug_station]
command = '$mcp'
args = ['--mcp-stdio']
startup_timeout_sec = 20
"@
$workBuddy = @{
    mcpServers = @{
        "robot-debug-station" = @{
            command = $mcp
            args = @("--mcp-stdio")
            env = @{}
        }
    }
} | ConvertTo-Json -Depth 6

$utf8 = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText((Join-Path $dist "mcp.codex.toml"), $codex, $utf8)
[System.IO.File]::WriteAllText((Join-Path $dist "mcp.workbuddy.json"), $workBuddy, $utf8)

Write-Host "Updated:"
Write-Host "  $(Join-Path $dist 'mcp.codex.toml')"
Write-Host "  $(Join-Path $dist 'mcp.workbuddy.json')"
