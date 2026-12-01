param([switch]$Test,[switch]$Package)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path $framework)) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc = Join-Path $framework 'csc.exe'
$refs = @('System.Core','System.Xml','System.Drawing','System.Windows.Forms','System.Xaml','System.Net.Http','System.Web.Extensions','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') | ForEach-Object { '/r:' + (Join-Path $framework ($_ + '.dll')) }
$manifest = [xml](Get-Content -Raw -LiteralPath 'src\app.manifest')
$fileVersion = [version]$manifest.DocumentElement.assemblyIdentity.version
$releaseVersion = $fileVersion.ToString(3)
$bin = (New-Item -ItemType Directory -Force bin).FullName
$output = $bin
if ($Package) { $output = (New-Item -ItemType Directory -Force (Join-Path $bin 'package')).FullName }
$exe = Join-Path $output 'DeskForma.exe'
$checks = Join-Path $output 'Checks.exe'
$metadata = Join-Path $output 'DeskForma.Version.cs'
@"
using System.Reflection;
[assembly: AssemblyTitle("DeskForma")]
[assembly: AssemblyProduct("DeskForma")]
[assembly: AssemblyVersion("$fileVersion")]
[assembly: AssemblyFileVersion("$fileVersion")]
[assembly: AssemblyInformationalVersion("$releaseVersion")]
"@ | Set-Content -LiteralPath $metadata -Encoding Ascii
$sources = @(Get-ChildItem -Path src -Filter *.cs | ForEach-Object FullName)
& $csc /nologo /optimize+ /codepage:65001 /target:winexe /platform:anycpu /win32manifest:src\app.manifest /win32icon:src\DeskForma.ico "/out:$exe" @refs @sources $metadata
if ($LASTEXITCODE) { throw 'DeskForma build failed.' }
if ($Test) {
    & $csc /nologo /optimize+ /codepage:65001 /target:exe /main:DeskForma.Checks "/out:$checks" @refs @sources tests\Checks.cs
    if ($LASTEXITCODE) { throw 'Test build failed.' }
    & $checks
    if ($LASTEXITCODE) { throw 'Checks failed.' }
}
Write-Host $exe
if ($Package) {
    $archiveName = "DeskForma-$releaseVersion-windows.zip"
    $archive = Join-Path $bin $archiveName
    $contents = @($exe)
    if (Test-Path -LiteralPath 'LICENSE') {
        $contents += (Resolve-Path -LiteralPath 'LICENSE').Path
    }
    Compress-Archive -LiteralPath $contents -DestinationPath $archive -Force
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $archiveName" | Set-Content -LiteralPath ($archive + '.sha256') -Encoding Ascii
    Write-Host $archive
    Write-Host ($archive + '.sha256')
}
