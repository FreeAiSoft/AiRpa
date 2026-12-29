<#
.SYNOPSIS
    Проверка фона панели «Свойства активности» (WF PropertyInspectorView) на живом дизайнере.

.DESCRIPTION
    Поднимает настоящий WorkflowDesigner, выбирает корень (без выбора инспектор не строит категории),
    кладёт ключи WF ровно те, что объявляет студия (WfDesignerTheme.CreateResourceValues), применяет
    боевой PropertyWindowStyleHelper.SetPropertyStyles и рендерит панель в PNG. Затем считает пиксели
    по цветам тёмной палитры: SurfaceAlt (#2E2E2F) в панели должно быть 0 (это была жалоба «местами фон
    не тот»), а под заголовком каждой категории должна быть одна волосяная линия StudioHairline.

    Скрипт ничего не меняет в репозитории: PNG и отчёт пишутся в tmp\ (папка в .gitignore).

.PARAMETER ActivityKind
    Empty (по умолчанию) — пустая активность с двумя свойствами, либо Sequence — несколько
    категорий и строк свойств.

.PARAMETER DumpTree
    Дополнительно печатает визуальное дерево инспектора с опознавательными цветами ключей WF
    (какой ключ что рисует).

.PARAMETER StudioPath
    Папка со собранной студией. По умолчанию AiRpaStudio\bin\Release.

.EXAMPLE
    powershell -STA -ExecutionPolicy Bypass -File tools\designer-ui-diagnostics\Inspect-PropertyPanel.ps1

.EXAMPLE
    powershell -STA -ExecutionPolicy Bypass -File tools\designer-ui-diagnostics\Inspect-PropertyPanel.ps1 -ActivityKind Sequence -DumpTree
#>
[CmdletBinding()]
param(
    [ValidateSet('Empty', 'Sequence')]
    [string]$ActivityKind = 'Empty',

    [switch]$DumpTree,

    [string]$StudioPath
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName System.Activities
Add-Type -AssemblyName System.Activities.Presentation
try { Add-Type -AssemblyName System.Activities.Core.Presentation } catch { }
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $StudioPath)
{
    $StudioPath = Join-Path $root 'AiRpaStudio\bin\Release'
}

$studioAssembly = Join-Path $StudioPath 'AiRpaStudio.exe'
if (-not (Test-Path $studioAssembly))
{
    throw "Не найдена собранная студия: $studioAssembly (соберите AiRpaStudio в Release)"
}

$asm = [System.Reflection.Assembly]::LoadFrom($studioAssembly)
$paletteType = $asm.GetType('RPA.Helpers.StudioPalette')
$colorsType = $asm.GetType('RPA.Helpers.StudioThemeColors')
$dark = $paletteType.GetProperty('Dark', [System.Reflection.BindingFlags]'Public,NonPublic,Static').GetValue($null, $null)

$app = New-Object System.Windows.Application
$app.ShutdownMode = [System.Windows.ShutdownMode]::OnExplicitShutdown

# 1) Ключи WF — ровно те, что объявляет студия (шрифты, поверхность дизайнера и прочее).
$createValues = $asm.GetType('RPA.Helpers.WfDesignerTheme').GetMethod(
    'CreateResourceValues', [System.Reflection.BindingFlags]'Public,NonPublic,Static')
$values = $createValues.Invoke($null, @($dark))
foreach ($key in $values.Keys)
{
    $app.Resources[$key] = $values[$key]
}
Write-Host ("ключей WF от студии: {0}" -f $values.Count)

# -DumpTree: ключи инспектора перекрываются опознавательными цветами — по ним видно, какой ключ
# рисует каждую зону панели (полосу имени типа, заголовок категории, жёлоб, подложку строк).
if ($DumpTree)
{
    $sentinels = [ordered]@{
        'PropertyInspectorPaneBrushKey'             = @(255, 0, 255)
        'PropertyInspectorBackgroundBrushKey'       = @(0, 255, 0)
        'PropertyInspectorBorderBrushKey'           = @(0, 0, 255)
        'PropertyInspectorTextBrushKey'             = @(255, 255, 0)
        'PropertyInspectorCategoryCaptionTextBrushKey' = @(0, 255, 255)
        'PropertyInspectorPopupBrushKey'            = @(255, 128, 0)
        'PropertyInspectorToolBarBackgroundBrushKey' = @(128, 0, 255)
        'PropertyInspectorToolBarItemHoverBackgroundBrushKey' = @(0, 128, 128)
        'PropertyInspectorToolBarItemSelectedBackgroundBrushKey' = @(128, 0, 0)
        'PropertyInspectorToolBarSeparatorBrushKey' = @(0, 128, 0)
        'PropertyInspectorToolBarTextBoxBorderBrushKey' = @(128, 128, 0)
        'PropertyInspectorSelectedBackgroundBrushKey' = @(64, 64, 64)
        'PropertyInspectorSelectedForegroundBrushKey' = @(192, 192, 192)
    }

    $script:sentinelNames = @{}
    $designerColors = [System.Activities.Presentation.WorkflowDesignerColors]
    foreach ($name in $sentinels.Keys)
    {
        $prop = $designerColors.GetProperty($name, [System.Reflection.BindingFlags]'Public,NonPublic,Static')
        if ($null -eq $prop) { continue }
        $key = $prop.GetValue($null, $null)
        $rgb = $sentinels[$name]
        $sentinelColor = [System.Windows.Media.Color]::FromRgb([byte]$rgb[0], [byte]$rgb[1], [byte]$rgb[2])
        $sentinelBrush = New-Object System.Windows.Media.SolidColorBrush -ArgumentList $sentinelColor
        $sentinelBrush.Freeze()
        # BaseObject обязателен: PowerShell заворачивает результат New-Object в PSObject, и WPF,
        # получив из ресурсов обёртку вместо Brush, молча роняет раскладку инспектора (0x0).
        $app.Resources[$key] = $sentinelBrush.PSObject.BaseObject
        $script:sentinelNames[('{0:X2}{1:X2}{2:X2}' -f $rgb[0], $rgb[1], $rgb[2])] = $name
    }
}

