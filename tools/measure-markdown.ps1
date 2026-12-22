[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $ReadmdDll,
    [ValidateRange(1, 50000)][int] $Paragraphs = 10000,
    [ValidateRange(20, 500)][int] $Columns = 100,
    [ValidateRange(0, 500)][int] $FixedWidth = 0,
    [switch] $Masrah
)

# Use a fresh pwsh (.NET 10 or newer) process per build. Both DLLs already expose a headless
# test driver. Invoke exactly that path, with no external images, theme probes or terminal I/O.
$ErrorActionPreference = 'Stop'
$bin = Split-Path (Resolve-Path $ReadmdDll) -Parent
foreach ($library in 'Markdig','SkiaSharp','TextMateSharp','TextMateSharp.Grammars','Readmd.Core','Readmd.Diagrams','Readmd.Terminal') {
    $assembly = [Reflection.Assembly]::LoadFrom((Join-Path $bin "$library.dll"))
}
$type = $assembly.GetType('Readmd.Terminal.TerminalViewer', $true)
$create = $type.GetMethod('CreateHeadless', [Reflection.BindingFlags]'Static,NonPublic')
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$options = [Readmd.Terminal.TerminalViewerOptions]::new()
$options.FilePath = 'local.md'
$options.GraphicsMode = 'None'
$options.SolidBackground = $true
$options.RememberPosition = $false
if ($FixedWidth) { $options.MaxWidth = $FixedWidth }
if ($Masrah) { $options.UseMasrah = $true }
$paragraph = 'Masrah is a .NET 10 library for interactive terminal applications, procedural graphics and animation. Start with a widget, mix in a pixel shader, or take control of the cell buffer. The core has no external runtime package dependencies.'
$text = "# Masrah`n`n" + (($paragraph + "`n`n") * $Paragraphs)
$view = $create.Invoke($null, [object[]]@($text, 120, 40, $true, $options, 'local.md'))
$resize = $type.GetMethod('Resize', $instance).CreateDelegate([Action[int,int]], $view)
$draw = $type.GetMethod('Draw', $instance).CreateDelegate([Action], $view)
$resize.Invoke(($Columns + 1), 40)
foreach ($i in 1..15) { $draw.Invoke() }
$timer = [Diagnostics.Stopwatch]::new()
$reflowMs = @()
$reflowMiB = @()
foreach ($i in 0..5) {
    $before = [GC]::GetAllocatedBytesForCurrentThread()
    $timer.Restart()
    $resize.Invoke(($Columns + ($i % 2)), 40)
    $timer.Stop()
    $reflowMiB += [Math]::Round(([GC]::GetAllocatedBytesForCurrentThread() - $before) / 1MB, 2)
    $reflowMs += [Math]::Round($timer.Elapsed.TotalMilliseconds, 2)
}
$before = [GC]::GetAllocatedBytesForCurrentThread()
$timer.Restart()
for ($i = 0; $i -lt 200; ++$i) { $draw.Invoke() }
$timer.Stop()
$drawBytes = [Math]::Round(([GC]::GetAllocatedBytesForCurrentThread() - $before) / 200)
$heap = [GC]::GetTotalMemory($true)
[pscustomobject]@{
    Paragraphs = $Paragraphs
    Columns = $Columns
    FixedWidth = $FixedWidth
    Masrah = $Masrah.IsPresent
    ReflowMs = $reflowMs
    ReflowMiB = $reflowMiB
    DrawMeanUs = [Math]::Round($timer.Elapsed.TotalMicroseconds / 200, 2)
    DrawMeanBytes = $drawBytes
    WholeHostHeapMiB = [Math]::Round($heap / 1MB, 2)
} | ConvertTo-Json -Compress
$view.DisposeAsync().AsTask().GetAwaiter().GetResult() | Out-Null
