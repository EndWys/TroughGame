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

# Agent playtest driver: Edit mode -> Play Mode -> one in-memory run_script (harness + scenario) -> Edit mode,
# then proves the project was not changed. Exit codes: 0 passed, 1 failed, 4 editor_unavailable,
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

function Invoke-Pipeline {
    param([string]$Name, [string[]]$Arguments)
    $seq = '{0:D2}' -f ($script:commandRecords.Count + 1)
    $out = Join-Path $logDirectory "$seq-$Name.json"
    $err = Join-Path $logDirectory "$seq-$Name.stderr.log"
    $all = @('command', $Name) + $Arguments + @('--project-path', $projectRoot, '--caller', 'plugin', '--skill', 'unity-agent-playtest', '--format', 'json', '--no-banner', '--no-pager')
    $stdout = & $script:cli @all 2> $err
    $code = $LASTEXITCODE
    Set-Content -LiteralPath $out -Value $stdout -Encoding utf8
    $envelope = $null
    try { $envelope = Get-Content -LiteralPath $out -Raw | ConvertFrom-Json } catch { }
    if ($code -eq 0 -and (Get-Prop $envelope 'success') -ne $true) { $code = 6 }
    $script:commandRecords.Add([pscustomobject][ordered]@{ command = $Name; exit_code = $code; stdout = $out })
    $payload = Get-Prop (Get-Prop $envelope 'data') 'result'
    $errorCode = $null
    $errors = @(Get-Prop $envelope 'errors')
    if ($errors.Count -gt 0 -and $null -ne $errors[0]) { $errorCode = [string](Get-Prop $errors[0] 'code') }
    return [pscustomobject]@{ ExitCode = $code; Payload = $payload; Envelope = $envelope; ErrorCode = $errorCode }
}

# Polls the Pipeline command editor_status until the Editor is reachable and neither compiling nor
# reloading. Not `unity status`: CLI 1.0.1 sends it to Pipeline 0.7.0-exp.1 as the unknown command
# 'editor status', which logs a console error and would fail the console gate.
function Wait-EditorReady {
    param([int]$Seconds = 180)
    $seq = '{0:D2}' -f ($script:commandRecords.Count + 1)
    $out = Join-Path $logDirectory "$seq-wait-ready.txt"
    $log = New-Object System.Collections.Generic.List[string]
    $deadline = (Get-Date).AddSeconds($Seconds)
    $ready = $false
    do {
        $text = & $script:cli command editor_status --project-path $projectRoot --caller plugin --skill unity-agent-playtest --format json --no-banner --no-pager 2>$null
        $r = $null
        try { $r = Get-Prop (Get-Prop (($text | Out-String) | ConvertFrom-Json) 'data') 'result' } catch { }
        if ($null -eq $r) { $log.Add("$(Get-Date -Format o) unreachable") }
        else {
            $log.Add("$(Get-Date -Format o) status=$(Get-Prop $r 'status') compiling=$(Get-Prop $r 'compiling') reload=$(Get-Prop $r 'domainReloadInProgress') playMode=$(Get-Prop $r 'playMode')")
            if ((Get-Prop $r 'compiling') -ne $true -and (Get-Prop $r 'domainReloadInProgress') -ne $true) { $ready = $true; break }
        }
        Start-Sleep -Seconds 1
    } while ((Get-Date) -lt $deadline)
    Set-Content -LiteralPath $out -Value ($log -join "`n") -Encoding utf8
    $script:commandRecords.Add([pscustomobject][ordered]@{ command = 'wait editor_status ready'; exit_code = $(if ($ready) { 0 } else { 6 }); stdout = $out })
    return $ready
}

function Get-PlayMode {
    $s = Invoke-Pipeline -Name 'editor_status' -Arguments @()
    if ($s.ExitCode -ne 0) { return $null }
    return [pscustomobject]@{ Status = [string](Get-Prop $s.Payload 'status'); PlayMode = [string](Get-Prop $s.Payload 'playMode') }
}

