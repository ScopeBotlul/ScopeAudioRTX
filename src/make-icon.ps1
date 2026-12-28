# Same five vertical strokes as the mark in the setup window.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$frames = foreach($n in 16,24,32,48,64,128,256) {
    $bmp=[Drawing.Bitmap]::new($n,$n)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform(($n/64),($n/64))
    $p=[Drawing.Drawing2D.GraphicsPath]::new()
    $p.AddArc(2,2,26,26,180,90)
    $p.AddArc(36,2,26,26,270,90)
    $p.AddArc(36,36,26,26,0,90)
    $p.AddArc(2,36,26,26,90,90)
    $p.CloseFigure()
    $fill=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(14,24,34))
    $g.FillPath($fill,$p)
    $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(95,240,208),5.5)
    $pen.StartCap=$pen.EndCap=[Drawing.Drawing2D.LineCap]::Round
    $heights=@(4,12,19,9,4)
    for($i=0;$i -lt 5;$i++){
        $x=14+$i*9
        $g.DrawLine($pen,$x,(32-$heights[$i]),$x,(32+$heights[$i]))
    }
    $ms=[IO.MemoryStream]::new()
    $bmp.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
    [PSCustomObject]@{Size=$n;Data=$ms.ToArray()}
    $ms.Dispose(); $pen.Dispose(); $fill.Dispose(); $p.Dispose(); $g.Dispose(); $bmp.Dispose()
}
$writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PWD 'build\setup.ico')))
try{
    $writer.Write([int16]0); $writer.Write([int16]1); $writer.Write([int16]$frames.Count)
    $offset=6+16*$frames.Count
    foreach($frame in $frames){
        $writer.Write([byte]($frame.Size%256));$writer.Write([byte]($frame.Size%256))
        $writer.Write([int16]0);$writer.Write([int16]1);$writer.Write([int16]32)
        $writer.Write([int]$frame.Data.Length);$writer.Write([int]$offset)
        $offset+=$frame.Data.Length
    }
    foreach($frame in $frames){$writer.Write([byte[]]$frame.Data)}
}finally{$writer.Dispose()}
