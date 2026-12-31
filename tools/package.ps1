# Builds everything that is offered for download: a setup and a portable zip, each for x64, x86 and arm64.
# Usage: powershell -File tools/package.ps1 [-Out dist] [-Version 1.5.0]      -Version is only for trying out updates.
# Needs Inno Setup 7 (https://jrsoftware.org/isdl.php). The names have no version number, so the links in the README always work.
param([string]$Out = 'dist', [string]$Version, [string[]]$Cpu = @('x64', 'x86', 'arm64'))
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
if (![IO.Path]::IsPathRooted($Out)) { $Out = Join-Path $repo $Out }
if (!$Version) { $Version = ([xml](Get-Content "$repo\src\Vinyl\Version.props")).Project.PropertyGroup.Version }
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source; if (!$dotnet) { $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe" }
$iscc = @("$env:LOCALAPPDATA\Programs", $env:ProgramFiles, ${env:ProgramFiles(x86)}) | ForEach-Object { "$_\Inno Setup 7\ISCC.exe" } | Where-Object { Test-Path $_ } | Select-Object -First 1
if (!$iscc) { throw 'Inno Setup 7 is missing. Get it from https://jrsoftware.org/isdl.php' }

function Run($exe) { & $exe @args; if ($LASTEXITCODE) { throw "$(Split-Path $exe -Leaf) failed with code $LASTEXITCODE" } }

foreach ($c in $Cpu) {
    $dir = "$Out\$c\Vinyl"
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    Run $dotnet build "$repo\src\Vinyl" -c Release -r "win-$c" -o $dir -v q -nologo "-p:Version=$Version"
    $zip = "$Out\Vinyl-portable-$c.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Run "$env:SystemRoot\System32\tar.exe" -a -c -f $zip -C "$Out\$c" Vinyl
    Run $iscc /Qp "/DVersion=$Version" "/DCpu=$c" "/DFrom=$dir" "/O$Out" "$repo\installer\vinyl.iss"
}
Get-ChildItem "$Out\Vinyl-*" -Include '*.exe', '*.zip' | ForEach-Object { '{0,-26} {1,6:0.0} MB' -f $_.Name, ($_.Length / 1MB) }
