[CmdletBinding()]
param(
    # Scenario .cs file defining `public static class PlaytestScenario { public static async Task Run(Playtest pt) }`.
    [Parameter(Mandatory = $true)]
    [string]$Scenario,

    # Gameplay scene the scenario expects to become active (the open Editor scene is played as is).
    [string]$Scene = 'Scene_TechnicalPrototype',

    # Evidence label, e.g. "<feature>/<FEAT-ID>/<CASE-ID>"; defaults to the scenario name.
    [string]$Label,

    [string]$OutputDirectory = '.ai/evidence/playtest',

    [ValidateRange(10, 1800)]
    [int]$TimeoutSeconds = 120,

    [string]$UnityCliPath
)

# Agent playtest driver: Edit mode -> Play Mode -> one in-memory `script run` (harness + scenario) -> Edit mode,
# then checks that Git sees no change under Assets/, ProjectSettings/ and Packages/: tracked, untracked
# and ignored files appearing or disappearing (edits inside already ignored files are not detected). Exit codes: 0 passed, 1 failed, 4 editor_unavailable,
# 5 inconclusive, 6 not_completed, 7 project_changed.

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$scenarioPath = if ([System.IO.Path]::IsPathRooted($Scenario)) { $Scenario } else { Join-Path $projectRoot $Scenario }
$scenarioPath = [System.IO.Path]::GetFullPath($scenarioPath)
if ([string]::IsNullOrWhiteSpace($Label)) { $Label = [System.IO.Path]::GetFileNameWithoutExtension($scenarioPath) }
$outputRoot = if ([System.IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $projectRoot $OutputDirectory }
$runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 6)
$runDirectory = [System.IO.Path]::GetFullPath((Join-Path (Join-Path $outputRoot $Label) $runId))
New-Item -ItemType Directory -Path $runDirectory -Force | Out-Null
$logDirectory = Join-Path $runDirectory 'cli'
New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
$resultPath = Join-Path $runDirectory 'result.json'
$script:commandRecords = [System.Collections.Generic.List[object]]::new()
$script:cli = $null
$script:enteredPlayMode = $false

function Write-PlaytestResult {
    param([string]$Status, [int]$ExitCode, [string]$Message, [AllowNull()][object]$Scenario = $null, [AllowNull()][object]$Project = $null)

    $result = [ordered]@{
        schema_version = 1
        status = $Status
        exit_code = $ExitCode
        message = $Message
        scenario_file = $scenarioPath
        expected_scene = $Scene
        label = $Label
        scenario = $Scenario
        project_check = $Project
        evidence_directory = $runDirectory
        commands = @($script:commandRecords)
        recorded_at = (Get-Date).ToUniversalTime().ToString('o')
    }
    $json = $result | ConvertTo-Json -Depth 8
    Set-Content -LiteralPath $resultPath -Value $json -Encoding utf8
    Write-Output $json
    exit $ExitCode
}

function Resolve-UnityCli {
    $candidate = if ($UnityCliPath) { $UnityCliPath }
        elseif ($env:TROUGHGAME_UNITY_CLI_PATH) { $env:TROUGHGAME_UNITY_CLI_PATH }
        elseif (Get-Command unity -ErrorAction SilentlyContinue) { (Get-Command unity).Source }
        elseif ($env:LOCALAPPDATA -and (Test-Path (Join-Path $env:LOCALAPPDATA 'Unity\bin\unity.exe'))) { Join-Path $env:LOCALAPPDATA 'Unity\bin\unity.exe' }
        else { $null }
    if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) { return [System.IO.Path]::GetFullPath($candidate) }
    return $null
}

function Get-Prop {
    param([AllowNull()][object]$Object, [string]$Name)
    if ($null -eq $Object) { return $null }
    $p = $Object.PSObject.Properties | Where-Object { $_.Name -eq $Name } | Select-Object -First 1
    if ($null -eq $p) { return $null }
    return $p.Value
}

