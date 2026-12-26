Add-Type -AssemblyName System.Drawing
$stream=[IO.File]::Create((Join-Path $PSScriptRoot 'Mark.ico'))
$writer=[IO.BinaryWriter]::new($stream)
$sizes=@(16,24,32,48,64,128,256)
$writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count)
$pos=6+16*$sizes.Count
$images=@()
foreach($size in $sizes){
    $bmp=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform($size/100,$size/100)
    foreach($item in @(@(4,6,'#FFBA37'),@(27,32,'#F67519'))){
        $x=$item[0];$y=$item[1]
        $path=[Drawing.Drawing2D.GraphicsPath]::new()
        $path.AddArc($x,$y,20,20,180,90);$path.AddArc(($x+48),$y,20,20,270,90)
        $path.AddArc(($x+48),($y+35),20,20,0,90);$path.AddArc($x,($y+35),20,20,90,90);$path.CloseFigure()
        $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($item[2]))
        $g.FillPath($brush,$path)
        $brush.Dispose();$path.Dispose()
    }
    $g.FillRectangle([Drawing.Brushes]::White,42,67,36,6)
    $buf=[IO.MemoryStream]::new();$bmp.Save($buf,[Drawing.Imaging.ImageFormat]::Png)
    $writer.Write([byte]($size%256));$writer.Write([byte]($size%256));$writer.Write([uint16]0)
    $writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([int]$buf.Length);$writer.Write([int]$pos)
    $pos+=$buf.Length;$images+=,$buf.ToArray()
    $g.Dispose();$bmp.Dispose();$buf.Dispose()
}
foreach($bytes in $images){$writer.Write([byte[]]$bytes)}
$writer.Dispose()
