# Starts a built Vinyl for real with the test library, waits for its window, closes it and looks for errors.
# Usage: powershell -File tools/smoke.ps1 -Exe dist\Vinyl\Vinyl.exe      Settings go to a temporary folder, never to yours.
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$dir = Join-Path ([IO.Path]::GetTempPath()) ('vinyl-smoke-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item "$dir\home" -ItemType Directory | Out-Null
Copy-Item "$repo\testdata\Music" "$dir\Music" -Recurse
Set-Content "$dir\home\settings.json" '{"Version":3,"Muted":true,"Banner":false,"MediaKeys":false,"CloseToTray":false,"CheckUpdates":false}'
$p = Start-Process (Resolve-Path $Exe) -ArgumentList '--library', "`"$dir\Music`"", '--home', "`"$dir\home`"" -PassThru
try {
    $end = (Get-Date).AddSeconds(60)
    while ($p.MainWindowHandle -eq 0) {
        if ($p.HasExited) { throw "Vinyl ended by itself, code $($p.ExitCode)" }
        if ((Get-Date) -gt $end) { throw 'No window after 60 seconds' }
        Start-Sleep -Milliseconds 250; $p.Refresh()
    }
    Start-Sleep 5; $p.Refresh()
    if ($p.HasExited) { throw "Vinyl ended by itself, code $($p.ExitCode)" }
    # the message about a missing .NET is a window too, with the name of the file
    if ($p.MainWindowTitle -eq (Split-Path $Exe -Leaf)) { throw 'Vinyl did not start: the .NET 8 Runtime for this kind of processor is missing' }
    "Window: $($p.MainWindowTitle), version $($p.MainModule.FileVersionInfo.ProductVersion)"
    $null = $p.CloseMainWindow()
    if (!$p.WaitForExit(15000)) { throw 'Vinyl did not close' }
    if (Test-Path "$dir\home\errors.log") { throw "Errors:`n" + (Get-Content "$dir\home\errors.log" -Raw) }
    'Smoke test ok'
}
finally { if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() }; Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue }
