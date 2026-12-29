# Windows smoke test. Run with the Unity editor version in ProjectSettings/ProjectVersion.txt.
# Builds isolated Core + Net projects and binds TCP to loopback only.
param(
    [Parameter(Mandatory = $true)][string]$Unity,
    [string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ("CityHighways-" + [guid]::NewGuid().ToString("N"))),
    [ValidateSet('moscow','amsterdam','chongqing')][string]$Map = 'moscow',
    [switch]$Cooperative
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$editor = (Resolve-Path -LiteralPath $Unity).Path
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new output directory for each run.' }
$dir = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
Write-Output "Network probe output in $dir"
$source = Join-Path $root 'Assets/CityHighways'
$city = $Map.ToLowerInvariant()
Copy-Item -LiteralPath "$source/Resources/CityHighways/Maps/$city.json" -Destination "$dir/board.json"
Set-Content -LiteralPath "$dir/board.txt" -Encoding ASCII -Value $city
if ($Cooperative) { Set-Content -LiteralPath "$dir/coop" -Encoding ASCII -Value 'coop' }
foreach ($role in 'Server','Client') {
    $project = Join-Path $dir $role
    foreach ($leaf in 'Assets/Editor','ProjectSettings','Packages') {
        New-Item -ItemType Directory -Path "$project/$leaf" | Out-Null
    }
    Copy-Item -LiteralPath "$root/ProjectSettings/ProjectVersion.txt" -Destination "$project/ProjectSettings"
    Set-Content -LiteralPath "$project/Packages/manifest.json" -Encoding ASCII -Value '{"dependencies":{"com.unity.modules.jsonserialize":"1.0.0"}}'
    foreach ($folder in 'Core','Net') {
        Copy-Item -LiteralPath "$source/$folder" -Destination "$project/Assets" -Recurse
    }
    Copy-Item -LiteralPath "$PSScriptRoot/NetRestartProbe.cs" -Destination "$project/Assets/Editor"
}

function Start-CityProbeEditor([string]$Role, [string]$Method) {
    $arguments = '-batchmode -nographics -quit -projectPath "{0}/{1}" -executeMethod NetRestartProbe.{2} -logFile "{0}/{2}.log"' -f $dir,$Role,$Method
    return Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru
}
function Wait-CityProbeFile([string]$Name) {
    $until = [DateTime]::UtcNow.AddMinutes(3)
    while (!(Test-Path -LiteralPath "$dir/$Name")) {
        if ($server.HasExited -or [DateTime]::UtcNow -gt $until) { throw "Missing $Name. See Host.log." }
        Start-Sleep -Milliseconds 250
    }
}
function Assert-CityProbeExit([System.Diagnostics.Process]$Process, [string]$Role) {
    if (!$Process.WaitForExit(240000) -or $Process.ExitCode -ne 0) { throw "Probe failed. See $Role.log." }
}

$previousDir = $env:CITY_QA_DIR
$previousSeat = $env:CITY_QA_SEAT
try {
    $env:CITY_QA_DIR = $dir
    $server = Start-CityProbeEditor Server Host
    Wait-CityProbeFile address
    # The synthetic seat credential only goes to the two client processes.
    $bytes = New-Object byte[] 32
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $env:CITY_QA_SEAT = [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
    Assert-CityProbeExit (Start-CityProbeEditor Client Guest) Guest
    Wait-CityProbeFile 'before.json'
    Assert-CityProbeExit (Start-CityProbeEditor Client Return) Return
    Assert-CityProbeExit $server Host
    if (!(Test-Path -LiteralPath "$dir/done")) { throw 'No final comparison.' }
    Write-Output "Board $city, cooperative $($Cooperative.IsPresent)"
    Write-Output 'PASS: lost reply, client process restart, bot takeover, same seat, private receipt and matching history.'
}
finally {
    $env:CITY_QA_DIR = $previousDir
    $env:CITY_QA_SEAT = $previousSeat
    Set-Content -LiteralPath "$dir/stop" -Value 'stop'
}
