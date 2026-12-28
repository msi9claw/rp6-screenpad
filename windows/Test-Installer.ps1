param([string]$InstallerPath)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
if (!$InstallerPath) {$InstallerPath=Join-Path $root 'dist\release\RP6ScreenPad-Setup.exe'}
$InstallerPath=(Resolve-Path -LiteralPath $InstallerPath).Path
$out=Join-Path $root ('dist\installer-tests-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $out | Out-Null
$source=@'
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
class Test {
    static MethodInfo install;
    static string[] names={"RP6ScreenPad.exe","RP6Pad.exe","Nefarius.ViGEm.Client.dll","GuiTask.ps1","Setup.ps1"};
    static void Require(bool ok,string name) {if(!ok) throw new Exception(name); Console.WriteLine("PASS "+name);}
    static MemoryStream Package(string text,string extra) {
        var stream=new MemoryStream();
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true)) {
            foreach(string name in names) using(var writer=new StreamWriter(zip.CreateEntry(name).Open())) writer.Write(text+name);
            if(extra!=null) using(var writer=new StreamWriter(zip.CreateEntry(extra).Open())) writer.Write("bad");
        }
        stream.Position=0; return stream;
    }
    static void Apply(Stream stream,string destination) {install.Invoke(null,new object[]{stream,destination});}
    static bool Rejected(Stream stream,string destination) {
        try {Apply(stream,destination); return false;} catch(TargetInvocationException e) {if(e.InnerException is IOException) return true; throw;}
    }
    static int Main(string[] args) {
        var assembly=Assembly.LoadFrom(args[0]);
        install=assembly.GetType("Installer").GetMethod("InstallFiles",BindingFlags.NonPublic|BindingFlags.Static);
        string target=Path.Combine(args[1],"app");
        using(var payload=assembly.GetManifestResourceStream("payload.zip")) Apply(payload,target);
        Require(File.Exists(Path.Combine(target,"RP6ScreenPad.exe")) && File.Exists(Path.Combine(target,"RP6Touch.apk")),"embedded release installs to selected folder");
        File.WriteAllText(Path.Combine(target,"ffmpeg.exe"),"keep encoder");
        File.WriteAllText(Path.Combine(target,"minimap.txt"),"keep settings");
        using(var payload=Package("old-",null)) Apply(payload,target);
        using(var payload=Package("new-",null)) Apply(payload,target);
        Require(File.ReadAllText(Path.Combine(target,"RP6Pad.exe"))=="new-RP6Pad.exe","update replaces app files");
        Require(File.ReadAllText(Path.Combine(target,"ffmpeg.exe"))=="keep encoder" && File.ReadAllText(Path.Combine(target,"minimap.txt"))=="keep settings","update preserves encoder and settings");
        using(var locked=new FileStream(Path.Combine(target,"Setup.ps1"),FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var payload=Package("failed-",null)) Require(Rejected(payload,target),"locked update reports failure");
        foreach(string name in names) Require(File.ReadAllText(Path.Combine(target,name))=="new-"+name,"rollback restores "+name);
        using(var payload=Package("bad-","../escape.txt")) Require(Rejected(payload,target),"path traversal rejected");
        using(var payload=Package("bad-","RP6PAD.exe")) Require(Rejected(payload,target),"duplicate path rejected");
        Require(!File.Exists(Path.Combine(args[1],"escape.txt")),"no writes outside install directory");
        return 0;
    }
}
'@
[IO.File]::WriteAllText((Join-Path $out 'Test.cs'),$source)
$csc=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /r:System.IO.Compression.dll "/out:$out\Test.exe" "$out\Test.cs"
if ($LASTEXITCODE) {throw 'Installer test build failed'}
& "$out\Test.exe" $InstallerPath $out
if ($LASTEXITCODE) {throw 'Installer tests failed'}
