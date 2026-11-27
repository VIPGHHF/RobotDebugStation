param(
    [string]$Exe = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
if ([string]::IsNullOrWhiteSpace($Exe)) {
    $Exe = Join-Path $root "bin\Release\net48\RobotDebugStation.exe"
}
if (-not (Test-Path -LiteralPath $Exe -PathType Leaf)) {
    throw "RobotDebugStation.exe not found: $Exe"
}

$assembly = [Reflection.Assembly]::LoadFrom($Exe)
$type = $assembly.GetType("RobotDebugStation.TelemetryReceiver", $true)
$parse = $type.GetMethods([Reflection.BindingFlags]"Public,Static") |
    Where-Object { $_.Name -eq "ParsePacket" -and $_.GetParameters().Count -eq 1 } |
    Select-Object -First 1
$parseWithError = $type.GetMethods([Reflection.BindingFlags]"Public,Static") |
    Where-Object { $_.Name -eq "ParsePacket" -and $_.GetParameters().Count -eq 2 } |
    Select-Object -First 1
if ($null -eq $parse -or $null -eq $parseWithError) {
    throw "ParsePacket overloads were not found."
}

function Set-U32([byte[]]$Bytes, [int]$Offset, [uint32]$Value) {
    [BitConverter]::GetBytes($Value).CopyTo($Bytes, $Offset)
}

function Set-I16([byte[]]$Bytes, [int]$Offset, [int16]$Value) {
    [BitConverter]::GetBytes($Value).CopyTo($Bytes, $Offset)
}

function New-Frame([int]$Length, [byte]$State, [int16]$X, [int16]$Trim) {
    $bytes = New-Object byte[] $Length
    $bytes[0] = [byte][char]"W"
    $bytes[1] = [byte][char]"L"
    Set-U32 $bytes 2 42
    Set-U32 $bytes 68 1000
    $bytes[72] = 1
    $bytes[74] = 1
    $bytes[151] = 0
    if ($Length -ge 155) {
        $bytes[152] = $State
        Set-I16 $bytes 153 $X
    }
    if ($Length -ge 157) {
        Set-I16 $bytes 155 $Trim
    }
    return $bytes
}

function Parse-Frame([byte[]]$Bytes) {
    return $parse.Invoke($null, @(,$Bytes))
}

$frame152 = New-Frame 152 0 0 0
$result152 = Parse-Frame $frame152
if ($null -eq $result152) { throw "152-byte frame was rejected." }
if ($result152["frame_len"] -ne 152) { throw "152-byte frame_len mismatch." }
if ($result152.ContainsKey("lqr_state")) { throw "152-byte frame unexpectedly exposed lqr_state." }

$frame155 = New-Frame 155 5 1234 0
$result155 = Parse-Frame $frame155
if ($null -eq $result155) { throw "155-byte frame was rejected." }
if ($result155["frame_len"] -ne 155) { throw "155-byte frame_len mismatch." }
if ($result155["lqr_state"] -ne 5) { throw "lqr_state mismatch." }
if ($result155["lqr_active"] -ne 1 -or $result155["gate_block"] -ne 0 -or
    $result155["x_sat"] -ne 1 -or $result155["scale_zero"] -ne 0) {
    throw "lqr_state bit decoding mismatch."
}
if ($result155["x_pos_mm"] -ne 1234) { throw "x_pos_mm mismatch." }

$frame157 = New-Frame 157 9 -250 -125
$result157 = Parse-Frame $frame157
if ($null -eq $result157) { throw "157-byte frame was rejected." }
if ($result157["frame_len"] -ne 157) { throw "157-byte frame_len mismatch." }
if ($result157["trim_int_raw"] -ne -125 -or [math]::Abs($result157["trim_int"] + 1.25) -gt 1e-9) {
    throw "trim_int signed/unit conversion mismatch."
}

$bad = New-Object byte[] 156
$bad[0] = [byte][char]"W"
$bad[1] = [byte][char]"L"
$arguments = New-Object object[] 2
$arguments[0] = [byte[]]$bad
$arguments[1] = [string]""
$badResult = $parseWithError.Invoke($null, $arguments)
if ($null -ne $badResult) { throw "Unknown frame length was not rejected." }
if ($arguments[1] -notmatch "156") { throw "Unknown length message did not include the actual length." }

Write-Host "PASS 152-byte parsing"
Write-Host "PASS 155-byte parsing and LQR bits"
Write-Host "PASS 157-byte trim_int signed conversion"
Write-Host "PASS unknown frame length error: $($arguments[1])"
