param(
    [string]$Exe = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts\app\QRch.exe')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$proc = Start-Process -FilePath $Exe -PassThru
Start-Sleep -Seconds 3

function Find-ByAutoId($root, $id) {
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}

function Get-Text($el) {
    if ($null -eq $el) { return '<missing>' }
    try { return $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
    catch { return $el.Current.Name }
}

$failures = @()
function Assert($condition, $label, $detail) {
    if ($condition) { "PASS  $label" }
    else { "FAIL  $label :: $detail"; $script:failures += $label }
}

try {
    $window = [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
    if ($null -eq $window) { throw 'MainWindow not found' }

    $urlBox     = Find-ByAutoId $window 'UrlTextBox'
    $status     = Find-ByAutoId $window 'StatusText'
    $encoded    = Find-ByAutoId $window 'EncodedText'
    $live       = Find-ByAutoId $window 'LiveLabel'
    $placeholder= Find-ByAutoId $window 'PlaceholderTitle'
    $qrImage    = Find-ByAutoId $window 'QrImage'
    $save       = Find-ByAutoId $window 'SaveButton'
    $copy       = Find-ByAutoId $window 'CopyButton'

    Assert ($null -ne $urlBox -and $null -ne $save -and $null -ne $copy -and $null -ne $qrImage) 'Core controls found' 'missing'
    $valuePattern = $urlBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    function Set-Url([string]$text) {
        $valuePattern.SetValue($text)
        Start-Sleep -Milliseconds 450
    }

    # 1. Empty state
    Set-Url ''
    Assert (-not $save.Current.IsEnabled) 'Empty input disables actions' "Save.IsEnabled=$($save.Current.IsEnabled)"
    Assert ((Get-Text $status) -match 'Type or paste') 'Empty input shows friendly message' "status='$(Get-Text $status)'"
    Assert ((Get-Text $live) -eq 'Waiting') 'Live indicator waiting' "live='$(Get-Text $live)'"

    # 2. Auto https:// on typing
    Set-Url 'example.com'
    Assert ((Get-Text $encoded) -eq 'https://example.com') 'Adds https:// automatically' "encoded='$(Get-Text $encoded)'"
    Assert $save.Current.IsEnabled 'Valid input enables Save' 'Save disabled'
    Assert $copy.Current.IsEnabled 'Valid input enables Copy' 'Copy disabled'
    Assert ((Get-Text $live) -eq 'Live') 'Live preview indicator on' "live='$(Get-Text $live)'"
    "INFO  placeholder offscreen=$($placeholder.Current.IsOffscreen) rect=$([int]$placeholder.Current.BoundingRectangle.Width)x$([int]$placeholder.Current.BoundingRectangle.Height); QR image rect=$([int]$qrImage.Current.BoundingRectangle.Width)x$([int]$qrImage.Current.BoundingRectangle.Height)"

    # 3. Existing https:// is not duplicated
    Set-Url 'https://example.org/path?a=1'
    Assert ((Get-Text $encoded) -eq 'https://example.org/path?a=1') 'Keeps existing https://' "encoded='$(Get-Text $encoded)'"

    # 4. Spaces show friendly message
    Set-Url 'example.com/hello world'
    Assert (-not $save.Current.IsEnabled) 'Whitespace in URL blocked' 'Save still enabled'
    Assert ((Get-Text $status) -match 'spaces') 'Friendly space message' "status='$(Get-Text $status)'"

    # 5. Too-long input shows friendly message
    Set-Url ('https://example.com/' + ('a' * 2400))
    Assert (-not $save.Current.IsEnabled) 'Too-long input disables actions' 'Save still enabled'
    Assert ((Get-Text $status) -match 'too long') 'Friendly too-long message' "status='$(Get-Text $status)'"

    # 6. Copy to clipboard produces an image
    Set-Url 'example.com'
    $copy.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 600
    $img = Get-Clipboard -Format Image -ErrorAction SilentlyContinue
    Assert ($null -ne $img) 'Copy puts image on clipboard' 'no image'
    if ($img) { "INFO  clipboard image: $($img.Width)x$($img.Height)" }
    Assert ((Get-Text $status) -match 'copied') 'Copy status message' "status='$(Get-Text $status)'"

    # 7. Save as PNG via dialog
    $testPng = Join-Path $env:TEMP 'qrlinker-ui-test.png'
    if (Test-Path $testPng) { Remove-Item $testPng -Force }
    $save.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 1200
    [System.Windows.Forms.SendKeys]::SendWait($testPng)
    Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep -Seconds 2
    Assert (Test-Path $testPng) 'Save as PNG wrote file' "missing $testPng"
    if (Test-Path $testPng) {
        $fileImg = [System.Drawing.Image]::FromFile($testPng)
        "INFO  saved PNG: $($fileImg.Width)x$($fileImg.Height), $((Get-Item $testPng).Length) bytes"
        Assert ($fileImg.Width -ge 300 -and $fileImg.Height -ge 300) 'Saved PNG has real resolution' "$($fileImg.Width)x$($fileImg.Height)"
        $fileImg.Dispose()
        Remove-Item $testPng -Force
    }
    Assert ((Get-Text $status) -match 'Saved to') 'Save status message' "status='$(Get-Text $status)'"

    # 8. Responsive layout check
    Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class WinMove {
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);
}
'@
    $saveRect = $save.Current.BoundingRectangle
    $copyRect = $copy.Current.BoundingRectangle
    [WinMove]::MoveWindow($proc.MainWindowHandle, 20, 20, 540, 680, $true) | Out-Null
    Start-Sleep -Milliseconds 600
    $saveRectNarrow = $save.Current.BoundingRectangle
    $copyRectNarrow = $copy.Current.BoundingRectangle
    Assert ($saveRect.Width -gt 150 -and $copyRect.Width -gt 150) 'Wide layout buttons sized' "save=$($saveRect.Width) copy=$($copyRect.Width)"
    Assert ($saveRectNarrow.Width -gt 150 -and $copyRectNarrow.Width -gt 150) 'Narrow layout buttons still sized' "save=$($saveRectNarrow.Width) copy=$($copyRectNarrow.Width)"
    "INFO  wide buttons: $([int]$saveRect.Width)x$([int]$saveRect.Height), narrow: $([int]$saveRectNarrow.Width)x$([int]$saveRectNarrow.Height)"
}
finally {
    if (-not $proc.HasExited) {
        $proc.CloseMainWindow() | Out-Null
        Start-Sleep -Milliseconds 500
        if (-not $proc.HasExited) { $proc.Kill() }
    }
}

""
if ($failures.Count -gt 0) { "FAILURES: $($failures -join ', ')"; exit 1 }
else { 'ALL UI CHECKS PASSED' }
