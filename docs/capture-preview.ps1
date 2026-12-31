# Isolated hosted desktop capture for README artwork.
$demo = Join-Path $PSScriptRoot '../docs/preview-demo.png'
$reaction = Join-Path $results 'First watch.mkv'
$source = Join-Path $results 'Far Horizon.mkv'
function New-DemoClip($path, $filter, $tone) {
    & $ffmpeg -loglevel error -y -loop 1 -framerate 4 -i $demo -f lavfi -i "sine=frequency=$tone" -filter:v $filter -t 180 -c:v libx264 -preset ultrafast -crf 13 -pix_fmt yuv420p -g 8 -c:a aac -b:a 64k $path
    if ($LASTEXITCODE) { throw 'Cannot create demo media.' }
}
New-DemoClip $reaction 'crop=832:624:182:0,setsar=1' 440
New-DemoClip $source 'crop=1248:624:2:630,setsar=1' 660
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public class DemoDesktop {
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hwnd, int x,int y,int w,int h,bool redraw);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags,int x,int y,uint data,IntPtr extra);
}
'@
$profileDir = Join-Path $env:LOCALAPPDATA 'FullLengthPlayer'
New-Item -ItemType Directory -Force $profileDir | Out-Null
'{"Numbers":{"Source %":62,"Crop top %":0,"Crop bottom %":0,"Reaction zoom %":100,"Pan X %":0,"Pan Y %":0},"Anchor":7,"Canvas":1,"VolumeA":85,"VolumeB":35,"MuteA":"no","MuteB":"no","Speed":1.25,"ReactionBottom":false}' | Set-Content (Join-Path $profileDir 'view-settings.json') -Encoding utf8NoBOM
$app = Start-Process -FilePath $Executable -ArgumentList ('"{0}" "{1}"' -f $reaction,$source) -PassThru
try {
    $null = $app.WaitForInputIdle(30000)
    Start-Sleep -Seconds 4
    $app.Refresh()
    $win = $app.MainWindowHandle
    if (!$win -or $app.MainWindowTitle -ne 'Full-Length Player') { throw 'Missing player' }
    $null = [DemoDesktop]::MoveWindow($win,0,0,1000,728,$true)
    $null = [DemoDesktop]::SetForegroundWindow($win)
    Start-Sleep -Milliseconds 800
    function Click-Player($x,$y) {
        if ([DemoDesktop]::GetForegroundWindow() -ne $win) { throw 'Player not active' }
        [Windows.Forms.Cursor]::Position = [Drawing.Point]::new($x,$y)
        Start-Sleep -Milliseconds 100
        [DemoDesktop]::mouse_event(2,0,0,0,[IntPtr]::Zero)
        Start-Sleep -Milliseconds 70
        [DemoDesktop]::mouse_event(4,0,0,0,[IntPtr]::Zero)
        Start-Sleep -Milliseconds 400
    }
    function Save-Demo($name) {
        [Windows.Forms.Cursor]::Position = [Drawing.Point]::new(170,270)
        Start-Sleep -Milliseconds 500
        $size = if ($name -eq 'fullscreen') { [Windows.Forms.Screen]::PrimaryScreen.Bounds.Size } else { [Drawing.Size]::new(1000,728) }
        $img = [Drawing.Bitmap]::new($size.Width,$size.Height)
        $g = [Drawing.Graphics]::FromImage($img)
        $g.CopyFromScreen(0,0,0,0,$size)
        $img.Save((Join-Path $results "gallery-$name.png"),[Drawing.Imaging.ImageFormat]::Png)
        $g.Dispose()
        $img.Dispose()
        Write-Host "Captured $name $size"
    }
    Click-Player 406 655
    Start-Sleep -Seconds 1
    Click-Player 920 82
    Click-Player 750 122
    Start-Sleep -Milliseconds 700
    Save-Demo 'sync'
    Click-Player 820 82
    Save-Demo 'layout'
    Click-Player 708 82
    Save-Demo 'media'
    Click-Player 644 26
    Save-Demo 'watch'
    Click-Player 809 26
    Save-Demo 'fullscreen'
    Click-Player 940 35
    Start-Sleep -Milliseconds 600
    Click-Player 644 26
    Click-Player 920 82
    Click-Player 806 328
    Save-Demo 'analysis'
} finally {
    if (!$app.HasExited) { $app.Kill(); $app.WaitForExit() }
    $app.Dispose()
}
