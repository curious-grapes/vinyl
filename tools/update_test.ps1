# Updates a real Vinyl to a trial version by pressing the button in its title bar, and checks what is there afterwards.
# Usage:  powershell -File tools/package.ps1 -Out dist                               the version to start from
#         powershell -File tools/package.ps1 -Out dist\trial -Version 99.0.0         the version to update to
#         powershell -File tools/update_test.ps1 -From dist -To dist\trial [-Kind portable] [-Cpu x86 or arm64]
# Everything happens in a temporary folder with its own settings. Kind "setup" installs Vinyl for a moment, so it stops when you have it installed.
param([Parameter(Mandatory)][string]$From, [Parameter(Mandatory)][string]$To, [ValidateSet('setup', 'portable')][string]$Kind = 'setup', [ValidateSet('x64', 'x86', 'arm64')][string]$Cpu = 'x64', [string]$Shot)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$From = (Resolve-Path $From).Path; $To = (Resolve-Path $To).Path
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{9E0B8C53-6D0F-4C0E-9B57-3B1F6C7D2A41}_is1'
if ($Kind -eq 'setup' -and (Test-Path $entry)) { throw 'Vinyl is installed on this computer. Remove it first, or test with -Kind portable' }

$dir = Join-Path ([IO.Path]::GetTempPath()) ('vinyl update ' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$app = "$dir\Vinyl"; $site = "$dir\site"; $h = "$dir\home $([char]0xE9)"
$null = New-Item $h, $site, "$dir\Music" -ItemType Directory
[IO.File]::WriteAllText("$h\settings.json", '{"Version":3,"Volume":37,"Muted":true,"Banner":false,"MediaKeys":false,"CloseToTray":true,"Theme":"light","WinX":60,"WinY":60,"WinW":1100,"WinH":700}')
$server = $null
$mine = { Get-CimInstance Win32_Process -Filter "Name='Vinyl.exe'" | Where-Object { $_.ExecutablePath -eq "$app\Vinyl.exe" } }

function Until($what, $seconds, $test) {
    $end = (Get-Date).AddSeconds($seconds)
    while ($true) { $r = & $test; if ($r) { return $r }; if ((Get-Date) -gt $end) { throw "Timed out: $what" }; Start-Sleep -Milliseconds 200 }
}
function Find($process, $name) {
    $process.Refresh(); if ($process.HasExited -or $process.MainWindowHandle -eq 0) { return }
    $c = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $name)
    try { [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle).FindFirst('Descendants', $c) } catch { }
}

