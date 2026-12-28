param(
    [Parameter(Mandatory=$true)][ValidateSet('Check','Install','Bind')][string]$Operation,
    [Parameter(Mandatory=$true)][string]$ResultPath
)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
try {
    $setup=Join-Path $PSScriptRoot 'Setup.ps1'
    switch ($Operation) {
        'Check' { & $setup -Gui -Json | Out-File -LiteralPath $ResultPath -Encoding utf8 }
        'Install' { & $setup -Gui -Install *>&1 | Out-File -LiteralPath $ResultPath -Encoding utf8 }
        'Bind' { & $setup -Gui -Bind *>&1 | Out-File -LiteralPath $ResultPath -Encoding utf8 }
    }
    exit 0
} catch {
    ($_ | Out-String) | Out-File -LiteralPath $ResultPath -Encoding utf8 -Append
    exit 1
}