# 2) Живой инспектор свойств: без выбора корня категории и строки не строятся.
$wd = New-Object System.Activities.Presentation.WorkflowDesigner
if ($ActivityKind -eq 'Sequence')
{
    $activity = New-Object System.Activities.Statements.Sequence
    $activity.DisplayName = 'Seq'
}
else
{
    $activity = New-Object System.Activities.ActivityBuilder
    $activity.Name = 'Main'
    $activity.ImplementationVersion = New-Object System.Version(1, 2, 3, 4)
}
$wd.Load($activity)
$modelService = $wd.Context.Services.GetService([System.Activities.Presentation.Services.ModelService])
[System.Activities.Presentation.View.Selection]::SelectOnly($wd.Context, $modelService.Root)
$inspector = $wd.PropertyInspectorView

$window = New-Object System.Windows.Window
$window.Width = 380
$window.Height = 520
$window.Left = -3000
$window.Top = -3000
$window.Content = $inspector
$window.Show()

function Pump([int]$times)
{
    for ($i = 0; $i -lt $times; $i++)
    {
        $frame = New-Object System.Windows.Threading.DispatcherFrame
        [System.Windows.Threading.Dispatcher]::CurrentDispatcher.BeginInvoke(
            [System.Windows.Threading.DispatcherPriority]::Background,
            [System.Windows.Threading.DispatcherOperationCallback] { param($f) $f.Continue = $false; return $null },
            $frame) | Out-Null
        [System.Windows.Threading.Dispatcher]::PushFrame($frame)
        Start-Sleep -Milliseconds 60
    }
}

Pump 20
$window.UpdateLayout()

# Окно висит за экраном: ждём, пока инспектор реально измерен (иначе RenderTargetBitmap получит 0x0).
$wait = 0
while ((([int]$inspector.ActualWidth -lt 1) -or ([int]$inspector.ActualHeight -lt 1)) -and $wait -lt 40)
{
    Pump 2
    $window.UpdateLayout()
    $wait++
}

