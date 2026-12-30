# Moves the song of a running Vinyl through Windows' media sessions, the way a media flyout (ModernFlyouts) does.
# Usage: powershell -ExecutionPolicy Bypass -File tools/media_check.ps1      (a song must be open; it moves in that song)
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null=[Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager,Windows.Media.Control,ContentType=WindowsRuntime]
$asTask=([System.WindowsRuntimeSystemExtensions].GetMethods()|?{$_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0]
function Await($op,[type]$t){ $k=$asTask.MakeGenericMethod($t).Invoke($null,@($op)); $null=$k.Wait(5000); $k.Result }
$mgr=Await ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]::RequestAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager])
$v=$mgr.GetSessions()|?{$_.SourceAppUserModelId -match 'vinyl'}|select -First 1
if(!$v){ 'No Vinyl session'; exit 1 }
function Show($w){ $l=$v.GetTimelineProperties(); $i=$v.GetPlaybackInfo(); '{0,-22} {1:n1} of {2:n1} s, can move: {3}, {4}' -f $w,$l.Position.TotalSeconds,$l.MaxSeekTime.TotalSeconds,$i.Controls.IsPlaybackPositionEnabled,$i.PlaybackStatus }
function MoveSong($s){ $r=Await ($v.TryChangePlaybackPositionAsync([long]($s*1e7))) ([bool]); Start-Sleep -m 700; Show "moved to $s ($r)" }
Show 'now'; Start-Sleep 2; Show 'two seconds later'
MoveSong 60; MoveSong 100
1..5|%{ $to=30+$_; 1..15|%{ $null=$v.TryChangePlaybackPositionAsync([long](($to-15+$_)*1e7)); Start-Sleep -m 15 }; Start-Sleep -m 600; Show "after a drag to $to" }
$null=Await ($v.TryPauseAsync()) ([bool]); Start-Sleep -m 500; Show 'paused'; MoveSong 50
$null=Await ($v.TryPlayAsync()) ([bool]); Start-Sleep 2; Show 'playing again'
