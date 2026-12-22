$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$androidDir = $PSScriptRoot
$repoRoot = Split-Path -Parent $androidDir
$sdkRoot = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { Join-Path $env:LOCALAPPDATA "Android\Sdk" }
$platformDir = Join-Path $sdkRoot "platforms\android-36"
$buildToolsDir = Join-Path $sdkRoot "build-tools\36.0.0"
$androidJar = Join-Path $platformDir "android.jar"

foreach ($requiredPath in @(
        $androidJar,
        (Join-Path $buildToolsDir "aapt.exe"),
        (Join-Path $buildToolsDir "d8.bat"),
        (Join-Path $buildToolsDir "zipalign.exe"),
        (Join-Path $buildToolsDir "apksigner.bat"))) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        throw "Required Android SDK tool or platform file not found: $requiredPath"
    }
}

$jdkCandidates = @()
if ($env:JAVA_HOME) {
    $jdkCandidates += $env:JAVA_HOME
}
$javacCommand = Get-Command javac.exe -ErrorAction SilentlyContinue
if ($javacCommand) {
    $jdkCandidates += (Split-Path -Parent (Split-Path -Parent $javacCommand.Source))
}
foreach ($jdkRoot in @(
        (Join-Path $env:ProgramFiles "Java"),
        (Join-Path $env:ProgramFiles "Eclipse Adoptium"),
        (Join-Path $env:ProgramFiles "Microsoft"),
        (Join-Path $env:LOCALAPPDATA "Programs\Eclipse Adoptium"),
        (Join-Path $env:LOCALAPPDATA "Programs\Microsoft"))) {
    if (Test-Path -LiteralPath $jdkRoot -PathType Container) {
        $jdkCandidates += Get-ChildItem -LiteralPath $jdkRoot -Directory -Filter "jdk-17*" |
            ForEach-Object { $_.FullName }
    }
}

$jdkHome = $null
foreach ($candidate in ($jdkCandidates | Select-Object -Unique)) {
    $releaseFile = Join-Path $candidate "release"
    $candidateJavac = Join-Path $candidate "bin\javac.exe"
    $candidateKeytool = Join-Path $candidate "bin\keytool.exe"
    if ((Test-Path -LiteralPath $releaseFile -PathType Leaf) -and
            (Test-Path -LiteralPath $candidateJavac -PathType Leaf) -and
            (Test-Path -LiteralPath $candidateKeytool -PathType Leaf) -and
            (Select-String -LiteralPath $releaseFile -Pattern '^JAVA_VERSION="17(?:\.|")' -Quiet)) {
        $jdkHome = $candidate
        break
    }
}
if (-not $jdkHome) {
    throw "JDK 17 was not found. Set JAVA_HOME to a JDK 17 installation."
}

$manifest = Join-Path $androidDir "AndroidManifest.xml"
$resourceDir = Join-Path $androidDir "res"
$javaSource = Join-Path $androidDir "Probe.java"
$outputDir = Join-Path $repoRoot "dist"
$outputApk = Join-Path $outputDir "RP6Touch.apk"
$localKeyDir = Join-Path $env:LOCALAPPDATA "RP6Lab\ScreenPadProbe"
$keyStore = Join-Path $localKeyDir "diagnostic.p12"
$keyAlias = "rp6probe-local"
$keyPassword = "rp6lab-diagnostic-local"
$temporaryDir = Join-Path $env:TEMP ("RP6Probe-build-" + [Guid]::NewGuid().ToString("N"))

New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
New-Item -ItemType Directory -Path $localKeyDir -Force | Out-Null
New-Item -ItemType Directory -Path $temporaryDir -Force | Out-Null

try {
    if (-not (Test-Path -LiteralPath $keyStore -PathType Leaf)) {
        & (Join-Path $jdkHome "bin\keytool.exe") -genkeypair `
            -keystore $keyStore `
            -storetype PKCS12 `
            -storepass $keyPassword `
            -keypass $keyPassword `
            -alias $keyAlias `
            -keyalg RSA `
            -keysize 2048 `
            -validity 3650 `
            -dname "CN=RP6Lab Diagnostic, OU=ScreenPadProbe, O=RP6Lab, C=KR"
        if ($LASTEXITCODE -ne 0) {
            throw "Could not create the local diagnostic signing key."
        }
    }

    $resourcesApk = Join-Path $temporaryDir "resources.ap_"
    $classesDir = Join-Path $temporaryDir "classes"
    $dexDir = Join-Path $temporaryDir "dex"
    $unsignedApk = Join-Path $temporaryDir "unsigned.apk"
    $alignedApk = Join-Path $temporaryDir "aligned.apk"
    $signedApk = Join-Path $temporaryDir "signed.apk"
    New-Item -ItemType Directory -Path $classesDir, $dexDir -Force | Out-Null

    $aaptArgs = @(
        "package", "-f", "-M", $manifest, "-S", $resourceDir,
        "-I", $androidJar, "--min-sdk-version", "21",
        "--target-sdk-version", "36", "-F", $resourcesApk)
    & (Join-Path $buildToolsDir "aapt.exe") @aaptArgs
    if ($LASTEXITCODE -ne 0) {
        throw "aapt failed while packaging the manifest and resources."
    }

    & (Join-Path $jdkHome "bin\javac.exe") `
        --release 17 `
        -encoding UTF-8 `
        -classpath $androidJar `
        -d $classesDir `
        $javaSource
    if ($LASTEXITCODE -ne 0) {
        throw "javac failed to compile Probe.java."
    }

    $classFiles = @(Get-ChildItem -LiteralPath $classesDir -Recurse -Filter "*.class" |
        ForEach-Object { $_.FullName })
    if ($classFiles.Count -eq 0) {
        throw "javac produced no class files."
    }
    $d8Args = @("--min-api", "21", "--lib", $androidJar, "--output", $dexDir) + $classFiles
    & (Join-Path $buildToolsDir "d8.bat") @d8Args
    if ($LASTEXITCODE -ne 0) {
        throw "d8 failed to convert the Java classes to DEX."
    }

    Copy-Item -LiteralPath $resourcesApk -Destination $unsignedApk
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::Open(
        $unsignedApk, [System.IO.Compression.ZipArchiveMode]::Update)
    try {
        $dexEntry = $archive.CreateEntry(
            "classes.dex", [System.IO.Compression.CompressionLevel]::Optimal)
        $entryStream = $dexEntry.Open()
        $dexStream = [System.IO.File]::OpenRead((Join-Path $dexDir "classes.dex"))
        try {
            $dexStream.CopyTo($entryStream)
        } finally {
            $dexStream.Dispose()
            $entryStream.Dispose()
        }
    } finally {
        $archive.Dispose()
    }

    & (Join-Path $buildToolsDir "zipalign.exe") -f 4 $unsignedApk $alignedApk
    if ($LASTEXITCODE -ne 0) {
        throw "zipalign failed."
    }

    & (Join-Path $buildToolsDir "apksigner.bat") sign `
        --ks $keyStore `
        --ks-key-alias $keyAlias `
        --ks-pass "pass:$keyPassword" `
        --key-pass "pass:$keyPassword" `
        --out $signedApk `
        $alignedApk
    if ($LASTEXITCODE -ne 0) {
        throw "apksigner failed."
    }

    Copy-Item -LiteralPath $signedApk -Destination $outputApk -Force
    Write-Output "Built $outputApk"
} finally {
    if (Test-Path -LiteralPath $temporaryDir -PathType Container) {
        Remove-Item -LiteralPath $temporaryDir -Recurse -Force
    }
}
