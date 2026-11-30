param([switch]$Inspect)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
if (!$msbuild) { throw 'MSBuild was not found.' }
$manifest = [xml](Get-Content -LiteralPath (Join-Path $repo 'EarTrumpet.Package\Package.appxmanifest'))
$version = $manifest.Package.Identity.Version
$targets = Join-Path $PSScriptRoot 'ReviewBuild.targets'
Push-Location $repo
try {
    foreach ($configuration in @('Debug', 'Release', 'VSDebug')) {
        & $msbuild 'EarTrumpet\EarTrumpet.csproj' /t:Build "/p:Configuration=$configuration" /p:Platform=x86 /p:DisableGitVersionTask=true "/p:ChannelVersion=$version" "/p:CustomAfterMicrosoftCommonTargets=$targets" "/p:OutputPath=..\Build\Review\$configuration\" /v:minimal /nologo
        if ($LASTEXITCODE -ne 0) { throw "$configuration build failed." }
        $assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $repo "Build\Review\$configuration\EarTrumpet.exe"))
        if ($assembly.Version.ToString() -ne $version) { throw 'The review build changed the assembly version.' }
    }
    foreach ($project in @('Tests\TaskbarMute.Tests.csproj', 'Tests\TaskbarMute.Probe.csproj')) {
        & $msbuild $project /t:Build /v:minimal /nologo
        if ($LASTEXITCODE -ne 0) { throw "$project build failed." }
    }
    & '.\Build\Review\Tests\TaskbarMute.Tests.exe'
    if ($LASTEXITCODE -ne 0) { throw 'Regression tests failed.' }
    if ($Inspect) {
        & '.\Build\Review\Tests\TaskbarMute.Tests.exe' --inspect
        if ($LASTEXITCODE -ne 0) { throw 'Taskbar inspection failed.' }
    }
} finally {
    Pop-Location
}
