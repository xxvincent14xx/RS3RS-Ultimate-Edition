param([string]$Pkg, [string]$Name, [string]$SrcPng, [int]$CropX, [int]$CropY, [int]$CropW, [int]$CropH, [int]$DstW, [int]$DstH, [string]$Preview)
# Remplace le premier mip d'une texture DXT5 (format 8) d'un paquet UE2 : la zone (0,0,DstW,DstH) recoit le recadrage
# (CropX,CropY,CropW,CropH) de SrcPng agrandi ; le reste de l'image source est garde. Meme taille de donnees, en place.
$t = "C:\Users\vince\AppData\Local\Temp\claude\s\000609648537\scratchpad\pkgtool\PkgTool37.exe"
$exp = & $t exports $Pkg | Where-Object { $_ -match "^Texture $Name " }
$null = $exp -match 'off=(\d+) size=(\d+)'; $off = [int]$Matches[1]
$props = (& $t props $Pkg $Name) -join "`n"
$none = [int]([regex]::Match($props, '@(\d+) None').Groups[1].Value)
$b = [IO.File]::ReadAllBytes($Pkg)
for ($p = $off + $none; $p -lt $off + $none + 24; $p++) { if ($b[$p] -eq 0x40 -and $b[$p+1] -eq 0x80) { $dataPos = $p + 3; break } }
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging;
public static class Dxt5Enc {
  public static Bitmap Compose(string src, int cx, int cy, int cw, int ch, int dw, int dh) {
    var s = new Bitmap(src); var o = new Bitmap(s.Width, s.Height, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(o)) { g.DrawImage(s, 0, 0, s.Width, s.Height); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      g.FillRectangle(Brushes.Black, 0, 0, dw, dh);
      g.DrawImage(s, new Rectangle(0, 0, dw, dh), new Rectangle(cx, cy, cw, ch), GraphicsUnit.Pixel); }
    return o; }
  static int To565(Color c) { return ((c.R * 31 + 127) / 255) << 11 | ((c.G * 63 + 127) / 255) << 5 | ((c.B * 31 + 127) / 255); }
  static Color From565(int c) { return Color.FromArgb(((c >> 11) & 31) * 255 / 31, ((c >> 5) & 63) * 255 / 63, (c & 31) * 255 / 31); }
  public static void Encode(Bitmap bmp, byte[] d, int pos) {
    int p = pos;
    for (int by = 0; by < bmp.Height / 4; by++) for (int bx = 0; bx < bmp.Width / 4; bx++) {
      d[p] = 255; d[p+1] = 255; for (int k = 2; k < 8; k++) d[p+k] = 0; p += 8;
      var px = new Color[16]; int lo = 0, hi = 0; double lmin = 1e9, lmax = -1;
      for (int i = 0; i < 16; i++) { px[i] = bmp.GetPixel(bx*4 + i%4, by*4 + i/4); double l = px[i].R*0.299 + px[i].G*0.587 + px[i].B*0.114; if (l < lmin) { lmin = l; lo = i; } if (l > lmax) { lmax = l; hi = i; } }
      int c0 = To565(px[hi]), c1 = To565(px[lo]);
      if (c0 < c1) { int t = c0; c0 = c1; c1 = t; }
      uint bits = 0;
      if (c0 == c1) { bits = 0; }
      else {
        var a = From565(c0); var b2 = From565(c1);
        var pal = new Color[] { a, b2, Color.FromArgb((2*a.R+b2.R)/3, (2*a.G+b2.G)/3, (2*a.B+b2.B)/3), Color.FromArgb((a.R+2*b2.R)/3, (a.G+2*b2.G)/3, (a.B+2*b2.B)/3) };
        for (int i = 0; i < 16; i++) { int best = 0; int bd = int.MaxValue; for (int k = 0; k < 4; k++) { int dr = px[i].R-pal[k].R, dg = px[i].G-pal[k].G, db = px[i].B-pal[k].B; int dd = dr*dr*3 + dg*dg*4 + db*db*2; if (dd < bd) { bd = dd; best = k; } } bits |= (uint)best << (2*i); } }
      d[p] = (byte)c0; d[p+1] = (byte)(c0 >> 8); d[p+2] = (byte)c1; d[p+3] = (byte)(c1 >> 8);
      var bb = BitConverter.GetBytes(bits); Array.Copy(bb, 0, d, p+4, 4); p += 8;
    } }
}
"@
$img = [Dxt5Enc]::Compose($SrcPng, $CropX, $CropY, $CropW, $CropH, $DstW, $DstH)
if ($Preview) { $img.Save($Preview, [Drawing.Imaging.ImageFormat]::Png) }
[Dxt5Enc]::Encode($img, $b, $dataPos)
[IO.File]::WriteAllBytes($Pkg, $b)
"$Name : zone 0,0,${DstW}x${DstH} remplacee (donnees a $dataPos)"
