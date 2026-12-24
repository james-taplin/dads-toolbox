param(
    [string]$EditorPath = 'B:\Games\Unity 2019.4.40f1\Editor\Unity.exe',
    [string]$GamePath = 'B:\SteamLibrary\steamapps\common\Derail Valley',
    [string]$ToolboxDll,
    [string]$EvidencePath,
    [int]$TimeoutSeconds = 180
)
$ErrorActionPreference = 'Stop'
$fixtureRoot = Split-Path -Parent $PSScriptRoot
if (-not $ToolboxDll) { $ToolboxDll = Join-Path $fixtureRoot 'build\DadsToolbox.dll' }
if (-not (Test-Path -LiteralPath $EditorPath)) { throw "Unity Editor missing: $EditorPath" }
if (-not (Test-Path -LiteralPath $ToolboxDll)) { throw 'Build the Toolbox DLL before running the native fixture.' }
$fixtureProjectPath = Join-Path $PSScriptRoot 'UnityFixture'
# A separate evidence path keeps a run against an older DLL away from the current receipt.
$fixtureEvidencePath = if ($EvidencePath) { [IO.Path]::GetFullPath($EvidencePath) } else { Join-Path $fixtureRoot 'evidence\platform-tracks' }
New-Item -ItemType Directory -Force -Path $fixtureEvidencePath | Out-Null
$env:TOOLBOX_FIXTURE_DLL = [IO.Path]::GetFullPath($ToolboxDll)
$env:TOOLBOX_GAME_PATH = [IO.Path]::GetFullPath($GamePath)
$env:TOOLBOX_FIXTURE_OUT = $fixtureEvidencePath
$fixtureLogPath = Join-Path $fixtureEvidencePath 'unity-windowed.log'
$fixtureCheckPath = Join-Path $fixtureEvidencePath 'native-fixture-checks.txt'
if (Test-Path -LiteralPath $fixtureCheckPath) { Move-Item -LiteralPath $fixtureCheckPath -Destination ($fixtureCheckPath + '.previous') -Force }
# This installed Unity 2019 desktop entitlement rejects batch mode. Use its
# working desktop path in a hidden window and let the fixture exit the Editor.
$fixtureArgs = @('-projectPath', ('"' + $fixtureProjectPath + '"'), '-executeMethod', 'NativePlatformTrackChecks.Run', '-logFile', ('"' + $fixtureLogPath + '"'))
$fixtureProcess = Start-Process -FilePath $EditorPath -ArgumentList $fixtureArgs -WindowStyle Hidden -PassThru
$fixtureTimer = [Diagnostics.Stopwatch]::StartNew()
while (-not $fixtureProcess.WaitForExit(1000)) {
    if ($fixtureTimer.Elapsed.TotalSeconds -gt $TimeoutSeconds) {
        Stop-Process -Id $fixtureProcess.Id
        throw "Isolated Unity fixture timed out. See $fixtureLogPath"
    }
}
if (-not (Test-Path -LiteralPath $fixtureCheckPath)) { throw "Unity did not produce a test verdict. See $fixtureLogPath" }
$fixtureChecks = Get-Content -LiteralPath $fixtureCheckPath -Raw
Write-Output $fixtureChecks
if ($fixtureProcess.ExitCode -ne 0 -or $fixtureChecks -notmatch 'Checks: \d+; failures: 0') { throw 'Native platform track fixture failed.' }
if ($fixtureChecks -notmatch 'Checks: (\d+); failures: 0' -or [int]$Matches[1] -le 0) { throw 'Missing platform track checks.' }
$count = [int]$Matches[1]
$inputs = @($PSCommandPath, (Join-Path $fixtureProjectPath 'Assets/Editor/NativePlatformTrackChecks.cs'), $EditorPath)
$inputs += @('DerailValley_Data/Managed/Assembly-CSharp.dll','DerailValley_Data/Managed/DV.RailTrack.dll',
    'DerailValley_Data/Managed/DV.PointSet.dll','DerailValley_Data/Managed/DV.OriginShiftInfo.dll',
    'DerailValley_Data/Managed/UnityModManager/0Harmony.dll','DerailValley_Data/Managed/UnityModManager/UnityModManager.dll',
    'Mods/DV_People/DV_People.dll') | ForEach-Object { Join-Path $GamePath $_ }
[ordered]@{
    exitCode = 0; passed = $count; failed = 0
    toolbox = Get-FileHash -LiteralPath $ToolboxDll | Select-Object Path,Hash
    inputs = @($inputs | ForEach-Object { Get-FileHash -LiteralPath $_ | Select-Object Path,Hash })
    verdict = Get-FileHash -LiteralPath $fixtureCheckPath | Select-Object Path,Hash
    scope = 'Installed DV People markers, track search, cache and loading step against native track types on generated rails in Unity Editor. No game launch, real stations, trains or boarding.'
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $fixtureEvidencePath 'receipt.json') -Encoding utf8
