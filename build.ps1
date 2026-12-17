param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System.Xaml','System.Drawing','System.Windows.Forms','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') | ForEach-Object { '/r:' + (Join-Path $fx "$_.dll") }
$sources = (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs').FullName
if (!$OutputDirectory) {
    if ((Split-Path $PSScriptRoot -Leaf) -eq '小熊快回源码') {
        $OutputDirectory = Split-Path $PSScriptRoot
    } else {
        $OutputDirectory = Join-Path $PSScriptRoot 'dist'
    }
}
[void][System.IO.Directory]::CreateDirectory($OutputDirectory)
$target = Join-Path $OutputDirectory '小熊快回.exe'
$icon = Join-Path $PSScriptRoot 'bear.ico'
function Build-QuickReply([string]$output, [string[]]$options) {
    & "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /warn:4 "/out:$output" @options @refs @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
}
if (!(Test-Path -LiteralPath $icon)) {
    $tempExe = Join-Path $PSScriptRoot 'BuildIcon.exe'
    Build-QuickReply $tempExe @()
    & $tempExe --make-icon | Out-Null
    if (!(Test-Path -LiteralPath $icon)) { throw 'Icon creation failed' }
    Remove-Item -LiteralPath $tempExe
}
Build-QuickReply $target @("/win32icon:$icon")
Write-Output $target
