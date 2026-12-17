param([ValidateSet('jpeg','encoder','avc')][string]$Mode='jpeg')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
Add-Type -TypeDefinition 'public class PatternClock {
    [System.Runtime.InteropServices.DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint period);
    [System.Runtime.InteropServices.DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint period);
}'
$exe=Join-Path $PSScriptRoot '..\dist\RP6Pad.exe'
$existing=[Windows.Forms.Screen]::AllScreens.DeviceName
$options=if($Mode -eq 'jpeg'){'--screen 15'}else{"--screen $Mode 15"}
$worker=Start-Process $exe -ArgumentList $options -PassThru
$window=New-Object Windows.Forms.Form
try {
    $timeout=[Diagnostics.Stopwatch]::StartNew()
    do {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 100
        $extra=@([Windows.Forms.Screen]::AllScreens | Where-Object {!$_.Primary -and $_.DeviceName -notin $existing})
    } until ($extra.Count -or $worker.HasExited -or $timeout.Elapsed.TotalSeconds -gt 8)
    if ($extra.Count -ne 1) { throw 'No unique new extended display' }
    $window.StartPosition='Manual'
    $window.FormBorderStyle='None'
    $window.GetType().GetProperty('DoubleBuffered',[Reflection.BindingFlags]'NonPublic,Instance').SetValue($window,$true,$null)
    $window.Bounds=$extra[0].Bounds
    $window.BackColor=[Drawing.Color]::FromArgb(12,26,48)
    $window.Add_Paint({param($sender,$e)
        $w=$sender.ClientSize.Width; $h=$sender.ClientSize.Height
        $e.Graphics.DrawRectangle([Drawing.Pens]::Turquoise,4,4,$w-9,$h-9)
        $e.Graphics.DrawString('RP6   /   USB  1280 x 720',$sender.Font,[Drawing.Brushes]::White,50,55)
        $e.Graphics.DrawString(('DISPLAY   {0:00.0} s' -f $timeout.Elapsed.TotalSeconds),$sender.Font,[Drawing.Brushes]::Turquoise,50,145)
        $colors=@([Drawing.Brushes]::Coral,[Drawing.Brushes]::Gold,[Drawing.Brushes]::Turquoise,[Drawing.Brushes]::CornflowerBlue)
        for($i=0;$i -lt 4;$i++){ $e.Graphics.FillRectangle($colors[$i],50+$i*($w-100)/4,$h/2,($w-100)/4-5,$h/4) }
        $e.Graphics.FillEllipse([Drawing.Brushes]::White,30+($timeout.ElapsedMilliseconds/3)%($w-100),$h-100,38,38)
    })
    $window.Font=New-Object Drawing.Font('Segoe UI',32)
    $window.Show()
    $count=0
    $timer=[Diagnostics.Stopwatch]::StartNew()
    [void][PatternClock]::timeBeginPeriod(1)
    try {
        while(!$worker.HasExited -and $window.Visible){
            $window.Refresh()
            [Windows.Forms.Application]::DoEvents()
            $count++
            [Threading.Thread]::Sleep(4)
        }
    } finally { [void][PatternClock]::timeEndPeriod(1) }
    'Pattern redraws/s: {0:F1}' -f ($count/$timer.Elapsed.TotalSeconds)
} finally { $window.Dispose() }
if($worker.ExitCode -ne 0){throw 'Check dist\screen.log'}
