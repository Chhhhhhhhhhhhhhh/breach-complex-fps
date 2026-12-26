# Bake the three exterior placards from the game's own typeface. Run at the project root.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$fonts=[Drawing.Text.PrivateFontCollection]::new()
$fonts.AddFontFile((Resolve-Path 'Assets/TacOps/UI/Fonts/Rajdhani-Bold.ttf').Path)
$style=[Drawing.FontStyle]::Bold
if(!$fonts.Families[0].IsStyleAvailable($style)){$style=[Drawing.FontStyle]::Regular}
function Write-SignText($value,$px,$py,$size,$brush) {
    $font=[Drawing.Font]::new($fonts.Families[0],$size,$style,[Drawing.GraphicsUnit]::Pixel)
    $gfx.DrawString($value,$font,$brush,$px,$py,[Drawing.StringFormat]::GenericTypographic)
    $font.Dispose()
}
function New-SignInk($hex) { [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#'+$hex)) }
$dark=New-SignInk '142533'
$ivory=New-SignInk 'E4E7DF'
$amber=New-SignInk 'FF9528'
$line=New-SignInk '54646B'
$thin=New-SignInk '273D49'
$null=New-Item 'Assets/Resources/Encore' -ItemType Directory -Force
for($i=0;$i -lt 3;$i++) {
    $id=@('09','07','03')[$i]
    $title=@('BREACH HOUSE','HARBOR DEPOT','KILLHOUSE')[$i]
    $aux=@('ENGINEERING   /   WORKSHOP','FREIGHT   /   LOGISTICS','COURTYARD   /   TRAINING')[$i]
    $bitmap=[Drawing.Bitmap]::new(1536,384)
    $gfx=[Drawing.Graphics]::FromImage($bitmap)
    $gfx.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $gfx.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $gfx.Clear($dark.Color)
    $gfx.FillRectangle($thin,12,12,1512,360)
    $gfx.FillRectangle($dark,21,21,1494,342)
    $gfx.FillRectangle($amber,24,24,356,336)
    $gfx.FillRectangle($line,418,106,1040,4)
    $gfx.FillRectangle($amber,418,106,210,4)
    Write-SignText $id 39 12 286 $dark
    Write-SignText 'I K    /    P O R T     A U T H O R I T Y' 422 39 43 $ivory
    Write-SignText $title 414 92 157 $ivory
    Write-SignText $aux 424 274 51 $amber
    for($j=0;$j -lt 6;$j++) {
        $x=1212+41*$j
        $gfx.FillPolygon($amber,[Drawing.Point[]]@([Drawing.Point]::new($x,323),[Drawing.Point]::new(($x+32),265),[Drawing.Point]::new(($x+52),265),[Drawing.Point]::new(($x+20),323)))
    }
    for($j=0;$j -lt 26;$j++) {$gfx.FillRectangle($ivory,(1160+$j*11),50,(4+$j%3*2),36)}
    foreach($x in 34,369,1498){foreach($y in 32,340){$gfx.FillEllipse($line,$x,$y,10,10)}}
    $bitmap.Save((Join-Path $pwd "Assets/Resources/Encore/Yard$i.png"),[Drawing.Imaging.ImageFormat]::Png)
    $gfx.Dispose()
    $bitmap.Dispose()
}
$fonts.Dispose()
foreach($ink in $dark,$ivory,$amber,$line,$thin) {$ink.Dispose()}
