param([string]$Action = "help")
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class UiInput {
    [DllImport("user32.dll", SetLastError=true)] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll", SetLastError=true)] public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);
    [DllImport("user32.dll", SetLastError=true)] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint uCode, uint uMapType);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
}
"@
try { [UiInput]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null } catch { }
function Move-To([int]$x,[int]$y){ [UiInput]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 80 }
function Mouse-Down(){ [UiInput]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function Mouse-Up(){ [UiInput]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2,[int]$steps=12){
    Move-To $x1 $y1; Mouse-Down
    for($i=1;$i -le $steps;$i++){ $x=[int]($x1+($x2-$x1)*$i/$steps); $y=[int]($y1+($y2-$y1)*$i/$steps); Move-To $x $y }
    Mouse-Up
}
function Click([int]$x,[int]$y){ Move-To $x $y; Mouse-Down; Mouse-Up }
function Key-Down([byte]$vk){ $scan=[byte]([UiInput]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [UiInput]::keybd_event($vk,$scan,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 45 }
function Key-Up([byte]$vk){ $scan=[byte]([UiInput]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [UiInput]::keybd_event($vk,$scan,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 45 }
function Press-Key([byte]$vk){ Key-Down $vk; Key-Up $vk }
function Hotkey([byte[]]$mods,[byte]$vk){ foreach($m in $mods){ Key-Down $m }; Key-Down $vk; Key-Up $vk; for($i=$mods.Count-1;$i -ge 0;$i--){ Key-Up $mods[$i] } }
function Send-Text([string]$text){ [System.Windows.Forms.SendKeys]::SendWait($text) }
function Screen-Shot([string]$path){ $vs=[System.Windows.Forms.SystemInformation]::VirtualScreen; $b=[System.Drawing.Bitmap]::new($vs.Width,$vs.Height); $g=[System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($vs.Left,$vs.Top,0,0,[System.Drawing.Size]::new($vs.Width,$vs.Height)); $g.Dispose(); $b.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }

if($Action -eq "drag"){
    Drag ([int]$args[0]) ([int]$args[1]) ([int]$args[2]) ([int]$args[3])
} elseif($Action -eq "click"){
    Click ([int]$args[0]) ([int]$args[1])
} elseif($Action -eq "key"){
    Press-Key ([byte][int]$args[0])
} elseif($Action -eq "hotkey"){
    $mods=@(); $vk=[byte][int]$args[$args.Count-1]
    for($i=0;$i -lt $args.Count-1;$i++){ $mods += [byte][int]$args[$i] }
    Hotkey $mods $vk
} elseif($Action -eq "shot"){
    Screen-Shot $args[0]
} elseif($Action -eq "text"){
    Send-Text $args[0]
} elseif($Action -eq "move"){
    Move-To ([int]$args[0]) ([int]$args[1])
} elseif($Action -eq "mousedown"){
    Mouse-Down
} elseif($Action -eq "mouseup"){
    Mouse-Up
}
