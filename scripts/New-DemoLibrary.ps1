[CmdletBinding()]
param([string]$DemoDirectory = (Join-Path $env:LOCALAPPDATA 'HomeGallery/Demo'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$library = Join-Path $DemoDirectory 'library'
$marker = Join-Path $library '.home-gallery-demo'
if (Test-Path -LiteralPath $marker) {
    if ((Get-Content -Raw -LiteralPath $marker).Trim() -eq 'HomeGallery synthetic demo v1') { return }
    throw 'The requested directory contains an unrecognized library.'
}
if ((Test-Path -LiteralPath $library) -and (Get-ChildItem -Force -LiteralPath $library | Select-Object -First 1)) {
    throw 'Choose an empty directory to generate a demo library.'
}
$ffmpeg = (Get-Command ffmpeg -ErrorAction Stop).Source
$palettes = @(
    @('899CB2','FFD5AB','FBBC78','A2786D','48556A','1D3949'),
    @('293D68','F1B09A','EFA874','887393','4B597C','253654'),
    @('437E91','CFDDBD','FFE3A4','74A9A2','377D82','194456'),
    @('D18874','FFDF9B','FFF09E','D18C66','A35956','553A48'),
    @('7199AD','EDE5D1','FFECC3','9CACAD','657D85','314B54'),
    @('222B54','A491AF','F8D9BB','776D97','494E78','272F52')
)
function Get-Color([string]$hex) { [Drawing.ColorTranslator]::FromHtml('#' + $hex) }
function New-Landscape([string]$relative, [int]$seed, [int]$width, [int]$height) {
    $path = Join-Path $library $relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
    $bmp = [Drawing.Bitmap]::new($width,$height)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $palette = $palettes[$seed % $palettes.Count]
    $random = [Random]::new($seed + 5)
    try {
        $g.SmoothingMode = 'AntiAlias'
        $rect = [Drawing.Rectangle]::new(0,0,$width,$height)
        $sky = [Drawing.Drawing2D.LinearGradientBrush]::new($rect,(Get-Color $palette[0]),(Get-Color $palette[1]),90)
        $g.FillRectangle($sky,$rect)
        $sky.Dispose()
        $sun = [Drawing.SolidBrush]::new((Get-Color $palette[2]))
        $diameter = [int]($width * 0.14)
        $sunX = $width * (0.18 + .56 * $random.NextDouble())
        $g.FillEllipse($sun,[single]$sunX,[single]($height*.17),[single]$diameter,[single]$diameter)
        $sun.Dispose()
        for ($ridge=0; $ridge -lt 3; $ridge++) {
            $points = [Collections.Generic.List[Drawing.PointF]]::new()
            $phase = $random.NextDouble()*6.28
            $steps = 28 + 6*$ridge
            for ($n=0; $n -le $steps; $n++) {
                $fraction = $n / $steps
                $slope = .09*[Math]::Sin(6.8*$fraction+$phase)+.045*[Math]::Cos(13*$fraction+2*$phase)
                $elevation = (.47+.14*$ridge+$slope+.035*$random.NextDouble())*$height
                $points.Add([Drawing.PointF]::new([single]($fraction*$width),[single]$elevation))
            }
            $points.Add([Drawing.PointF]::new($width,$height))
            $points.Add([Drawing.PointF]::new(0,$height))
            $paint = [Drawing.SolidBrush]::new((Get-Color $palette[3+$ridge]))
            $g.FillPolygon($paint,$points.ToArray())
            $paint.Dispose()
        }
        # A small stand of conifers gives each ridge scale.
        $forest = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(105,20,36,47))
        for ($n=0; $n -lt 54; $n++) {
            $x=$random.NextDouble()*$width
            $y=(.87+.10*$random.NextDouble())*$height
            $h=(.018+.065*$random.NextDouble())*$height
            $tri = [Drawing.PointF[]]@([Drawing.PointF]::new($x,$y-$h),[Drawing.PointF]::new($x-$h*.24,$y),[Drawing.PointF]::new($x+$h*.24,$y))
            $g.FillPolygon($forest,$tri)
        }
        $forest.Dispose()
        $bmp.Save($path,[Drawing.Imaging.ImageFormat]::Jpeg)
    } finally { $g.Dispose(); $bmp.Dispose() }
}
$names = @('Copper Pass','Evening Atlas','Tidal Basin','Red Canyon','Glacier Walk','After Sundown','Mountain Window','Violet Hour','Silver Valley','Sandstone Trail','Cloudbreak','Midnight Pines')
for ($i=0;$i -lt $names.Count;$i++) {
    $height = if ($i % 4 -eq 0) { 1120 } else { 640 }
    New-Landscape ('sfw/' + $names[$i] + '.jpg') $i 960 $height
}
New-Landscape 'nsfw/Field studies/First Light.jpg' 14 960 640
New-Landscape 'nsfw/Field studies/Ridgeline.jpg' 13 960 640
New-Landscape 'nsfw/Coastal colors/Blue inlet.jpg' 20 960 640
foreach ($page in @(1,2,3,10)) { New-Landscape "comics/Field notes/The crossing/Page $page.jpg" ($page+18) 680 940 }
Copy-Item -LiteralPath (Join-Path $library 'sfw/Red Canyon.jpg') -Destination (Join-Path $library 'sfw/Red Canyon - copy.jpg')
$still = Join-Path $library 'sfw/Copper Pass.jpg'
$video = Join-Path $library 'sfw/Alpine drift.mp4'
& $ffmpeg -hide_banner -loglevel error -nostdin -n -loop 1 -i $still -vf "scale=500:584,zoompan=z='min(zoom+0.002,1.3)':d=75:s=480x360:fps=24" -t 3 -c:v libx264 -pix_fmt yuv420p -movflags +faststart $video
if ($LASTEXITCODE -ne 0) { throw 'Generating the demo video failed.' }
Set-Content -LiteralPath $marker -Value 'HomeGallery synthetic demo v1' -Encoding ascii
Write-Output "Demo library created in $library."
