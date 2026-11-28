param(
    [Parameter(Mandatory=$true)][string]$DriverPackage,
    [string]$MediaDirectory,
    [switch]$Development
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$payload = Join-Path $project 'out\payload'
if (!$MediaDirectory) { $MediaDirectory = Join-Path $project 'prebuilt\Media' }
function Run([string]$tool, [string[]]$commandArgs) {
    & $tool @commandArgs
    if ($LASTEXITCODE -ne 0) { throw "$tool exited with $LASTEXITCODE" }
}
foreach($name in 'DropMicAudio.sys','DropMicAudio.inf','DropMicAudio.cat') {
    if (!(Test-Path (Join-Path $DriverPackage $name))) { throw "The completed driver package must contain $name." }
}
New-Item $payload,"$payload\Driver","$payload\Media","$payload\Notices" -ItemType Directory -Force | Out-Null
Run 'dotnet' @('build',"$project\app\DropMic.csproj",'-c','Release')
Run 'cl' @('/nologo','/O2','/MT','/EHsc','/std:c++17',"$project\setup\Device.cpp","/Fo$payload\Device.obj","/Fe$payload\DropMicDevice.exe",'/link','setupapi.lib','newdev.lib','cfgmgr32.lib')
Copy-Item "$project\app\bin\Release\net48\*" $payload
Copy-Item "$DriverPackage\DropMicAudio.*" "$payload\Driver"
Copy-Item "$MediaDirectory\ffmpeg.exe","$MediaDirectory\ffprobe.exe" "$payload\Media"
Copy-Item "$project\Notices\*" "$payload\Notices"
$installer = Join-Path $project 'out\DropMic-Setup-x64.exe'
$opts = @("/DPAYLOAD=$payload","/DOUTPUT=$installer")
if($Development) { $opts += '/DDEVBUILD' }
Run 'makensis' ($opts + "$project\setup\DropMic.nsi")
Write-Output $installer
