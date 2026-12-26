#requires -Version 7
<#
.SYNOPSIS
Takes a picture of every state of the UI, and compares them with earlier ones.
.DESCRIPTION
Made-up data, no headset needed. Takes about half a minute; windows flash by meanwhile.
Run it before and after a change to the UI:

    ./install.ps1 -BuildOnly; ./tools/screenshots.ps1 before
    # change something
    ./install.ps1 -BuildOnly; ./tools/screenshots.ps1 after -Compare before

A spinning ring, or acrylic behind the one window that has the focus, differs every time.
.PARAMETER Out
The folder for the pictures.
.PARAMETER Compare
A folder with earlier ones. Lists those that changed, with how many pixels did.
.PARAMETER App
The folder with the build.
#>
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$Compare,
    [string]$App = "$PSScriptRoot\..\artifacts\App"
)
$ErrorActionPreference = 'Stop'

$assemblies = 'System.Drawing.Common', 'System.Drawing.Primitives', 'System.Private.Windows.GdiPlus',
    'System.Private.Windows.Core'
Add-Type -ReferencedAssemblies $assemblies -TypeDefinition @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;

public static class Screen
{
    private const uint RenderFullContent = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
    [DllImport("user32")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32")] private static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    public static void UseRealPixels() { SetProcessDpiAwarenessContext((IntPtr)(-4)); }

    /// <summary>Saves the process's visible window, without what's behind it.</summary>
    public static bool Capture(int process, string path)
    {
        var window = IntPtr.Zero;
        while ((window = FindWindowEx(IntPtr.Zero, window, "WinUIDesktopWin32WindowClass", null)) != IntPtr.Zero)
        {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != process || !IsWindowVisible(window)) continue;

            Rect rect;
            GetWindowRect(window, out rect);
            using (var picture = new Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top))
            {
                using (var graphics = Graphics.FromImage(picture))
                {
                    var target = graphics.GetHdc();
                    PrintWindow(window, target, RenderFullContent);
                    graphics.ReleaseHdc(target);
                }
                picture.Save(path);
            }
            return true;
        }
        return false;
    }

    /// <returns>How many pixels differ visibly; -1 for another size.</returns>
    public static int Compare(string first, string second)
    {
        using (var a = new Bitmap(first))
        using (var b = new Bitmap(second))
        {
            if (a.Size != b.Size) return -1;
            var different = 0;
            for (var y = 0; y < a.Height; y++)
            for (var x = 0; x < a.Width; x++)
            {
                Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 36) different++;
            }
            return different;
        }
    }
}
'@

$flyout = 'disconnected', 'inuse', 'connecting', 'anc', 'ambient', 'off', 'charging', 'low', 'notworn', 'devices',
    'longnames', 'eq'
$window = 'disconnected', 'inuse', 'ambient', 'devices', 'eq'
$shots = foreach ($theme in 'dark', 'light') {
    $light = $theme -eq 'light' ? ' --light' : ''
    foreach ($state in $flyout) { @{ Name = "flyout-$state-$theme"; Options = "--demo $state --show --pin$light" } }
    foreach ($state in $window) { @{ Name = "app-$state-$theme"; Options = "--demo $state --app$light" } }
    @{ Name = "popup-mode-$theme"; Options = "--demo anc --demo-popup Ambient$light" }
    @{ Name = "popup-busy-$theme"; Options = "--demo anc --demo-popup busy$light" }
    @{ Name = "popup-battery-$theme"; Options = "--demo anc --demo-low 18$light" }
    @{ Name = "shortcut-$theme"; Options = "--demo anc --demo-shortcut$light" }
}

[Screen]::UseRealPixels()
$folder = (New-Item $Out -ItemType Directory -Force).FullName
$atOnce = 4
for ($i = 0; $i -lt $shots.Count; $i += $atOnce) {
    $batch = $shots[$i..($i + $atOnce - 1)] | Where-Object { $_ }
    foreach ($shot in $batch) { $shot.Process = Start-Process "$App\xmbar-flyout.exe" $shot.Options -PassThru }
    Start-Sleep -Milliseconds 2600 # to open and stop moving
    foreach ($shot in $batch) {
        if (-not [Screen]::Capture($shot.Process.Id, "$folder\$($shot.Name).png")) { Write-Warning "$($shot.Name): no window" }
    }
    $batch.Process | Stop-Process -Force -ErrorAction Ignore
}
"$($shots.Count) states in $folder"

if ($Compare) {
    $earlier = (Resolve-Path $Compare).Path
    $changes = $shots.Name | ForEach-Object -ThrottleLimit 8 -Parallel {
        $pixels = [Screen]::Compare("$using:earlier\$_.png", "$using:folder\$_.png")
        if ($pixels) { [pscustomobject]@{ State = $_; Pixels = $pixels -lt 0 ? 'other size' : $pixels } }
    }
    $changes ? ($changes | Sort-Object State) : 'Nothing changed'
}