# Pipeline 1.0 (CLI 1.0.1): command names are space-separated groups ('editor status', 'script run'),
# parameters are kebab-case, stdout carries only the result JSON and failures go to stderr with a
# non-zero exit code.
function Invoke-Pipeline {
    param([string]$Name, [string[]]$Arguments)
    $seq = '{0:D2}' -f ($script:commandRecords.Count + 1)
    $slug = $Name -replace '[^A-Za-z0-9]+', '_'
    $out = Join-Path $logDirectory "$seq-$slug.json"
    $err = Join-Path $logDirectory "$seq-$slug.stderr.log"
    $all = @('command') + @($Name -split ' ') + $Arguments + @('--project-path', $projectRoot, '--caller', 'plugin', '--skill', 'unity-agent-playtest', '--format', 'json', '--no-banner', '--no-pager')
    # Failures arrive on stderr; keep them as data instead of a terminating NativeCommandError.
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $stdout = & $script:cli @all 2> $err }
    finally { $ErrorActionPreference = $previousPreference }
    $code = $LASTEXITCODE
    Set-Content -LiteralPath $out -Value $stdout -Encoding utf8
    $payload = $null
    try { $payload = ($stdout | Out-String) | ConvertFrom-Json } catch { }
    $stderrText = ''
    if (Test-Path -LiteralPath $err) { $stderrText = "$(Get-Content -LiteralPath $err -Raw)" }
    # Some commands (editor.playmode start/stop) print nothing on success. CLI-side failures such as
    # EDITOR_NOT_RUNNING print an envelope {success:false, errors:[...]} on stdout instead of stderr.
    $cliErrors = @(Get-Prop $payload 'errors')
    if ((Get-Prop $payload 'success') -eq $false -and $cliErrors.Count -gt 0) {
        if ($code -eq 0) { $code = 6 }
        if (-not $stderrText.Trim()) { $stderrText = "$(Get-Prop $cliErrors[0] 'code'): $(Get-Prop $cliErrors[0] 'message')" }
        $payload = $null
    }
    $script:commandRecords.Add([pscustomobject][ordered]@{ command = $Name; exit_code = $code; stdout = $out })
    $errorCode = $null
    if ($code -ne 0) { $errorCode = if ($stderrText -match '(?i)timed? ?out') { 'EDITOR_TIMEOUT' } else { 'COMMAND_FAILED' } }
    return [pscustomobject]@{ ExitCode = $code; Payload = $payload; ErrorCode = $errorCode; Error = $stderrText.Trim() }
}

# Polls the Pipeline command 'editor status' until the Editor is reachable and neither compiling nor
# reloading (the playtest records each poll; `unity status --until-ready` leaves no evidence).
function Wait-EditorReady {
    param([int]$Seconds = 180)
    $seq = '{0:D2}' -f ($script:commandRecords.Count + 1)
    $out = Join-Path $logDirectory "$seq-wait-ready.txt"
    $log = New-Object System.Collections.Generic.List[string]
    $deadline = (Get-Date).AddSeconds($Seconds)
    $ready = $false
    do {
        $text = & $script:cli command editor status --project-path $projectRoot --caller plugin --skill unity-agent-playtest --format json --no-banner --no-pager 2>$null
        $ok = $LASTEXITCODE -eq 0
        $r = $null
        try { $r = ($text | Out-String) | ConvertFrom-Json } catch { }
        if (-not $ok -or $null -eq $r -or $null -eq (Get-Prop $r 'playMode')) { $log.Add("$(Get-Date -Format o) unreachable") }
        else {
            $log.Add("$(Get-Date -Format o) status=$(Get-Prop $r 'status') compiling=$(Get-Prop $r 'compiling') reload=$(Get-Prop $r 'domainReloadInProgress') playMode=$(Get-Prop $r 'playMode')")
            if ((Get-Prop $r 'compiling') -ne $true -and (Get-Prop $r 'domainReloadInProgress') -ne $true) { $ready = $true; break }
        }
        Start-Sleep -Seconds 1
    } while ((Get-Date) -lt $deadline)
    Set-Content -LiteralPath $out -Value ($log -join "`n") -Encoding utf8
    $script:commandRecords.Add([pscustomobject][ordered]@{ command = 'wait editor status ready'; exit_code = $(if ($ready) { 0 } else { 6 }); stdout = $out })
    return $ready
}

