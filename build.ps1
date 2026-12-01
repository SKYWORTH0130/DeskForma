param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path $framework)) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc = Join-Path $framework 'csc.exe'
$refs = @('System.Core','System.Xml','System.Drawing','System.Windows.Forms','System.Xaml','System.Net.Http','System.Web.Extensions','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') | ForEach-Object { '/r:' + (Join-Path $framework ($_ + '.dll')) }
New-Item -ItemType Directory -Force bin | Out-Null
$sources = @(Get-ChildItem -Path src -Filter *.cs | ForEach-Object FullName)
& $csc /nologo /optimize+ /codepage:65001 /target:winexe /platform:anycpu /win32manifest:src\app.manifest /win32icon:src\DeskForma.ico /out:bin\DeskForma.exe @refs @sources
if ($LASTEXITCODE) { throw 'DeskForma build failed.' }
if ($Test) {
    & $csc /nologo /optimize+ /codepage:65001 /target:exe /main:DeskForma.Checks /out:bin\Checks.exe @refs @sources tests\Checks.cs
    if ($LASTEXITCODE) { throw 'Test build failed.' }
    & .\bin\Checks.exe
    if ($LASTEXITCODE) { throw 'Checks failed.' }
}
Write-Host (Resolve-Path bin\DeskForma.exe)
