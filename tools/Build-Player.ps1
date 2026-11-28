param(
    [Parameter(Mandatory=$true)][string]$MediaDirectory,
    [Parameter(Mandatory=$true)][string]$VacArchive,
    [Parameter(Mandatory=$true)][string]$FfmpegSource
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$payload = Join-Path $project 'out\player'
if ((Get-FileHash -Algorithm SHA256 $VacArchive).Hash -ne '1ED42A7E763BF6237438FB62191AE88B2922F014B37658B29D7801D72C9D5357') {
    throw 'The selected archive must be the original VAC 4.71 Lite ZIP.'
}
if ((Get-FileHash -Algorithm SHA256 $FfmpegSource).Hash -ne '7138D28C96D9D3E3AF4EE3D8CAD72741F8FFB40DA90C1112235DEA3ECD3178A3') {
    throw 'The selected source must be FFmpeg 8.1.3.'
}
& dotnet build "$project\app\DropMic.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw 'The player build failed.' }
New-Item $payload -ItemType Directory -Force | Out-Null
foreach($subdir in 'Media','Microphone','Source','Notices') {
    New-Item (Join-Path $payload $subdir) -ItemType Directory -Force | Out-Null
}
Copy-Item "$project\app\bin\Release\net48\*" $payload
Copy-Item "$project\app\DropMic.ico","$project\QuickStart.txt" $payload
Copy-Item "$MediaDirectory\ffmpeg.exe","$MediaDirectory\ffprobe.exe" "$payload\Media"
Copy-Item $VacArchive "$payload\Microphone\vac471lite.zip"
Copy-Item $FfmpegSource "$payload\Source\ffmpeg-8.1.3.tar.xz"
Copy-Item "$PSScriptRoot\build-media.sh" "$payload\Source"
Copy-Item "$project\Notices\*" "$payload\Notices"
$output = Join-Path $project 'out\DropMic-Setup-x64.exe'
& makensis "/DPAYLOAD=$payload" "/DOUTPUT=$output" "$project\setup\Player.nsi"
if ($LASTEXITCODE -ne 0) { throw 'The Windows installer build failed.' }
Write-Output $output
