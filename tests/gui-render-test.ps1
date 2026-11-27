param(
    [string]$Csv = "",
    [string]$Output = "",
    [string]$Sha = "",
    [string]$FormOutput = "",
    [int]$FormWidth = 1440,
    [int]$FormHeight = 900
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$exe = Join-Path $root "bin\Release\net48\RobotDebugStation.exe"
if ([string]::IsNullOrWhiteSpace($Csv)) {
    $Csv = Join-Path $root "Samples\baseline_now.csv"
}
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw "RobotDebugStation.exe not found: $exe"
}
if (-not (Test-Path -LiteralPath $Csv -PathType Leaf)) {
    throw "CSV not found: $Csv"
}
if ([string]::IsNullOrWhiteSpace($Output)) {
    $Output = Join-Path $root "docs\t32_p2c_render.png"
}
$outputDirectory = Split-Path -Parent $Output
if (-not [string]::IsNullOrWhiteSpace($outputDirectory)) {
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
}

$assembly = [Reflection.Assembly]::LoadFrom($exe)
$csvType = $assembly.GetType("RobotDebugStation.CsvData", $true)
$load = $csvType.GetMethod("Load", [Reflection.BindingFlags]"Public,Static")
$loaded = $load.Invoke($null, @($Csv))
if (-not [string]::IsNullOrWhiteSpace($Sha)) {
    $loaded.Data.FirmwareSha = $Sha
}

$formType = $assembly.GetType("RobotDebugStation.MainForm", $true)
$form = [Activator]::CreateInstance($formType, $true)
try {
    $apply = $formType.GetMethod("ApplyLoadedData", [Reflection.BindingFlags]"NonPublic,Instance")
    $applyArguments = New-Object object[] 2
    $applyArguments[0] = $loaded
    $applyArguments[1] = $false
    try {
        [void]$apply.Invoke($form, $applyArguments)
    }
    catch {
        Write-Error $_.Exception.InnerException.ToString()
        throw
    }

    if (-not [string]::IsNullOrWhiteSpace($FormOutput)) {
        $formOutputDirectory = Split-Path -Parent $FormOutput
        if (-not [string]::IsNullOrWhiteSpace($formOutputDirectory)) {
            New-Item -ItemType Directory -Path $formOutputDirectory -Force | Out-Null
        }
        $form.WindowState = [System.Windows.Forms.FormWindowState]::Normal
        $form.Size = New-Object System.Drawing.Size $FormWidth, $FormHeight
        $settingsField = $formType.GetField("_settings", [Reflection.BindingFlags]"NonPublic,Instance")
        $settings = $settingsField.GetValue($form)
        $autoLoad = $settings.GetType().GetProperty("AutoLoadSample")
        $autoLoad.SetValue($settings, $false, $null)
        $form.Show()
        [System.Windows.Forms.Application]::DoEvents()
        $form.PerformLayout()
        [System.Windows.Forms.Application]::DoEvents()
        $formBitmap = New-Object System.Drawing.Bitmap $FormWidth, $FormHeight
        try {
            $form.DrawToBitmap($formBitmap, (New-Object System.Drawing.Rectangle 0, 0, $FormWidth, $FormHeight))
            $formBitmap.Save($FormOutput, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $formBitmap.Dispose()
        }
        $form.Hide()
    }

    $save = $formType.GetMethod("SaveCurrentPlotPng", [Reflection.BindingFlags]"NonPublic,Instance")
    try {
        $save.Invoke($form, @($Output))
    }
    catch {
        Write-Error $_.Exception.InnerException.ToString()
        throw
    }
}
finally {
    $form.Dispose()
}

if (-not (Test-Path -LiteralPath $Output -PathType Leaf)) {
    throw "PNG was not created."
}
$image = [System.Drawing.Image]::FromFile($Output)
try {
    if ($image.Width -lt 1200 -or $image.Height -lt 700) {
        throw "PNG is unexpectedly small: $($image.Width)x$($image.Height)"
    }
    Write-Host "PASS PNG $($image.Width)x$($image.Height) $Output"
    if (-not [string]::IsNullOrWhiteSpace($FormOutput)) {
        Write-Host "PASS UI $FormOutput"
    }
}
finally {
    $image.Dispose()
}