function Get-PlayMode {
    $s = Invoke-Pipeline -Name 'editor status' -Arguments @()
    if ($s.ExitCode -ne 0) { return $null }
    return [pscustomobject]@{ Status = [string](Get-Prop $s.Payload 'status'); PlayMode = [string](Get-Prop $s.Payload 'playMode') }
}

function Get-ProjectSnapshot {
    $status = & git -c "safe.directory=$($projectRoot -replace '\\','/')" -C $projectRoot status --porcelain --untracked-files=all --ignored -- Assets ProjectSettings Packages 2>$null
    return (@($status) -join "`n")
}

# Stops Play Mode and confirms through 'editor status' that the Editor is back in Edit mode;
# $script:playModeStopped stays $false when the stop is not confirmed.
function Stop-PlayModeSafely {
    if (-not $script:enteredPlayMode) { return }
    $stop = Invoke-Pipeline -Name 'editor.playmode stop' -Arguments @()
    $ready = Wait-EditorReady
    $deadline = (Get-Date).AddSeconds(30)
    $state = $null
    do {
        $state = Get-PlayMode
        if ($state -and $state.PlayMode -eq 'stopped') { break }
        Start-Sleep -Seconds 2
    } while ((Get-Date) -lt $deadline)
    $script:playModeStopped = [bool]($state -and $state.PlayMode -eq 'stopped')
    if (-not $script:playModeStopped) {
        $script:stopProblem = "stop exit code $($stop.ExitCode), editor ready $ready, play mode '$(if ($state) { $state.PlayMode } else { 'unreachable' })'"
    }
    $script:enteredPlayMode = $false
}

$script:cli = Resolve-UnityCli
if (-not $script:cli) { Write-PlaytestResult -Status 'editor_unavailable' -ExitCode 4 -Message 'Unity CLI was not found.' }
if (-not (Test-Path -LiteralPath $scenarioPath -PathType Leaf)) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "Scenario file not found: $scenarioPath" }
if ($scenarioPath.StartsWith((Join-Path $projectRoot 'Assets'), [StringComparison]::OrdinalIgnoreCase)) {
    Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message 'Scenario files must live outside Assets/.'
}

$state = Get-PlayMode
if ($null -eq $state) { Write-PlaytestResult -Status 'editor_unavailable' -ExitCode 4 -Message 'No connected Unity Editor for this project (Pipeline unreachable). Do not start a fallback Editor.' }
if ($state.Status -eq 'blocked_by_dialog') { Write-PlaytestResult -Status 'editor_unavailable' -ExitCode 4 -Message 'The Editor is blocked by a modal dialog; ask the developer to close it.' }
if ($state.PlayMode -ne 'stopped') { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "The Editor is already in play mode '$($state.PlayMode)'; the developer may be using it." }

$before = Get-ProjectSnapshot

# Harness + scenario -> one in-memory compilation unit (outside Assets/, no domain reload).
$harness = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'PlaytestHarness.cs') -Raw
$scenarioText = Get-Content -LiteralPath $scenarioPath -Raw
$usingPattern = '(?m)^\s*using\s+[A-Za-z0-9_.=\s]+;\s*$'
$usings = @([regex]::Matches($harness + "`n" + $scenarioText, $usingPattern) | ForEach-Object { $_.Value.Trim() }) | Sort-Object -Unique
$body = ([regex]::Replace($harness, $usingPattern, '')) + "`n" + ([regex]::Replace($scenarioText, $usingPattern, ''))
$combinedPath = Join-Path $runDirectory 'playtest-run.cs'
Set-Content -LiteralPath $combinedPath -Value (($usings -join "`n") + "`n" + $body) -Encoding utf8

