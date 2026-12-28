# Exercise the actual launcher with an isolated fake sender; never open USB.
$ErrorActionPreference='Stop'
$out=Join-Path (Split-Path $PSScriptRoot) 'dist\launcher-tests'
New-Item -ItemType Directory -Force $out | Out-Null
$event='Local\RP6ScreenPadTest-'+[guid]::NewGuid().ToString('N')
$source=(Get-Content (Join-Path $PSScriptRoot 'Launcher.cs') -Raw).Replace('Local\RP6ScreenPadStop',$event)
[IO.File]::WriteAllText((Join-Path $out 'Launcher.cs'),$source)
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
& $csc /nologo /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$out\RP6ScreenPad.exe" "$out\Launcher.cs"
if ($LASTEXITCODE) {throw 'Launcher compilation failed'}
& $csc /nologo "/out:$out\RP6Pad.exe" "$out\FakeSender.cs"
if ($LASTEXITCODE) {throw 'Fake sender compilation failed'}
& $csc /nologo /r:System.Windows.Forms.dll "/out:$out\Test.exe" "$out\Test.cs"
if ($LASTEXITCODE) {throw 'Test compilation failed'}
Push-Location $out
try { & .\Test.exe; if ($LASTEXITCODE) {throw 'Launcher tests failed'} }
finally { Pop-Location }
