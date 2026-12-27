param(
    [string]$Installer = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts\QRch-Installer.exe')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms

$testDir = Join-Path 'C:\Users\Arjun\AppData\Local\Temp\opencode' 'qr-install-test'
$startMenuLink = Join-Path (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs') 'QRch.lnk'
$desktopLink = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'QRch.lnk'
$regPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\QRch'

function Find-ByAutoId($root, $id) {
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}
function Get-Text($el) {
    try { return $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
    catch { return $el.Current.Name }
}

$failures = @()
function Assert($condition, $label, $detail) {
    if ($condition) { "PASS  $label" }
    else { "FAIL  $label :: $detail"; $script:failures += $label }
}

# Cleanup any prior test state
if (Test-Path $testDir) { Remove-Item $testDir -Recurse -Force }
Remove-Item $startMenuLink, $desktopLink -Force -ErrorAction SilentlyContinue
Remove-Item $regPath -Recurse -Force -ErrorAction SilentlyContinue

$proc = Start-Process -FilePath $Installer -PassThru
for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Milliseconds 500
    $proc.Refresh()
    if ($proc.HasExited) { throw "Installer exited early with code $($proc.ExitCode)" }
    if ($proc.MainWindowHandle -ne [IntPtr]::Zero) { break }
}
Start-Sleep -Seconds 1
try {
    $win = [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
    Assert ($null -ne $win) 'Installer window opened' 'no window'
    $pathBox = Find-ByAutoId $win 'PathBox'
    $desktopCheck = Find-ByAutoId $win 'DesktopCheck'
    $installBtn = Find-ByAutoId $win 'InstallButton'
    $status = Find-ByAutoId $win 'StatusText'
    $success = Find-ByAutoId $win 'SuccessPanel'

    $pathBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($testDir)
    $desktopCheck.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 300

    $installBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 500
        if ($success.Current.IsOffscreen -eq $false -or (Get-Text $status) -match 'failed') { break }
    }

    $statusText = Get-Text $status
    "INFO  installer status: $statusText"
    Assert ($statusText -match 'Done') 'Install completed' "status='$statusText'"
    Assert (Test-Path (Join-Path $testDir 'QRch.exe')) 'QRch.exe installed' 'missing'
    Assert (Test-Path (Join-Path $testDir 'Uninstall.exe')) 'Uninstall.exe installed' 'missing'
    Assert (Test-Path $startMenuLink) 'Start Menu shortcut created' 'missing'
    Assert (Test-Path $desktopLink) 'Desktop shortcut created' 'missing'
    Assert (Test-Path $regPath) 'Uninstall registry entry created' 'missing'

    # Launch installed app
    $app = Start-Process -FilePath (Join-Path $testDir 'QRch.exe') -PassThru
    Start-Sleep -Seconds 3
    $appWin = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
    Assert ($null -ne $appWin -and $appWin.Current.Name -match 'QRch') 'Installed app launches' "name='$($appWin.Current.Name)'"
    $app.CloseMainWindow() | Out-Null
    Start-Sleep -Milliseconds 400
    if (-not $app.HasExited) { $app.Kill() }
}
finally {
    $proc.CloseMainWindow() | Out-Null
    Start-Sleep -Milliseconds 400
    if (-not $proc.HasExited) { $proc.Kill() }
}

# Test uninstall via installed Uninstall.exe --uninstall (dismiss its confirmation dialog)
$uninstaller = Join-Path $testDir 'Uninstall.exe'
if (Test-Path $uninstaller) {
    $u = Start-Process -FilePath $uninstaller -ArgumentList '--uninstall' -PassThru
    Start-Sleep -Seconds 3
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep -Seconds 2
    if (-not $u.HasExited) { $u.Kill() }
    Assert (-not (Test-Path $regPath)) 'Uninstall removed registry entry' 'still present'
    Assert (-not (Test-Path $startMenuLink)) 'Uninstall removed Start Menu shortcut' 'still present'
    Assert (-not (Test-Path $desktopLink)) 'Uninstall removed Desktop shortcut' 'still present'
    Assert (-not (Test-Path (Join-Path $testDir 'QRch.exe'))) 'Uninstall removed QRch.exe' 'still present'
    if (Test-Path $testDir) { Remove-Item $testDir -Recurse -Force -ErrorAction SilentlyContinue }
}

""
if ($failures.Count -gt 0) { "FAILURES: $($failures -join ', ')"; exit 1 }
else { 'ALL INSTALLER CHECKS PASSED' }
