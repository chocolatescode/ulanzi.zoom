# Generuje ikony przycisków (144x144 PNG) do images\keys oraz ikony wtyczki.
# Uruchom: powershell -ExecutionPolicy Bypass -File tools\build-icons.ps1
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'images\keys'
New-Item -ItemType Directory -Force $out | Out-Null

$BG = '#1c1c1e'; $IDLE = '#2a2a2d'
$RED = '#d13438'; $GREEN = '#13a10e'; $AMBER = '#e3a21a'; $BLUE = '#2d8cff'

# name, glyph, font (f=Segoe Fluent Icons, e=Segoe UI Emoji, c=kółko), label, tło, kolor glifu, przekreślenie
$icons = @(
  @('mic_on',      0xE720, 'f', 'Mikrofon',    $BG,    '#ffffff', $false),
  @('mic_muted',   0xE720, 'f', 'Wyciszony',   $RED,   '#ffffff', $true),
  @('mic_none',    0xE720, 'f', 'Brak audio',  $IDLE,  '#9a9a9a', $true),
  @('mic_idle',    0xE720, 'f', 'Mikrofon',    $IDLE,  '#7a7a7a', $false),
  @('cam_on',      0xE714, 'f', 'Kamera',      $BG,    '#ffffff', $false),
  @('cam_off',     0xE714, 'f', 'Kamera wył.', $RED,   '#ffffff', $true),
  @('cam_idle',    0xE714, 'f', 'Kamera',      $IDLE,  '#7a7a7a', $false),
  @('share_off',   0xE7F4, 'f', 'Udostępnij',  $BG,    '#ffffff', $false),
  @('share_on',    0xE7F4, 'f', 'Zatrzymaj',   $GREEN, '#ffffff', $false),
  @('share_idle',  0xE7F4, 'f', 'Udostępnij',  $IDLE,  '#7a7a7a', $false),
  @('leave',       0xE778, 'f', 'Opuść',       $RED,   '#ffffff', $false),
  @('end_all',     0xE778, 'f', 'Zakończ',     '#8e1b1f', '#ffffff', $false),
  @('hand_down',   0x270B, 'e', 'Podnieś',     $BG,    '#ffffff', $false),
  @('hand_up',     0x270B, 'e', 'Opuść rękę',  $AMBER, '#1c1c1e', $false),
  @('hand_idle',   0x270B, 'e', 'Ręka',        $IDLE,  '#7a7a7a', $false),
  @('react_4',     0x1F44F, 'e', 'Brawa',      $BG,    '#ffd34d', $false),
  @('react_5',     0x1F44D, 'e', 'Kciuk',      $BG,    '#ffd34d', $false),
  @('react_6',     0x2764,  'e', 'Serce',      $BG,    '#ff4d5e', $false),
  @('react_7',     0x1F602, 'e', 'Śmiech',     $BG,    '#ffd34d', $false),
  @('react_8',     0x1F62E, 'e', 'Wow',        $BG,    '#ffd34d', $false),
  @('react_9',     0x1F389, 'e', 'Hura',       $BG,    '#ff9f43', $false),
  @('mute_all',    0xE74F, 'f', 'Wycisz wsz.', $BG,    '#ffffff', $false),
  @('rec_off',     0,      'c', 'Nagrywaj',    $BG,    '#d13438', $false),
  @('rec_on',      0,      'c', 'Nagrywanie',  $RED,   '#ffffff', $false),
  @('rec_idle',    0,      'c', 'Nagrywaj',    $IDLE,  '#7a7a7a', $false),
  @('participants',0xE716, 'f', 'Uczestnicy',  $BG,    '#ffffff', $false),
  @('chat',        0xE8BD, 'f', 'Czat',        $BG,    '#ffffff', $false),
  @('full_off',    0xE740, 'f', 'Pełny ekran', $BG,    '#ffffff', $false),
  @('full_on',     0xE73F, 'f', 'Okno',        $BLUE,  '#ffffff', $false),
  @('view_gallery',0xE8A9, 'f', 'Galeria',     $BG,    '#ffffff', $false),
  @('view_speaker',0xE77B, 'f', 'Mówca',       $BG,    '#ffffff', $false),
  @('view_idle',   0xE8A9, 'f', 'Widok',       $IDLE,  '#7a7a7a', $false),
  @('show',        0xE8A7, 'f', 'Pokaż Zoom',  $BLUE,  '#ffffff', $false),
  @('custom',      0xE7C9, 'f', 'Zoom',        $BG,    '#ffffff', $false)
)

function Color($hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }
function Glyph([int]$cp) { [char]::ConvertFromUtf32($cp) }

