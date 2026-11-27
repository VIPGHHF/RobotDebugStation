param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist\RobotDebugStation"
$version = "0.3.1"

Push-Location $root
try {
    dotnet build ".\RobotDebugStation.csproj" -c $Configuration -v:minimal
    if ($LASTEXITCODE -ne 0) { throw "GUI build failed." }

    dotnet build ".\RobotDebugStation.Mcp.csproj" -c $Configuration -v:minimal
    if ($LASTEXITCODE -ne 0) { throw "MCP build failed." }

    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    $buildDir = Join-Path $root "bin\$Configuration\net48"
    Copy-Item -LiteralPath (Join-Path $buildDir "RobotDebugStation.exe") -Destination $dist -Force
    Copy-Item -LiteralPath (Join-Path $buildDir "RobotDebugStation.Mcp.exe") -Destination $dist -Force
    Copy-Item -LiteralPath (Join-Path $root "DIST_README.md") -Destination (Join-Path $dist "README.md") -Force
    $optionalDocs = @(
        "WORKBUDDY_HANDOFF.md",
        "CODEX_HANDOFF_0.2.0.md",
        "CODEX_HANDOFF_0.2.1.md",
        "CODEX_HANDOFF_0.3.0.md"
    )
    foreach ($doc in $optionalDocs) {
        $source = Join-Path $root $doc
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            Copy-Item -LiteralPath $source -Destination $dist -Force
        }
    }
    Copy-Item -LiteralPath (Join-Path $root "THIRD_PARTY_NOTICES.md") -Destination $dist -Force
    Copy-Item -LiteralPath (Join-Path $root "Assets\Icons\FLUENTUI_EMOJI_LICENSE.txt") -Destination $dist -Force
    Copy-Item -LiteralPath (Join-Path $root "mcp.codex.toml.example") -Destination $dist -Force
    Copy-Item -LiteralPath (Join-Path $root "mcp.workbuddy.json.example") -Destination $dist -Force
    Copy-Item -LiteralPath (Join-Path $root "Register-MCP.ps1") -Destination $dist -Force

    & (Join-Path $dist "Register-MCP.ps1")

    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $root "RobotDebugStation-v$version-win64.zip"
    $stream = [System.IO.File]::Open($zip, [System.IO.FileMode]::Create, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    $archive = New-Object System.IO.Compression.ZipArchive($stream, [System.IO.Compression.ZipArchiveMode]::Create, $false)
    foreach ($file in (Get-ChildItem -LiteralPath $dist -Recurse -File)) {
        $relative = $file.FullName.Substring($dist.Length).TrimStart('\').Replace('\', '/')
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive, $file.FullName, "RobotDebugStation/$relative",
            [System.IO.Compression.CompressionLevel]::Optimal)
    }
    $archive.Dispose()
    $stream.Dispose()

    Write-Host ""
    Write-Host "Build complete:"
    Write-Host "  GUI:  $dist\RobotDebugStation.exe"
    Write-Host "  MCP:  $dist\RobotDebugStation.Mcp.exe"
    Write-Host "  Codex MCP config:    $dist\mcp.codex.toml"
    Write-Host "  WorkBuddy MCP config: $dist\mcp.workbuddy.json"
    Write-Host "  Package:             $zip"
}
finally {
    Pop-Location
}
