param(
    [ValidatePattern('^[a-z-]+$')] [string] $Scene = 'soundings',
    [switch] $XRay,
    [string] $ShofliDll,
    [ValidateSet('auto','cells','low','medium','high','native')] [string] $Detail,
    [switch] $Live,
    [ValidateSet('flight','waterline','dive')] [string] $View = 'waterline',
    [switch] $Night,
    [ValidateRange(32, 512)] [int] $Columns = 120,
    [ValidateRange(16, 160)] [int] $Rows = 40
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'This visual check requires Windows Terminal on Windows.' }
$root = Split-Path $PSScriptRoot -Parent
$app = Join-Path $root 'src/Masrah.Playground/bin/Release/net10.0/Masrah.Playground.dll'
if ($ShofliDll) { $app = (Resolve-Path -LiteralPath $ShofliDll).Path }
if (-not (Test-Path $app)) { throw 'Build the Release configuration first.' }
$OutputPath = Join-Path $root "artifacts/preview/windows-terminal-$Scene.png"
if ($Detail) {
    if ($Scene -ne 'soundings' -or $ShofliDll) { throw '-Detail is for Soundings.' }
    $lighting = if ($Night) { 'night' } else { 'day' }
    if ($Live) { $lighting += '-live' }
    $OutputPath = Join-Path $root "artifacts/preview/windows-terminal-$Scene-$View-$lighting-$Detail.png"
}
[IO.Directory]::CreateDirectory((Split-Path $OutputPath -Parent)) | Out-Null
$title = 'Masrah ' + [Guid]::NewGuid().ToString('N').Substring(0, 8)

Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class CardWindowCapture {
    public delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    public static IntPtr Find(string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((window, parameter) => {
            var text = new StringBuilder(512);
            GetWindowText(window, text, text.Capacity);
            if (text.ToString().Contains(title)) { found = window; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@

[CardWindowCapture]::SetProcessDpiAwarenessContext([IntPtr]::new(-4)) | Out-Null
$dotnet = (Get-Command dotnet).Source
$extra = if ($XRay) { '--xray' } else { '' }
if ($Detail) {
    $extra += " --detail $Detail --view $View"
    if (!$Live) { $extra += ' --no-motion' }
}
if ($Night) { $extra += ' --night' }
$originalWindow = [CardWindowCapture]::GetForegroundWindow()
$parameters = if ($ShofliDll) {
    # Passing the built-in demo source starts the scripted watch immediately.
    '--demo --no-motion --no-history --image sixel https://youtu.be/Sh0fl1Demo0'
} else { "$Scene $extra --duration 4" }
$arguments = "-w new --pos 80,80 --size $Columns,$Rows new-tab --title `"$title`" --suppressApplicationTitle -d `"$root`" `"$dotnet`" `"$app`" $parameters"
Start-Process wt.exe -ArgumentList $arguments | Out-Null
$watch = [Diagnostics.Stopwatch]::StartNew()
$window = [IntPtr]::Zero
while ($window -eq [IntPtr]::Zero -and $watch.Elapsed.TotalSeconds -lt 7) {
    Start-Sleep -Milliseconds 100
    $window = [CardWindowCapture]::Find($title)
}
if ($window -eq [IntPtr]::Zero) { throw 'The preview window did not appear.' }
if ($originalWindow -ne [IntPtr]::Zero) {
    [CardWindowCapture]::SetForegroundWindow($originalWindow) | Out-Null
}

function Save-Window([string] $Path) {
    if ([CardWindowCapture]::Find($title) -ne $window) { throw 'Preview window was closed.' }
    $rect = [CardWindowCapture+Rect]::new()
    [CardWindowCapture]::GetWindowRect($window, [ref] $rect) | Out-Null
    $bitmap = [Drawing.Bitmap]::new($rect.Right - $rect.Left, $rect.Bottom - $rect.Top)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $dc = $graphics.GetHdc()
        try { $captured = [CardWindowCapture]::PrintWindow($window, $dc, 2) }
        finally { $graphics.ReleaseHdc($dc) }
        if (-not $captured) { throw 'Windows could not capture the preview window.' }
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
        Write-Host "Captured the actual Windows Terminal window: $Path"
    }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
}
try {
    if ($ShofliDll) {
        # Wait for all baseline stills so paired captures show the same two times.
        Start-Sleep -Milliseconds ([Math]::Max(0, 12000 - [int]$watch.ElapsedMilliseconds))
        Save-Window ($OutputPath.Replace('.png','-filmstrip.png'))
        Start-Sleep -Milliseconds ([Math]::Max(0, 24000 - [int]$watch.ElapsedMilliseconds))
        Save-Window ($OutputPath.Replace('.png','-verdict.png'))
    } else {
        Start-Sleep -Milliseconds $(if ($Detail) { 2350 } else { 1200 })
        Save-Window $OutputPath
        # Let --duration end the app, exercising normal terminal cleanup as well.
        Start-Sleep -Milliseconds ([Math]::Max(0, 5500 - [int]$watch.ElapsedMilliseconds))
    }
}
finally {
    # Only the uniquely titled preview window created above can be closed here.
    if ([CardWindowCapture]::Find($title) -ne [IntPtr]::Zero) {
        [CardWindowCapture]::PostMessage($window, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    }
}