function Draw($name, $cp, $font, $label, $bg, $fg, $slash, $size, $path, $withLabel) {
  $bmp = New-Object System.Drawing.Bitmap $size, $size
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'
  $g.Clear((Color $bg))
  $s = $size / 144.0
  $gy = if ($withLabel) { 18 * $s } else { 26 * $s }
  $gh = 80 * $s
  $rect = New-Object System.Drawing.RectangleF 0, $gy, $size, $gh
  $sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
  $brush = New-Object System.Drawing.SolidBrush (Color $fg)
  if ($font -eq 'c') {
    $d = 52 * $s; $g.FillEllipse($brush, ($size - $d) / 2, $gy + ($gh - $d) / 2, $d, $d)
    if ($name -eq 'rec_on') { $p = New-Object System.Drawing.Pen (Color '#ffffff'), (5 * $s); $d2 = 70 * $s; $g.DrawEllipse($p, ($size - $d2) / 2, $gy + ($gh - $d2) / 2, $d2, $d2) }
  } else {
    $fam = if ($font -eq 'e') { 'Segoe UI Emoji' } else { 'Segoe Fluent Icons' }
    $fs = if ($font -eq 'e') { 50 * $s } else { 56 * $s }
    $f = New-Object System.Drawing.Font $fam, $fs, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $g.DrawString((Glyph $cp), $f, $brush, $rect, $sf)
  }
  if ($slash) {
    $p = New-Object System.Drawing.Pen (Color $fg), (7 * $s); $p.StartCap = 'Round'; $p.EndCap = 'Round'
    $pb = New-Object System.Drawing.Pen (Color $bg), (15 * $s)
    $x1 = 44 * $s; $y1 = $gy + 10 * $s; $x2 = 100 * $s; $y2 = $gy + $gh - 10 * $s
    $g.DrawLine($pb, $x1, $y1, $x2, $y2); $g.DrawLine($p, $x1, $y1, $x2, $y2)
  }
  if ($withLabel) {
    $lf = New-Object System.Drawing.Font 'Segoe UI Semibold', (19 * $s), ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $lr = New-Object System.Drawing.RectangleF 0, (102 * $s), $size, (34 * $s)
    $lb = New-Object System.Drawing.SolidBrush (Color $(if ($fg -eq '#1c1c1e') { '#1c1c1e' } elseif ($bg -eq $IDLE) { '#8a8a8a' } else { '#ffffff' }))
    $g.DrawString($label, $lf, $lb, $lr, $sf)
  }
  $g.Dispose(); $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}

foreach ($i in $icons) {
  Draw $i[0] $i[1] $i[2] $i[3] $i[4] $i[5] $i[6] 144 (Join-Path $out "$($i[0]).png") $true
}
# Przycisk "Rozpocznij spotkanie Zoom": ikona aplikacji z zainstalowanego Zoom.exe + dwuwierszowy podpis.
Add-Type -Namespace W -Name Ico -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint PrivateExtractIcons(string f, int idx, int cx, int cy, IntPtr[] h, uint[] ids, uint n, uint flags);
[DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
'@
function ZoomLogo([int]$px) {
  foreach ($exe in @("$env:APPDATA\Zoom\bin\Zoom.exe", "$env:ProgramFiles\Zoom\bin\Zoom.exe", "${env:ProgramFiles(x86)}\Zoom\bin\Zoom.exe")) {
    if (-not (Test-Path $exe)) { continue }
    $h = New-Object IntPtr[] 1; $ids = New-Object uint32[] 1
    if ([W.Ico]::PrivateExtractIcons($exe, 0, 256, 256, $h, $ids, 1, 0) -ge 1 -and $h[0] -ne [IntPtr]::Zero) {
      $bmp = [System.Drawing.Icon]::FromHandle($h[0]).ToBitmap(); [void][W.Ico]::DestroyIcon($h[0]); return $bmp
    }
  }
  return $null
}
function DrawStart($path) {
  $size = 144
  $bmp = New-Object System.Drawing.Bitmap $size, $size
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'
  $g.Clear((Color $BG))
  $logo = ZoomLogo 256
  if ($logo) { $d = 70; $g.DrawImage($logo, [int](($size - $d) / 2), 10, $d, $d); $logo.Dispose() }
  else {
    $f = New-Object System.Drawing.Font 'Segoe Fluent Icons', 56, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $sf0 = New-Object System.Drawing.StringFormat; $sf0.Alignment = 'Center'; $sf0.LineAlignment = 'Center'
    $g.DrawString((Glyph 0xE714), $f, (New-Object System.Drawing.SolidBrush (Color $BLUE)), (New-Object System.Drawing.RectangleF 0, 10, $size, 70), $sf0)
  }
  $sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
  $lf = New-Object System.Drawing.Font 'Segoe UI Semibold', 17, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
  $wb = New-Object System.Drawing.SolidBrush (Color '#ffffff')
  $g.DrawString('Rozpocznij', $lf, $wb, (New-Object System.Drawing.RectangleF 0, 84, $size, 26), $sf)
  $g.DrawString('spotkanie Zoom', $lf, $wb, (New-Object System.Drawing.RectangleF 0, 108, $size, 26), $sf)
  $g.Dispose(); $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
DrawStart (Join-Path $out 'start.png')

# Ikona wtyczki / kategorii (bez podpisu)
Draw 'plugin' 0xE714 'f' '' $BLUE '#ffffff' $false 144 (Join-Path $root 'images\plugin.png') $false
Draw 'cat' 0xE714 'f' '' $BLUE '#ffffff' $false 56 (Join-Path $root 'images\category.png') $false
"Wygenerowano $($icons.Count) ikon w $out"
