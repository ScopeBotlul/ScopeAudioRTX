param([switch]$Tests)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$pf = [Environment]::GetFolderPath('ProgramFilesX86')
$vswhere = Join-Path $pf 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'MSVC x64 fehlt.' }
$msvc = (Get-ChildItem "$vs\VC\Tools\MSVC" -Directory | Sort-Object Name -Descending | Select-Object -First 1).FullName
$kits = Join-Path $pf 'Windows Kits\10'
$sdk = (Get-ChildItem "$kits\Include" -Directory | Sort-Object Name -Descending | Select-Object -First 1).Name
$env:PATH = "$msvc\bin\Hostx64\x64;$kits\bin\$sdk\x64;$env:PATH"
$env:INCLUDE = "$msvc\include;$kits\Include\$sdk\ucrt;$kits\Include\$sdk\shared;$kits\Include\$sdk\um;$kits\Include\$sdk\winrt"
$env:LIB = "$msvc\lib\x64;$kits\Lib\$sdk\ucrt\x64;$kits\Lib\$sdk\um\x64"
$opts = @('/nologo','/std:c++17','/W4','/wd4191','/wd4100','/EHsc','/utf-8','/DUNICODE','/D_UNICODE','/MT','/O2','/permissive-','/guard:cf','/Zc:__cplusplus','/Fobuild\')
$libs = @('user32.lib','gdi32.lib','gdiplus.lib','ole32.lib','shell32.lib','advapi32.lib','uuid.lib','/link','/DYNAMICBASE','/NXCOMPAT','/guard:cf')
New-Item -ItemType Directory -Force -Path 'build' | Out-Null
& cl.exe @opts /LD src\plugin.cpp /Fe:build\ScopeAudioRTX.vst3 @libs
if($LASTEXITCODE) {throw 'VST3 build failed'}
& cl.exe @opts /DSCOPE_DIAGNOSTICS src\diagnose.cpp /Fe:build\Pruefen.exe @libs
if($LASTEXITCODE){throw 'Diagnostic build failed'}
& .\src\make-icon.ps1
& "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /win32icon:build\setup.ico /platform:x64 /optimize+ /codepage:65001 /out:build\Einrichten.exe /reference:System.IO.Compression.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll /resource:src\sdk-files.txt,sdk-files.txt /resource:build\ScopeAudioRTX.vst3,Plugin /resource:build\Pruefen.exe,Pruefen.exe /resource:START.txt,Anleitung src\setup.cs src\design.cs src\ui.cs src\import.cs src\ngc.cs
if($LASTEXITCODE){throw 'Setup build failed'}
if($Tests){
    New-Item -ItemType Directory -Force -Path 'build\TestSDK\bin','build\TestSDK\features\models\ada' | Out-Null
    & cl.exe @opts /LD src\test_sdk.cpp /Fe:build\TestSDK\bin\NVAudioEffects.dll @libs
    if($LASTEXITCODE){throw 'Test DLL build failed'}
    & cl.exe @opts src\test_host.cpp /Fe:build\check.exe @libs
    if($LASTEXITCODE){throw 'Test host build failed'}
    Push-Location build
    try { & .\check.exe; if($LASTEXITCODE){throw 'Test failed'} }finally{Pop-Location}
}



