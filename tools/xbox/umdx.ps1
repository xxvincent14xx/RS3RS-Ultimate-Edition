param([string]$Umd, [string]$Out)
# Extrait une archive UMOD (Unreal 2, .umd Xbox) : pied de 20 octets (A3 C5 E3 9F, position du repertoire), repertoire = noms + position + taille + drapeaux
$b = [IO.File]::ReadAllBytes($Umd)
if ([BitConverter]::ToUInt32($b, $b.Length - 20) -ne [Convert]::ToUInt32('9FE3C5A3',16)) { throw "pas une archive UMOD" }
$p = [BitConverter]::ToInt32($b, $b.Length - 16)
function Read-Idx { $b0 = $b[$script:p]; $script:p++; $v = $b0 -band 0x3F; if ($b0 -band 0x40) { $sh = 6; do { $bx = $b[$script:p]; $script:p++; $v = $v -bor (($bx -band 0x7F) -shl $sh); $sh += 7 } while (($bx -band 0x80) -and $sh -lt 27) }; if ($b0 -band 0x80) { -$v } else { $v } }
$n = Read-Idx; $count = 0
for ($i = 0; $i -lt $n; $i++) {
  $len = Read-Idx; $name = [Text.Encoding]::ASCII.GetString($b, $p, $len - 1); $p += $len
  $off = [BitConverter]::ToInt32($b, $p); $size = [BitConverter]::ToInt32($b, $p + 4); $p += 12
  $dest = Join-Path $Out $name; New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
  $f = [IO.File]::Create($dest); $f.Write($b, $off, $size); $f.Close(); $count++
}
"$count fichiers extraits dans $Out"