function Find-Named($element, [string]$name)
{
    if ($null -eq $element) { return }
    if ($element -isnot [System.Windows.Media.Visual]) { return }
    if ($element -is [System.Windows.FrameworkElement] -and $element.Name -eq $name) { $script:foundHeaders.Add($element) }
    $count = [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($element)
    for ($i = 0; $i -lt $count; $i++)
    {
        Find-Named ([System.Windows.Media.VisualTreeHelper]::GetChild($element, $i)) $name
    }
}
if ($DumpTree)
{
    # Дерево с опознавательными цветами: какой ключ WF рисует каждую зону.
    function Describe-Brush($brush)
    {
        if ($null -eq $brush) { return '-' }
        if ($brush -isnot [System.Windows.Media.SolidColorBrush]) { return $brush.GetType().Name }
        $color = $brush.Color
        $hex = '{0:X2}{1:X2}{2:X2}' -f $color.R, $color.G, $color.B
        if ($script:sentinelNames.ContainsKey($hex)) { return ($hex + '=' + $script:sentinelNames[$hex]) }
        return $hex
    }

    function Walk($element, [int]$depth)
    {
        if ($null -eq $element -or $depth -gt 18) { return }
        $line = ('{0}{1}' -f (' ' * $depth), $element.GetType().Name)
        if ($element -is [System.Windows.FrameworkElement] -and $element.Name) { $line += (' #' + $element.Name) }
        if ($element -is [System.Windows.Controls.Control])
        {
            $line += (' bg=' + (Describe-Brush $element.Background))
            $line += (' bd=' + (Describe-Brush $element.BorderBrush))
        }
        elseif ($element -is [System.Windows.Controls.Border])
        {
            $line += (' bg=' + (Describe-Brush $element.Background))
            $line += (' bd=' + (Describe-Brush $element.BorderBrush))
        }
        elseif ($element -is [System.Windows.Shapes.Shape])
        {
            $line += (' fill=' + (Describe-Brush $element.Fill))
        }
        elseif ($element -is [System.Windows.Controls.Panel])
        {
            $line += (' bg=' + (Describe-Brush $element.Background))
        }
        if ($element -is [System.Windows.FrameworkElement])
        {
            $line += (' {0}x{1}' -f [int]$element.ActualWidth, [int]$element.ActualHeight)
            if ($element -is [System.Windows.Controls.TextBlock] -and $element.Text) { $line += (' text=[' + $element.Text + ']') }
        }
        Write-Host $line
        $count = [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($element)
        for ($i = 0; $i -lt $count; $i++)
        {
            Walk ([System.Windows.Media.VisualTreeHelper]::GetChild($element, $i)) ($depth + 1)
        }
    }

    Walk $inspector 0
}

# 3) Темизация панели боевым помощником студии (дважды — как Attach по LayoutUpdated).
$helperType = $asm.GetType('RPA.Helpers.PropertyWindowStyleHelper')
$helper = [System.Activator]::CreateInstance($helperType, $true)
$setStyles = $helperType.GetMethod(
    'SetPropertyStyles',
    [System.Reflection.BindingFlags]'Public,NonPublic,Instance',
    $null,
    [Type[]]@([System.Windows.UIElement], $colorsType),
    $null)
if ($null -eq $setStyles) { throw 'PropertyWindowStyleHelper.SetPropertyStyles(UIElement, StudioThemeColors) не найден' }

$setStyles.Invoke($helper, @($inspector, $dark))
Pump 8
$window.UpdateLayout()
$setStyles.Invoke($helper, @($inspector, $dark))
Pump 4
$window.UpdateLayout()

# 4) Рендер и подсчёт пикселей.
$outDir = Join-Path $root 'tmp'
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }
$png = Join-Path $outDir 'property-panel.png'

$width = [int]$inspector.ActualWidth
$height = [int]$inspector.ActualHeight
Write-Host ("размер инспектора: {0}x{1}" -f $width, $height)
if ($width -lt 1 -or $height -lt 1)
{
    throw 'инспектор свойств не измерен (0x0): проверьте, что выбран корень и окно показано'
}
$bitmap = New-Object System.Windows.Media.Imaging.RenderTargetBitmap -ArgumentList $width, $height, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
$bitmap.Render($inspector)
$encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
$encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
$stream = [System.IO.File]::Create($png)
$encoder.Save($stream)
$stream.Close()
Write-Host ("рендер: {0} ({1}x{2})" -f $png, $width, $height)

$image = New-Object System.Drawing.Bitmap $png
$surface = 0
$surfaceAlt = 0
$separator = 0
for ($y = 0; $y -lt $image.Height; $y++)
{
    for ($x = 0; $x -lt $image.Width; $x++)
    {
        $pixel = $image.GetPixel($x, $y)
        if ($pixel.R -eq 0x1B -and $pixel.G -eq 0x1C -and $pixel.B -eq 0x21) { $surface++ }
        if ($pixel.R -eq 0x2E -and $pixel.G -eq 0x2E -and $pixel.B -eq 0x2F) { $surfaceAlt++ }
        if ($pixel.R -eq 0x37 -and $pixel.G -eq 0x37 -and $pixel.B -eq 0x37) { $separator++ }
    }
}

Write-Host ("пикселей Surface    (#1B1C21, плита панели): {0}" -f $surface)
Write-Host ("пикселей SurfaceAlt (#2E2E2F, чужая полоса): {0}" -f $surfaceAlt)
Write-Host ("пикселей Separator  (#373737, hairline):      {0}" -f $separator)

# 5) Волосяные линии под заголовками категорий.
$script:foundHeaders = New-Object 'System.Collections.Generic.List[object]'
Find-Named $inspector 'ExpandedHeader'
$headers = $script:foundHeaders
foreach ($header in $headers)
{
    $lines = @($header.Children | Where-Object { $_.GetType().Name -eq 'Rectangle' -and $_.Name -eq 'StudioHairline' })
    Write-Host ("заголовок категории {0}x{1}: линий StudioHairline — {2}" -f [int]$header.ActualWidth, [int]$header.ActualHeight, $lines.Count)
}

$window.Close()
$app.Shutdown()

if ($surfaceAlt -ne 0)
{
    throw ("в панели «Свойства активности» остались пиксели SurfaceAlt: {0} — см. {1}" -f $surfaceAlt, $png)
}
