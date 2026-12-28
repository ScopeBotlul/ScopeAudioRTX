param([Parameter(Mandatory=$true)][string]$Archive)
$ErrorActionPreference='Stop'
$zip=(Resolve-Path -LiteralPath $Archive).Path
Set-Location -LiteralPath $PSScriptRoot
& "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /main:Smoke /platform:x64 /optimize+ /codepage:65001 /out:build\CheckSetup.exe /reference:System.IO.Compression.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll /resource:src\sdk-files.txt,sdk-files.txt /resource:build\ScopeAudioRTX.vst3,Plugin /resource:build\Pruefen.exe,Pruefen.exe /resource:START.txt,Anleitung src\setup.cs src\design.cs src\ui.cs src\import.cs src\ngc.cs src\test_setup.cs
if($LASTEXITCODE){throw 'Setup test compile error'}
Set-Location -LiteralPath build
& .\CheckSetup.exe $zip "$pwd\SDK-Test"
if($LASTEXITCODE){throw 'Setup test failed'}