try {
    # an answer like GitHub's, from this computer
    $name = if ($Kind -eq 'setup') { "Vinyl-setup-$Cpu.exe" } else { "Vinyl-portable-$Cpu.zip" }
    Copy-Item "$To\$name" $site
    $l = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, 0); $l.Start(); $port = $l.LocalEndpoint.Port; $l.Stop()
    $new = [Diagnostics.FileVersionInfo]::GetVersionInfo("$To\$Cpu\Vinyl\Vinyl.exe").ProductVersion
    @{ tag_name = "v$new"; assets = @(@{ name = $name; size = (Get-Item "$site\$name").Length; browser_download_url = "http://127.0.0.1:$port/$name"
        digest = 'sha256:' + (Get-FileHash "$site\$name").Hash.ToLower() }) } | ConvertTo-Json -Depth 5 | Set-Content "$site\latest.json" -Encoding ascii
    $server = Start-Process python -ArgumentList '-I', '-m', 'http.server', $port, '--bind', '127.0.0.1', '--directory', "`"$site`"" -PassThru -WindowStyle Hidden

    if ($Kind -eq 'setup') {
        $s = Start-Process "$From\$name" -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$app`"" -PassThru -Wait
        if ($s.ExitCode) { throw "The setup ended with code $($s.ExitCode)" }
    }
    else { & "$env:SystemRoot\System32\tar.exe" -xf "$From\$name" -C $dir; Set-Content "$app\my notes.txt" 'stays' }
    $env:VINYL_UPDATES = "http://127.0.0.1:$port/latest.json"
    $p = Start-Process "$app\Vinyl.exe" -ArgumentList '--library', "`"$dir\Music`"", '--home', "`"$h`"" -PassThru
    $was = $p.MainModule.FileVersionInfo.ProductVersion
    $button = Until 'the update button' 40 { Find $p 'Update Vinyl' }
    if ($Shot) {
        Add-Type -AssemblyName System.Drawing
        Add-Type 'using System; using System.Runtime.InteropServices; public static class Win { [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags); }'
        $r = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle).Current.BoundingRectangle
        $bmp = New-Object Drawing.Bitmap([int]$r.Width, [int]$r.Height); $g = [Drawing.Graphics]::FromImage($bmp); $dc = $g.GetHdc()
        $null = [Win]::PrintWindow($p.MainWindowHandle, $dc, 2); $g.ReleaseHdc($dc); $bmp.Save($Shot)
    }
    $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); $t = Get-Date
    if (!$p.WaitForExit(60000)) { throw 'The old Vinyl is still open' }
    $n = Until 'the new Vinyl' 60 { & $mine }
    $q = Get-Process -Id $n.ProcessId
    $null = Until 'the note about the update' 40 { Find $q 'Vinyl is up to date' }
    "$Kind ${Cpu}: $was to $($q.MainModule.FileVersionInfo.ProductVersion) in $([int]((Get-Date) - $t).TotalSeconds) s"

    if ($q.MainModule.FileVersionInfo.ProductVersion -ne $new) { throw 'It is still the old version' }
    if ($n.CommandLine -notlike "*--library*$dir\Music*--home*$h*") { throw "Started with other arguments: $($n.CommandLine)" }
    if (Find $q 'Update Vinyl') { throw 'The button is still there' }
    $null = Until 'cleaning up' 20 { !(Test-Path (Join-Path ([IO.Path]::GetTempPath()) 'Vinyl-update')) -and !(Test-Path "$app\update-*") }
    if ($Kind -eq 'portable' -and !(Test-Path "$app\my notes.txt")) { throw 'A file of the user is gone' }
    if ($Kind -eq 'setup' -and (Get-ItemProperty $entry).DisplayVersion -ne $new) { throw 'Windows lists the old version' }
    $missing = Get-ChildItem "$To\$Cpu\Vinyl" -Recurse -File | Where-Object { $f = $app + $_.FullName.Substring("$To\$Cpu\Vinyl".Length); !(Test-Path $f) -or (Get-FileHash $f).Hash -ne (Get-FileHash $_.FullName).Hash }
    if ($missing) { throw "Not the files of the new version: $($missing.Name -join ', ')" }

    $q.Kill(); $q.WaitForExit()
    $set = Get-Content "$h\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($set.Volume -ne 37 -or $set.Theme -ne 'light' -or !$set.CloseToTray) { throw 'Settings are gone' }
    if (Test-Path "$h\errors.log") { throw "Errors:`n" + (Get-Content "$h\errors.log" -Raw) }

    if ($Kind -eq 'setup') {
        $s = Start-Process "$app\unins000.exe" -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru -Wait
        $null = Until 'removing it' 30 { !(Test-Path $entry) -and !(Test-Path "$app\Vinyl.exe") }
        $left = Get-ChildItem $app -Recurse -ErrorAction SilentlyContinue
        if ($left) { throw "Left after removing: $($left.Name -join ', ')" }
        if (!(Test-Path "$h\settings.json")) { throw 'Removing Vinyl took the settings along' }
        if (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Vinyl.lnk") { throw 'The Start menu entry is still there' }
    }
    'Update test ok'
}
finally {
    foreach ($x in & $mine) { Stop-Process -Id $x.ProcessId -Force -ErrorAction SilentlyContinue }
    if ($server -and !$server.HasExited) { $server.Kill() }
    Start-Sleep 1
    if ($Kind -eq 'setup' -and (Test-Path "$app\unins000.exe")) { Start-Process "$app\unins000.exe" -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait }
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
}
