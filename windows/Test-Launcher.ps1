# Exercise the actual launcher with an isolated fake sender; never open USB.
$ErrorActionPreference='Stop'
$out=Join-Path (Split-Path $PSScriptRoot) 'dist\launcher-tests'
New-Item -ItemType Directory -Force $out | Out-Null
$event='Local\RP6ScreenPadTest-'+[guid]::NewGuid().ToString('N')
$source=(Get-Content (Join-Path $PSScriptRoot 'Launcher.cs') -Raw).Replace('Local\RP6ScreenPadStop',$event)
[IO.File]::WriteAllText((Join-Path $out 'Launcher.cs'),$source)
$integration=(Get-Content (Join-Path $PSScriptRoot 'DesktopIntegration.cs') -Raw).Replace('Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "RP6 ScreenPad.lnk")','Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-startup.lnk")')
[IO.File]::WriteAllText((Join-Path $out 'DesktopIntegration.cs'),$integration)
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'GuiTask.ps1') -Destination $out -Force
@'
param([switch]$Gui,[switch]$Json,[switch]$Install,[switch]$Bind)
if (Test-Path (Join-Path $PSScriptRoot 'fail-check')) {throw 'Expected test failure'}
if ($Json) { '[{"Item":"Windows x64","State":"OK","Detail":"test"},{"Item":"RP6 accessory interface (WinUSB)","State":"MISSING","Detail":"not connected"}]' }
'@ | Set-Content -LiteralPath (Join-Path $out 'Setup.ps1') -Encoding utf8
$fake=@'
using System;
using System.Threading;
class FakeSender {
    static int Main() {
        Thread.Sleep(300); // Stop can be clicked before this event exists.
        using(var signal=new EventWaitHandle(false,EventResetMode.ManualReset,@"EVENT")) {
            signal.Reset();
            return signal.WaitOne(15000) ? 0 : 1;
        }
    }
}
'@
[IO.File]::WriteAllText((Join-Path $out 'FakeSender.cs'),$fake.Replace('EVENT',$event))
$test=@'
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
class Test {
    static readonly BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static object Field(Form form,string name) { return form.GetType().GetField(name,flags).GetValue(form); }
    static void Call(Form form,string name) { form.GetType().GetMethod(name,flags).Invoke(form,null); }
    static void Require(bool ok,string name) { if(!ok) throw new Exception(name); Console.WriteLine("PASS "+name); }
    static void WaitStopped(Form form) {
        var time=Stopwatch.StartNew();
        while(Field(form,"sender")!=null && time.ElapsedMilliseconds<7000) {
            Thread.Sleep(50); Call(form,"CheckSender");
        }
        Require(Field(form,"sender")==null,"sender exits and is released");
    }
    [STAThread] static int Main() {
        var type=Assembly.LoadFrom("RP6ScreenPad.exe").GetType("Launcher");
        using(var form=(Form)Activator.CreateInstance(type,true)) {
            Require(Field(form,"sender")==null,"opening app does not launch sender");
            Require(((Button)Field(form,"start")).Enabled && !((Button)Field(form,"stop")).Enabled,"idle buttons");
            type.GetMethod("SetStartup",flags).Invoke(form,new object[]{true});
            Require(File.Exists("test-startup.lnk") && ((CheckBox)Field(form,"startup")).Checked,"GUI enables isolated startup shortcut");
            type.GetMethod("SetStartup",flags).Invoke(form,new object[]{false});
            Require(!File.Exists("test-startup.lnk") && !((CheckBox)Field(form,"startup")).Checked,"GUI disables isolated startup shortcut");
            type.GetMethod("StartTask",flags).Invoke(form,new object[]{"Check"});
            Require(Field(form,"task")!=null,"GUI launches check without a console");
            Call(form,"StartSender");
            Require(Field(form,"sender")==null,"no sender during setup task");
            var taskClosing=new FormClosingEventArgs(CloseReason.UserClosing,false);
            typeof(Form).GetMethod("OnFormClosing",flags).Invoke(form,new object[]{taskClosing});
            Require(taskClosing.Cancel,"setup cannot be abandoned by closing window");
            var taskTime=Stopwatch.StartNew();
            while(Field(form,"task")!=null && taskTime.ElapsedMilliseconds<20000) {Thread.Sleep(100); Call(form,"CheckTask");}
            Require(Field(form,"task")==null,"check task completes");
            var results=(ListView)Field(form,"checks");
            Require(results.Items.Count==2 && results.Items[0].SubItems[1].Text=="정상" && results.Items[1].SubItems[1].Text=="확인 필요","structured check results displayed");
            File.WriteAllText("fail-check","");
            try {
                type.GetMethod("StartTask",flags).Invoke(form,new object[]{"Check"});
                taskTime.Restart();
                while(Field(form,"task")!=null && taskTime.ElapsedMilliseconds<20000) {Thread.Sleep(100); Call(form,"CheckTask");}
                Require(Field(form,"task")==null && ((Label)Field(form,"activity")).Text.StartsWith("작업 실패"),"task errors displayed in GUI");
            } finally {File.Delete("fail-check");}
            Call(form,"StartSender");
            var process=(Process)Field(form,"sender");
            Require(process!=null,"Start launches sender");
            Call(form,"StartSender");
            Require(Object.ReferenceEquals(process,Field(form,"sender")),"repeated Start does not duplicate sender");
            Call(form,"StopSender"); WaitStopped(form);
            Require(((Button)Field(form,"start")).Enabled && !((Button)Field(form,"stop")).Enabled,"Stop restores idle buttons");
            Call(form,"StartSender");
            Thread.Sleep(600);
            using(var signal=EventWaitHandle.OpenExisting(@"EVENT")) signal.Set();
            WaitStopped(form);
            Require(((Button)Field(form,"start")).Enabled,"external Stop allows restart");
            Call(form,"StartSender");
            var closing=new FormClosingEventArgs(CloseReason.UserClosing,false);
            typeof(Form).GetMethod("OnFormClosing",flags).Invoke(form,new object[]{closing});
            Require(closing.Cancel && (bool)Field(form,"closing"),"close waits for sender cleanup");
            WaitStopped(form);
        }
        return 0;
    }
}
'@
[IO.File]::WriteAllText((Join-Path $out 'Test.cs'),$test.Replace('EVENT',$event))
$csc=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "/out:$out\RP6ScreenPad.exe" "$out\Launcher.cs" "$out\DesktopIntegration.cs"
if ($LASTEXITCODE) {throw 'Launcher compilation failed'}
& $csc /nologo "/out:$out\RP6Pad.exe" "$out\FakeSender.cs"
if ($LASTEXITCODE) {throw 'Fake sender compilation failed'}
& $csc /nologo /r:System.Windows.Forms.dll "/out:$out\Test.exe" "$out\Test.cs"
if ($LASTEXITCODE) {throw 'Test compilation failed'}
Push-Location $out
try { & .\Test.exe; if ($LASTEXITCODE) {throw 'Launcher tests failed'} }
finally { Pop-Location }
