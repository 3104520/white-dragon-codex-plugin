param([string]$Output)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (!$Output) { $Output = Join-Path $repo ('dist\tests-' + [Guid]::NewGuid().ToString('N')) }
$null = New-Item -ItemType Directory -Force -Path $Output
$exe = Join-Path $Output 'WidgetTests.exe'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$parameters = @('/nologo', '/langversion:5', '/platform:x64', '/codepage:65001', '/main:WidgetTests', "/out:$exe",
    '/reference:System.Drawing.dll', '/reference:System.Web.Extensions.dll', '/reference:System.Xaml.dll')
foreach ($name in 'WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes','UIAutomationProvider') {
    $parameters += "/reference:$framework\WPF\$name.dll"
}
foreach ($name in 'dragon','thinking','celebrate','poke','pearl') {
    $key = if ($name -eq 'dragon') { 'Dragon' } else { $name }
    $parameters += "/resource:$repo\assets\$name.png,DragonQuota.$key.png"
}
$fonts = Join-Path $Output 'assets\fonts'
$null = New-Item -ItemType Directory -Force -Path $fonts
Copy-Item -LiteralPath (Join-Path $repo 'assets\fonts\ResourceHanRoundedCN-Regular.ttf') -Destination $fonts -Force
$code = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src') -File -Filter '*.cs' | Select-Object -ExpandProperty FullName)
& "$framework\csc.exe" @parameters @code (Join-Path $PSScriptRoot 'WidgetTests.cs')
if ($LASTEXITCODE) { throw 'Widget test build failed.' }
& $exe $Output
if ($LASTEXITCODE) { throw 'Widget tests failed.' }
Write-Output "Test renders: $Output"
