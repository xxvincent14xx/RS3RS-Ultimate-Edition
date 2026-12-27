param([string]$Path)
# Lecture de l'en-tete d'un paquet Unreal Engine 2 : noms, imports, exports.
$b = [IO.File]::ReadAllBytes($Path); $script:p = 0
function U32 { $v = [BitConverter]::ToUInt32($b, $script:p); $script:p += 4; $v }
function I32 { $v = [BitConverter]::ToInt32($b, $script:p); $script:p += 4; $v }
function CI {
  $x = $b[$script:p++]; $neg = $x -band 0x80; $v = $x -band 0x3F
  if ($x -band 0x40) { $sh = 6; do { $x = $b[$script:p++]; $v = $v -bor (($x -band 0x7F) -shl $sh); $sh += 7 } while (($x -band 0x80) -and $sh -lt 32) }
  if ($neg) { -$v } else { $v }
}
$tag = U32; $ver = [BitConverter]::ToUInt16($b, 4); $lic = [BitConverter]::ToUInt16($b, 6); $script:p = 8
$flags = U32; $nc = U32; $no = U32; $ec = U32; $eo = U32; $ic = U32; $io = U32
"fichier={0} taille={1:N0} version={2} licence={3} flags=0x{4:X}" -f (Split-Path $Path -Leaf), $b.Length, $ver, $lic, $flags
"noms={0}@0x{1:X} exports={2}@0x{3:X} imports={4}@0x{5:X}" -f $nc, $no, $ec, $eo, $ic, $io
"octets apres la table d'offsets (0x24..0x60) : " + (($b[0x24..0x5F] | % { '{0:X2}' -f $_ }) -join ' ')
$names = New-Object 'System.Collections.Generic.List[string]'
$script:p = $no
try {
  for ($i = 0; $i -lt $nc; $i++) {
    $len = CI; if ($len -le 0 -or $len -gt 256) { throw "longueur de nom invalide ($len) au nom $i, offset 0x$('{0:X}' -f $script:p)" }
    $names.Add([Text.Encoding]::ASCII.GetString($b, $script:p, $len - 1)); $script:p += $len; $null = U32
  }
  "noms lus : OK ; exemples : " + (($names | Select-Object -First 12) -join ', ')
} catch { "ERREUR noms : $_" ; "lus=$($names.Count) ; derniers : " + (($names | Select-Object -Last 5) -join ', ') }
function N($i) { if ($i -ge 0 -and $i -lt $names.Count) { $names[$i] } else { "?$i" } }
$imports = @()
try {
  $script:p = $io
  for ($i = 0; $i -lt $ic; $i++) { $cp = CI; $cn = CI; $pk = I32; $on = CI; $imports += [pscustomobject]@{ ClassPackage = (N $cp); Class = (N $cn); Outer = $pk; Name = (N $on) } }
  "imports lus : OK"
  "--- paquets importes (objets de premier niveau)"; ($imports | Where-Object { $_.Outer -eq 0 } | ForEach-Object { "$($_.Name) ($($_.Class))" }) -join ', '
  "--- classes importees les plus courantes"; $imports | Where-Object { $_.Class -eq 'Class' } | ForEach-Object { $o = $_.Outer; $pkg = if ($o -lt 0) { $imports[-$o - 1].Name } else { '' }; "$pkg.$($_.Name)" } | Sort-Object -Unique | Select-Object -First 60 | ForEach-Object { "  $_" }
} catch { "ERREUR imports : $_" }
try {
  $script:p = $eo; $cls = @{}
  for ($i = 0; $i -lt $ec; $i++) {
    $c = CI; $null = CI; $null = I32; $null = CI; $null = U32; $sz = CI; if ($sz -gt 0) { $null = CI }
    $cn = if ($c -lt 0) { $imports[-$c - 1].Name } elseif ($c -eq 0) { 'Class' } else { 'export' }
    $cls[$cn] = 1 + [int]$cls[$cn]
  }
  "exports lus : OK ; types les plus nombreux :"; $cls.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 15 | ForEach-Object { "  {0,-28} {1}" -f $_.Key, $_.Value }
} catch { "ERREUR exports : $_" }
