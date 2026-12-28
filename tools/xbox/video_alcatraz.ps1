# Video du briefing d'Alcatraz : Videos/Alcatraz_Intro.bik du disque Xbox -> ..\Videos\Alcatraz.bik du jeu PC.
# Le cadre du briefing PC fait 438x230 et le jeu affiche la video a sa taille reelle (Canvas.VideoPlay, sans mise a l'echelle).
# Le vieux binkw32.dll du jeu (2003) ne lit que l'ancien Bink 1 (en-tete BIKi) : /Bink1Old et /BinkAudio1Deprecated.
# La video Xbox a 20 pistes son = 5 langues x 4 (avant stereo, centre, LFE, arriere) ; ordre suppose En, Fr, De, Es, It.
# Le francais = pistes 4 (avant) + 5 (centre, les voix) melangees en stereo.
# Outils : RAD Video Tools (radvideo64.exe, gratuit, radgametools.com) ; parametres : -Rad <radvideo64.exe> -Xbox <Alcatraz_Intro.bik>
param([string]$Rad, [string]$Xbox, [int]$Front = 4, [int]$Center = 5)
$ErrorActionPreference = "Stop"
$root = Split-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) -Parent
$w = Join-Path $env:TEMP "r6_video_alcatraz"; New-Item -ItemType Directory -Force $w | Out-Null
function Run-Rad($a) { $p = Start-Process $Rad -ArgumentList $a -PassThru -WindowStyle Minimized; if (-not $p.WaitForExit(900000)) { Stop-Process -Id $p.Id -Force; throw "delai depasse" }; if ($p.ExitCode) { throw "radvideo64 code $($p.ExitCode)" } }
Run-Rad @("binkconv", "`"$Xbox`"", "`"$w\front.wav`"", "/NoVideo", "/InputTrack$Front", "/O", "/#")
Run-Rad @("binkconv", "`"$Xbox`"", "`"$w\center.wav`"", "/NoVideo", "/InputTrack$Center", "/O", "/#")
# melange avant + centre (-3 dB) en stereo 16 bits
function Read-Wav($f) { $b = [IO.File]::ReadAllBytes($f); $p = 12; while ($true) { $id = [Text.Encoding]::ASCII.GetString($b, $p, 4); $len = [BitConverter]::ToInt32($b, $p + 4); if ($id -eq "fmt ") { $ch = [BitConverter]::ToInt16($b, $p + 10); $rate = [BitConverter]::ToInt32($b, $p + 12) }; if ($id -eq "data") { $s = New-Object short[] ([math]::Min($len, $b.Length - $p - 8) / 2); [Buffer]::BlockCopy($b, $p + 8, $s, 0, $s.Length * 2); return @{ S = $s; Ch = $ch; Rate = $rate } }; $p += 8 + $len + ($len -band 1) } }
$f = Read-Wav "$w\front.wav"; $c = Read-Wav "$w\center.wav"
$n = [math]::Min($f.S.Length / $f.Ch, $c.S.Length / $c.Ch); $o = New-Object short[] ($n * 2)
for ($i = 0; $i -lt $n; $i++) { $cc = $c.S[$i * $c.Ch] * 0.7071; for ($k = 0; $k -lt 2; $k++) { $v = $f.S[$i * $f.Ch + [math]::Min($k, $f.Ch - 1)] + $cc; $o[$i * 2 + $k] = [short][math]::Max(-32768, [math]::Min(32767, $v)) } }
$bw = New-Object IO.BinaryWriter([IO.File]::Create("$w\mix.wav")); $dl = $o.Length * 2
$bw.Write([Text.Encoding]::ASCII.GetBytes("RIFF")); $bw.Write([int](36 + $dl)); $bw.Write([Text.Encoding]::ASCII.GetBytes("WAVEfmt ")); $bw.Write([int]16); $bw.Write([int16]1); $bw.Write([int16]2); $bw.Write([int]$f.Rate); $bw.Write([int]($f.Rate * 4)); $bw.Write([int16]4); $bw.Write([int16]16)
$bw.Write([Text.Encoding]::ASCII.GetBytes("data")); $bw.Write([int]$dl); $bb = New-Object byte[] $dl; [Buffer]::BlockCopy($o, 0, $bb, 0, $dl); $bw.Write($bb); $bw.Close()
# le melange est ajoute comme 21e piste, puis la video est recadree (bandes noires retirees) et reencodee
Run-Rad @("binkmix", "`"$Xbox`"", "`"$w\mix.wav`"", "`"$w\plus.bik`"", "/TrackID20", "/O", "/#")
Run-Rad @("binkc", "`"$w\plus.bik`"", "`"$root\Videos\Alcatraz.bik`"", "/InputTrack20", "/Bink1Old", "/BinkAudio1Deprecated", "/OutputSndRate44100", "/Crop0,70,640,336", "/Scale438,230", "/DataRate285000", "/O", "/#")
Remove-Item $w -Recurse -Force
"ecrit : $root\Videos\Alcatraz.bik"