# 'script run' --timeout (seconds) bounds the whole command, default 60. The first in-memory compile
# after an Editor start can be slow, so give it room and retry a timeout once; a timeout is not a
# compile error.
$compileArgs = @('--file', $combinedPath, '--dry-run', 'true', '--timeout', '150')
$compile = Invoke-Pipeline -Name 'script run' -Arguments $compileArgs
if ($compile.ExitCode -ne 0 -and $compile.ErrorCode -eq 'EDITOR_TIMEOUT') {
    $compile = Invoke-Pipeline -Name 'script run' -Arguments $compileArgs
}
if ($compile.ExitCode -ne 0) {
    if ($compile.ErrorCode -eq 'EDITOR_TIMEOUT') {
        Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message 'The Editor did not finish the scenario compile check in time (twice); it may be busy. Nothing ran.'
    }
    Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "Scenario does not compile: $($compile.Error)" -Scenario (Get-Prop $compile.Payload 'diagnostics')
}

[void](Invoke-Pipeline -Name 'console clear' -Arguments @())
$play = Invoke-Pipeline -Name 'editor.playmode start' -Arguments @()
if ($play.ExitCode -ne 0) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message 'The Editor did not enter play mode.' }
$script:enteredPlayMode = $true
$script:playModeStopped = $false
$script:stopProblem = $null

$scenarioResult = $null
$message = $null
try {
    [void](Wait-EditorReady)
    $deadline = (Get-Date).AddSeconds(60)
    do {
        $state = Get-PlayMode
        if ($state -and $state.PlayMode -eq 'playing') { break }
        Start-Sleep -Seconds 2
    } while ((Get-Date) -lt $deadline)
    if (-not $state -or $state.PlayMode -ne 'playing') { throw 'Play mode did not start within 60 seconds.' }

    $evidence = $runDirectory -replace '\\', '/'
    $argsJson = ConvertTo-Json -Compress -InputObject @($evidence, $Scene, [double]$TimeoutSeconds)
    # TimeoutSeconds bounds each wait inside the scenario; the whole scenario gets twice that.
    $runBudgetSeconds = 2 * $TimeoutSeconds
    # Windows PowerShell 5.1 drops embedded double quotes when passing arguments to native programs.
    if ($PSVersionTable.PSVersion.Major -lt 7) { $argsJson = $argsJson -replace '"', '\"' }
    $run = Invoke-Pipeline -Name 'script run' -Arguments @('--file', $combinedPath, '--entry', 'PlaytestEntry.Run', '--args', $argsJson, '--timeout', [string]$runBudgetSeconds)
    $raw = Get-Prop $run.Payload 'result'
    if ($raw -is [string] -and $raw) { $scenarioResult = $raw | ConvertFrom-Json }
    elseif ($null -ne $raw -and $null -ne (Get-Prop $raw 'status')) { $scenarioResult = $raw }
    if ($null -eq $scenarioResult) { $message = "script run returned no scenario result. $($run.Error)".Trim() }
}
catch { $message = [string]$_ }
finally { Stop-PlayModeSafely }

$after = Get-ProjectSnapshot
$strayAssets = Test-Path -LiteralPath (Join-Path $projectRoot 'Assets\.ai')
$projectCheck = [ordered]@{ unchanged = ($before -eq $after -and -not $strayAssets); before = $before; after = $after; stray_assets_ai = $strayAssets }
if (-not $projectCheck.unchanged) {
    Write-PlaytestResult -Status 'project_changed' -ExitCode 7 -Message 'Assets/, ProjectSettings/ or Packages/ changed during the playtest; review before continuing.' -Scenario $scenarioResult -Project $projectCheck
}
if (-not $script:playModeStopped) {
    Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "Play Mode did not stop after the scenario ($($script:stopProblem)); stop it in the Editor before the next run. The scenario verdict is not reported." -Scenario $scenarioResult -Project $projectCheck
}
if ($null -eq $scenarioResult) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message $message -Project $projectCheck }

switch ([string]$scenarioResult.status) {
    'passed' { Write-PlaytestResult -Status 'passed' -ExitCode 0 -Message 'All scenario checks passed with a clean console.' -Scenario $scenarioResult -Project $projectCheck }
    'failed' { Write-PlaytestResult -Status 'failed' -ExitCode 1 -Message 'A scenario check failed or the console has errors.' -Scenario $scenarioResult -Project $projectCheck }
    default { Write-PlaytestResult -Status 'inconclusive' -ExitCode 5 -Message 'The scenario could not establish a verdict.' -Scenario $scenarioResult -Project $projectCheck }
}
