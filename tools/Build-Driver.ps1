param([string]$KitVersion = '10.0.26100.0')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$package = Join-Path $root 'out\driver-package'
$build = Join-Path $root 'out\driver-build'
New-Item $build,$package -ItemType Directory -Force | Out-Null
& msbuild "$root\driver\DropMicAudio.vcxproj" /nologo /t:Build /p:Configuration=Release /p:Platform=x64 "/p:OutDir=$build\" "/p:WindowsTargetPlatformVersion=$KitVersion"
if ($LASTEXITCODE -ne 0) { throw 'The driver build failed.' }
Copy-Item "$build\DropMicAudio.sys","$root\driver\DropMicAudio.inf" $package -Force
$kits = Get-ItemPropertyValue 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' 'KitsRoot10'
& "$kits\bin\$KitVersion\x86\Inf2Cat.exe" "/driver:$package" /os:10_GE_X64 /uselocaltime
if ($LASTEXITCODE -ne 0) { throw 'The driver catalog could not be created.' }
Write-Output "Unsigned driver package: $package"
