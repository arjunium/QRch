param(
    [string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'

$root = Split-Path $MyInvocation.MyCommand.Path -Parent
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Run([string]$file, [string[]]$arguments) {
    "==> $file $($arguments -join ' ')"
    & $file @arguments
    if ($LASTEXITCODE -ne 0) { throw "$file failed with exit code $LASTEXITCODE" }
}

# 1. Icon (needed by both app and installer)
if (-not (Test-Path (Join-Path $root 'QRch\Assets\app.ico'))) {
    Run 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $root 'tools\make-icon.ps1'))
}

# 2. Publish the self-contained app as files (best compression for the installer payload)
$appDir = Join-Path $root 'artifacts\app-dir'
if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force }
Run 'dotnet' @('publish', (Join-Path $root 'QRch\QRch.csproj'), '-c', $Configuration,
    '-p:PublishSingleFile=false', '-o', $appDir)

# 3. Package payload into the installer project
$payload = Join-Path $root 'QRch.Setup\Resources\payload.zip'
$resources = Split-Path $payload -Parent
New-Item -ItemType Directory -Force -Path $resources | Out-Null
if (Test-Path $payload) { Remove-Item $payload -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($appDir, $payload,
    [System.IO.Compression.CompressionLevel]::Optimal, $false)
"==> Payload: $([math]::Round((Get-Item $payload).Length / 1MB, 2)) MB"

# 4. Publish the .exe installer (self-contained single file)
$installerOut = Join-Path $root 'artifacts\installer'
if (Test-Path $installerOut) { Remove-Item $installerOut -Recurse -Force }
Run 'dotnet' @('publish', (Join-Path $root 'QRch.Setup\QRch.Setup.csproj'), '-c', $Configuration, '-o', $installerOut)

$installerExe = Join-Path $root 'artifacts\QRch-Installer.exe'
Copy-Item (Join-Path $installerOut 'QRch.Setup.exe') $installerExe -Force
"==> Installer: $installerExe ($([math]::Round((Get-Item $installerExe).Length / 1MB, 2)) MB)"

# 5. Also publish a standalone single-file app for portable use
$singleDir = Join-Path $root 'artifacts\app'
if (Test-Path $singleDir) { Remove-Item $singleDir -Recurse -Force }
Run 'dotnet' @('publish', (Join-Path $root 'QRch\QRch.csproj'), '-c', $Configuration,
    '-p:PublishSingleFile=true', '-p:EnableCompressionInSingleFile=true', '-o', $singleDir)
"==> Portable app: $(Join-Path $singleDir 'QRch.exe') ($([math]::Round((Get-Item (Join-Path $singleDir 'QRch.exe')).Length / 1MB, 2)) MB)"

""
"BUILD COMPLETE"
"  Installer:  $installerExe"
"  Portable:   $(Join-Path $singleDir 'QRch.exe')"
