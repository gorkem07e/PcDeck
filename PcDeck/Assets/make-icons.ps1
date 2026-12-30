# PcDeck logolarını (A, B, C) üretir: her biri için .ico (16-256 px), 512 px .png ve .svg
# Kullanım:  powershell -ExecutionPolicy Bypass -File Assets\make-icons.ps1
Add-Type -AssemblyName PresentationCore, WindowsBase
$out = $PSScriptRoot

function New-Brush($hex) { $b = [System.Windows.Media.SolidColorBrush]([System.Windows.Media.ColorConverter]::ConvertFromString($hex)); $b.Freeze(); $b }

# Her logo 160x160 birimlik tuvalde tanımlı: [tür, parametreler...]
$logos = @{
  a = @(
    @('rect', 0,0,160,160,36,'#0B0C10'),
    @('rect', 28,28,46,46,12,'#1F232C'),
    @('rect', 86,28,46,46,12,'#22D3EE'),
    @('rect', 28,86,46,46,12,'#1F232C'),
    @('line', 'M35,111 L44,111 L49,98 L56,122 L61,106 L67,106', 3.5, '#22D3EE'),
    @('rect', 86,86,46,46,12,'#1F232C'),
    @('circle', 109,109,7,'#F472B6'))
  b = @(
    @('rect', 0,0,160,160,36,'#0B0C10'),
    @('rect', 28,28,104,104,26,'#1A1D24'),
    @('line', 'M44,84 L64,84 L74,60 L88,110 L100,76 L116,76', 7, '#22D3EE'),
    @('circle', 114,48,6,'#FBBF24'))
  c = @(
    @('rect', 0,0,160,160,36,'#0B0C10'),
    @('rect', 25,25,30,30,8,'#60A5FA'),
    @('rect', 65,25,30,30,8,'#22D3EE'),
    @('rect', 105,25,30,30,8,'#1F232C'),
    @('rect', 25,65,30,30,8,'#A78BFA'),
    @('rect', 65,65,30,30,8,'#34D399'),
    @('rect', 105,65,30,30,8,'#1F232C'),
    @('rect', 25,105,30,30,8,'#F472B6'),
    @('rect', 65,105,30,30,8,'#1F232C'),
    @('rect', 105,105,30,30,8,'#1F232C'))
}

function Render-Png($shapes, [int]$size) {
  $dv = New-Object System.Windows.Media.DrawingVisual
  $dc = $dv.RenderOpen()
  $s = $size / 160.0
  $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform $s, $s))
  foreach ($sh in $shapes) {
    switch ($sh[0]) {
      'rect'   { $dc.DrawRoundedRectangle((New-Brush $sh[6]), $null, (New-Object System.Windows.Rect $sh[1],$sh[2],$sh[3],$sh[4]), $sh[5], $sh[5]) }
      'circle' { $dc.DrawEllipse((New-Brush $sh[4]), $null, (New-Object System.Windows.Point $sh[1],$sh[2]), $sh[3], $sh[3]) }
      'line'   {
        $pen = New-Object System.Windows.Media.Pen (New-Brush $sh[3]), $sh[2]
        $pen.StartLineCap = 'Round'; $pen.EndLineCap = 'Round'; $pen.LineJoin = 'Round'
        $dc.DrawGeometry($null, $pen, [System.Windows.Media.Geometry]::Parse($sh[1])) }
    }
  }
  $dc.Pop(); $dc.Close()
  $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
  $rtb.Render($dv)
  $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
  $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
  $ms = New-Object System.IO.MemoryStream
  $enc.Save($ms)
  ,$ms.ToArray()
}

function To-Svg($shapes) {
  $parts = foreach ($sh in $shapes) {
    switch ($sh[0]) {
      'rect'   { "<rect x=`"$($sh[1])`" y=`"$($sh[2])`" width=`"$($sh[3])`" height=`"$($sh[4])`" rx=`"$($sh[5])`" fill=`"$($sh[6])`"/>" }
      'circle' { "<circle cx=`"$($sh[1])`" cy=`"$($sh[2])`" r=`"$($sh[3])`" fill=`"$($sh[4])`"/>" }
      'line'   { "<path d=`"$($sh[1])`" fill=`"none`" stroke=`"$($sh[3])`" stroke-width=`"$($sh[2])`" stroke-linecap=`"round`" stroke-linejoin=`"round`"/>" }
    }
  }
  "<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 160 160`">" + ($parts -join '') + "</svg>"
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
foreach ($name in $logos.Keys) {
  $shapes = $logos[$name]
  $pngs = foreach ($sz in $sizes) { ,(Render-Png $shapes $sz) }

  # ICO: PNG sıkıştırılmış girişler (Windows Vista+)
  $fs = [System.IO.File]::Create((Join-Path $out "logo-$name.ico"))
  $bw = New-Object System.IO.BinaryWriter $fs
  $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
  $offset = 6 + 16 * $sizes.Count
  for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $data = $pngs[$i]
    $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz }))); $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length); $bw.Write([uint32]$offset)
    $offset += $data.Length
  }
  foreach ($d in $pngs) { $bw.Write([byte[]]$d) }
  $bw.Close()

  [System.IO.File]::WriteAllBytes((Join-Path $out "logo-$name.png"), (Render-Png $shapes 512))
  [System.IO.File]::WriteAllText((Join-Path $out "logo-$name.svg"), (To-Svg $shapes))
  "logo-$name hazır"
}