function Get-ProjectSnapshot {
    $status = & git -c "safe.directory=$($projectRoot -replace '\\','/')" -C $projectRoot status --porcelain --untracked-files=all -- Assets ProjectSettings Packages 2>$null
    return (@($status) -join "`n")
}

function Stop-PlayModeSafely {
    if (-not $script:enteredPlayMode) { return }
    [void](Invoke-Pipeline -Name 'editor_stop' -Arguments @())
    [void](Wait-EditorReady)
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

# run_script has two limits: the CLI wait (--timeout, seconds) and the Editor-side wait (--timeout_ms,
# default 30000). The first in-memory compile after an Editor start can exceed 30 s, so give it room
# and retry a timeout once; a timeout is not a compile error.
$compileArgs = @('--file', $combinedPath, '--dry_run', 'true', '--timeout_ms', '120000', '--timeout', '150')
$compile = Invoke-Pipeline -Name 'run_script' -Arguments $compileArgs
if ($compile.ExitCode -ne 0 -and $compile.ErrorCode -eq 'EDITOR_TIMEOUT') {
    $compile = Invoke-Pipeline -Name 'run_script' -Arguments $compileArgs
}
if ($compile.ExitCode -ne 0) {
    if ($compile.ErrorCode -eq 'EDITOR_TIMEOUT') {
        Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message 'The Editor did not finish the scenario compile check in time (twice); it may be busy. Nothing ran.'
    }
    Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "Scenario does not compile ($($compile.ErrorCode))." -Scenario (Get-Prop $compile.Payload 'diagnostics')
}

[void](Invoke-Pipeline -Name 'clear_console' -Arguments @())
$play = Invoke-Pipeline -Name 'editor_play' -Arguments @()
if ($play.ExitCode -ne 0) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message 'The Editor did not enter play mode.' }
$script:enteredPlayMode = $true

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
    $run = Invoke-Pipeline -Name 'run_script' -Arguments @('--file', $combinedPath, '--entry', 'PlaytestEntry.Run', '--args', $argsJson, '--timeout_ms', [string]($runBudgetSeconds * 1000), '--timeout', [string]($runBudgetSeconds + 30))
    $raw = Get-Prop $run.Payload 'result'
    if ($raw -is [string] -and $raw) { $scenarioResult = $raw | ConvertFrom-Json }
    if ($null -eq $scenarioResult) { $message = 'run_script returned no scenario result.' }
}
catch { $message = [string]$_ }
finally { Stop-PlayModeSafely }

$after = Get-ProjectSnapshot
$strayAssets = Test-Path -LiteralPath (Join-Path $projectRoot 'Assets\.ai')
$projectCheck = [ordered]@{ unchanged = ($before -eq $after -and -not $strayAssets); before = $before; after = $after; stray_assets_ai = $strayAssets }
if (-not $projectCheck.unchanged) {
    Write-PlaytestResult -Status 'project_changed' -ExitCode 7 -Message 'Assets/, ProjectSettings/ or Packages/ changed during the playtest; review before continuing.' -Scenario $scenarioResult -Project $projectCheck
}
if ($null -eq $scenarioResult) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message $message -Project $projectCheck }

switch ([string]$scenarioResult.status) {
    'passed' { Write-PlaytestResult -Status 'passed' -ExitCode 0 -Message 'All scenario checks passed with a clean console.' -Scenario $scenarioResult -Project $projectCheck }
    'failed' { Write-PlaytestResult -Status 'failed' -ExitCode 1 -Message 'A scenario check failed or the console has errors.' -Scenario $scenarioResult -Project $projectCheck }
    default { Write-PlaytestResult -Status 'inconclusive' -ExitCode 5 -Message 'The scenario could not establish a verdict.' -Scenario $scenarioResult -Project $projectCheck }
}
