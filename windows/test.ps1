#requires -Version 5.1
param([switch]$CheckInstalled, [string]$BinaryDirectory = $PSScriptRoot, [string]$PreviewDirectory = '')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function Assert-Launcher([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

# Exercise the built binaries without opening any windows.
$app = 'DualChatGPT'
$BinaryDirectory = (Resolve-Path -LiteralPath $BinaryDirectory).Path
$exe = Join-Path $BinaryDirectory "$app.exe"
$launcher = [Reflection.Assembly]::LoadFrom($exe)
$manager = [Reflection.Assembly]::LoadFrom((Join-Path $BinaryDirectory "$app Manager.exe"))
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$clientType = $launcher.GetType('Launcher', $true)

$prepare = $clientType.GetMethod('CreateProfileStart', $flags)
$homePath = "C:\Test Users\$([char]0x6797) & Dev"
$client = 'C:\Test Apps\ChatGPT.exe'
$oldKey = $env:OPENAI_API_KEY
$oldHome = $env:CODEX_HOME
try {
    $env:OPENAI_API_KEY = 'fixture-only'
    $env:CODEX_HOME = 'C:\Test Users\Primary'
    $start = $prepare.Invoke($null, @($client, $homePath))
    Assert-Launcher ($start.FileName -eq $client -and !$start.UseShellExecute) 'Client invocation changed'
    $desktop = "$homePath\.dualchatgpt\desktop"
    Assert-Launcher ($start.Arguments -ceq ('--user-data-dir="' + $desktop + '"')) 'Profile quoting'
    Assert-Launcher ($start.EnvironmentVariables['CODEX_ELECTRON_USER_DATA_PATH'] -ceq $desktop) 'Desktop profile'
    Assert-Launcher ($start.EnvironmentVariables['CODEX_HOME'] -ceq "$homePath\.dualchatgpt\codex") 'Codex profile'
    Assert-Launcher (!$start.EnvironmentVariables.ContainsKey('OPENAI_API_KEY')) 'Inherited API key'
    Assert-Launcher ($env:CODEX_HOME -eq 'C:\Test Users\Primary' -and $env:OPENAI_API_KEY -eq 'fixture-only') 'Parent environment changed'
} finally {
    $env:OPENAI_API_KEY = $oldKey
    $env:CODEX_HOME = $oldHome
}

$second = $clientType.GetMethod('IsSecondary', $flags)
$dataFlag = '--user-data-dir="' + $desktop + '"'
Assert-Launcher ($second.Invoke($null, @("ChatGPT.exe $dataFlag", $desktop))) 'Secondary client not recognized'
Assert-Launcher (!$second.Invoke($null, @('ChatGPT.exe', $desktop))) 'Primary client misidentified'
Assert-Launcher (!$second.Invoke($null, @("ChatGPT.exe --type=renderer $dataFlag", $desktop))) 'Renderer misidentified'
Write-Output 'PASS  ChatGPT profile isolation, argument quoting, child environment and secondary client selection'

$keys = 'teal','blue','purple','yellow','white','rose','mint','orange','indigo','red'
$expected = @($keys | ForEach-Object { "$app.$_.png" } | Sort-Object)
foreach ($binary in $launcher, $manager) {
    $name = $binary.GetName().Name
    $resources = @($binary.GetManifestResourceNames() | Sort-Object)
    $allowed = $expected
    if ($binary -eq $manager) {
        $allowed = @(($expected + 'DualChatGPT.launcher.exe') | Sort-Object)
        $payload = $binary.GetManifestResourceStream('DualChatGPT.launcher.exe')
        try {
            Assert-Launcher ((Get-FileHash -InputStream $payload).Hash -eq (Get-FileHash -LiteralPath $exe).Hash) 'Wrong embedded launcher'
        } finally { $payload.Dispose() }
    }
    Assert-Launcher (($resources -join ',') -ceq ($allowed -join ',')) "Unexpected resources in $name : $resources"

    $theme = $binary.GetType('Theme', $true)
    $catalog = $theme.GetMethod('All', $flags).Invoke($null, @($app))
    $keyProperty = $theme.GetProperty('Key', [Reflection.BindingFlags]'Instance,NonPublic')
    $actualKeys = @($catalog | ForEach-Object { $keyProperty.GetValue($_) } | Sort-Object)
    Assert-Launcher (($actualKeys -join ',') -ceq (($keys | Sort-Object) -join ',')) "Wrong catalog in $name"
    foreach ($key in $keys) {
        $png = Join-Path $PSScriptRoot "..\icons\$key.png"
        $stream = $binary.GetManifestResourceStream("$app.$key.png")
        try {
            $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
            Assert-Launcher ($hash -eq (Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash) "Stale theme in $name ($key)"
        } finally { $stream.Dispose() }
    }
    Write-Output "PASS  $name embeds exactly its ten theme PNGs"
}

$theme = $manager.GetType('Theme', $true)
foreach ($key in $keys) {
    $image = $theme.GetMethod('Load', $flags).Invoke($null, @($app, $key))
    try {
        $mid = [int]($image.Width / 2)
        Assert-Launcher ($image.GetPixel(1,$mid).A -gt 245) "Left margin on $key"
        Assert-Launcher ($image.GetPixel($mid,1).A -gt 245) "Top margin on $key"
        Assert-Launcher ($image.GetPixel(0,0).A -eq 0) "Corner lost on $key"
        $tinted = $theme.GetMethod('Tint', $flags).Invoke($null, @($image, [Drawing.Color]::Coral))
        try {
            Assert-Launcher ($tinted.GetPixel(0,0).A -eq 0) "Tint lost transparency on $key"
            Assert-Launcher ($tinted.GetPixel(3,$mid) -ne $image.GetPixel(3,$mid)) "Tint did not change color on $key"
        } finally { $tinted.Dispose() }
    } finally { $image.Dispose() }
}
$ico = Join-Path $BinaryDirectory "$app.ico"
$bytes = [IO.File]::ReadAllBytes($ico)
$sizes = @(for ($i = 0; $i -lt [BitConverter]::ToUInt16($bytes,4); $i++) { $bytes[6+16*$i] })
foreach ($n in 16,24,32,42,48,56,64,0) {
    Assert-Launcher ($sizes -contains $n) "Missing icon resolution $n"
}
$decoded = $theme.GetMethod('Import', $flags).Invoke($null, @("$ico"))
try { Assert-Launcher ($decoded.Width -eq 256) 'ICO import did not select largest frame' }
finally { $decoded.Dispose() }
$png = Join-Path $PSScriptRoot "..\icons\$($keys[0]).png"
$decoded = $theme.GetMethod('Import', $flags).Invoke($null, @("$png"))
try { Assert-Launcher ($decoded.Width -ge 512) 'PNG import failed' }
finally { $decoded.Dispose() }
Write-Output 'PASS  Ten theme images, tint, transparency, ICO frames and PNG/ICO import'

if ($CheckInstalled) {
    $start = [Diagnostics.ProcessStartInfo]::new($exe, '--check')
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::Start($start)
    try {
        $report = $process.StandardOutput.ReadToEnd()
        $process.WaitForExit()
        Assert-Launcher ($process.ExitCode -eq 0 -and $report.Contains('.exe')) "$app --check failed. $report"
        Write-Output $report.Trim()
    } finally {
        $process.Dispose()
    }
}

# Keep the integration fixtures separate from actual accounts, backups and Start menu.
$testDir = Join-Path ([IO.Path]::GetTempPath()) ('dct-' + [IO.Path]::GetRandomFileName())
[void][IO.Directory]::CreateDirectory($testDir)
try {
    $testExe = Join-Path $testDir 'Tests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    $options = @(
        '/nologo', '/target:exe', '/platform:anycpu', '/main:ManagerTests', '/define:ISOLATED_TEST', '/codepage:65001', "/out:$testExe"
        '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Management.dll'
        '/reference:System.Web.Extensions.dll', "/resource:$exe,DualChatGPT.launcher.exe"
    )
    foreach ($key in $keys) {
        $png = Join-Path $PSScriptRoot "..\icons\$key.png"
        $options += "/resource:$png,DualChatGPT.$key.png"
    }
    $options += (Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File |
        Where-Object { $_.Name -notin 'Launcher.cs', 'DualChatGPT.cs', 'Taskbar.cs' }).FullName
    $options += (Get-ChildItem -LiteralPath "$PSScriptRoot\tests" -Filter '*.cs' -File).FullName
    & $compiler @options
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile manager tests' }
    $arguments = @()
    if ($PreviewDirectory) {
        $arguments += [IO.Directory]::CreateDirectory($PreviewDirectory).FullName
    }
    & $testExe @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Manager tests failed' }
} finally {
    # Remove the runner only when both the name and temp directory match.
    if ((Split-Path -Parent $testDir) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        (Split-Path -Leaf $testDir) -like 'dct-*') {
        if (Test-Path -LiteralPath $testExe) { Remove-Item -LiteralPath $testExe }
        [IO.Directory]::Delete($testDir)
    }
}
