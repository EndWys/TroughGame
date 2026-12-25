[CmdletBinding()]
param(
    # Scenario .cs file defining `public static class PlaytestScenario { public static async Task Run(Playtest pt) }`.
    # Several files with -Network run as one batch: one MPPM start per network profile for all of them.
    [Parameter(Mandatory = $true)]
    [string[]]$Scenario,

    # Gameplay scene the scenario expects to become active (the open Editor scene is played as is).
    [string]$Scene = 'Scene_TechnicalPrototype',

    # Evidence label, e.g. "<feature>/<FEAT-ID>/<CASE-ID>"; defaults to the scenario name.
    [string]$Label,

    [string]$OutputDirectory = '.ai/evidence/playtest',

    [ValidateRange(10, 1800)]
    [int]$TimeoutSeconds = 120,

    [string]$UnityCliPath,

    # Network mode: runs the scenario at once as host (main Editor) and client (MPPM virtual player).
    [switch]$Network,

    # Network conditions for -Network, applied in memory in both processes: standard (ideal and poor one after
    # another, one verdict), ideal, good, typical, poor, none (= ideal) or lag<ms>[jit<ms>][loss<percent>].
    [ValidatePattern('^(standard|none|ideal|good|typical|poor|lag\d+(jit\d+)?(loss\d+)?)$')]
    [string]$NetworkProfile = 'none',

    # MPPM Play Mode Scenario with the main Editor and one clone, made active before the run.
    [string]$MppmScenario = 'Assets/Settings/PlayMode/AgentNetTest.asset',

    # Unity project to drive; defaults to the project this script lives in (use it to run a copy of the tools
    # from another worktree against the project the Editor has open).
    [string]$ProjectRoot,

    # -Network MPPM session handling. Own: start, run, stop (default). Open: only start the MPPM scenario and wait
    # until both Editors play. Attached: run the scenario in an already open session and leave it open. Close: stop it.
    # Batch runs use Open, Attached and Close internally; the first Attached scenario starts the Fusion session
    # and the later ones reuse it.
    [ValidateSet('Own', 'Open', 'Attached', 'Close')]
    [string]$Session = 'Own',

    # Only compile the scenario files in the connected Editor: no Play Mode, no scene or project check.
    [switch]$CompileOnly,

    # Batch wall-clock budget in minutes, checked before each scenario. Scenarios not started are reported as
    # not_run and the batch ends inconclusive, so a stuck milestone cannot loop for hours.
    [ValidateRange(5, 240)]
    [int]$MaxBatchMinutes = 45,

    # Wall-clock cap of one invocation (one scenario run, or one step of a batch), in minutes. Past it the run stops
    # itself: diagnosis, cleanup of Play Mode, status 'stalled'. Every CLI call also has its own timeout and is killed.
    [ValidateRange(3, 120)]
    [int]$MaxRunMinutes = 15,

    # Internal: process id that owns the Play Mode session (the batch parent for its child steps).
    [int]$OwnerPid = 0
)

# Agent playtest driver: Edit mode -> Play Mode -> one in-memory `script run` (harness + scenario) -> Edit mode,
# then checks that Git sees no change under Assets/, ProjectSettings/ and Packages/: tracked, untracked
# and ignored files appearing or disappearing (edits inside already ignored files are not detected). Exit codes: 0 passed, 1 failed, 4 editor_unavailable,
# 5 inconclusive, 6 not_completed, 7 project_changed.
# -Network: the MPPM scenario starts the main Editor and one virtual player (clone); the same scenario file
# runs in both at once (each `script run` only starts its role; results come back as files), then the MPPM scenario
# stops. One run = one MPPM start: restarting a Fusion session inside one Play session breaks the game's input.
# Several scenario files with -Network: one MPPM start per profile for the whole batch; the scenarios run one after
# another in the same Fusion session, so they must not restart it; after a scenario that leaves or rejoins, the
# batch restarts MPPM.
# Stalls: every Unity CLI call runs as a child process with a timeout (its own --timeout plus 120 s, else 600 s) and is
# killed past it; the wait loops check -MaxRunMinutes. A stall writes diagnosis.txt (Editor status, instances, signals,
# last commands, suggested action), stops Play Mode through the normal cleanup and ends as status 'stalled' (exit 6).
# Batch session health: after each scenario the harness reports session_intact and state_clean (the feature's optional
# `_baseline.cs`, class PlaytestBaseline). Either one false -> the next scenario gets a fresh MPPM session. A scenario that
# reports setup_failed (its start-up baseline was dirty) is retried once in a fresh session; setup_failed in a session
# that was just opened ends the batch (the remaining scenarios are not_run). A marker file .active-run.json records who
# owns Play Mode; a start finds a stopped owner and stops its leftover Play Mode itself.

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$projectRoot = if ($ProjectRoot) { [System.IO.Path]::GetFullPath($ProjectRoot) } else { [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..')) }
# `powershell -File ... -Scenario a.cs,b.cs` passes one comma-joined string, so split it here.
$scenarioFiles = @($Scenario | ForEach-Object { $_ -split ',' } | Where-Object { $_.Trim() } | ForEach-Object {
    $candidate = if ([System.IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path $projectRoot $_ }
    [System.IO.Path]::GetFullPath($candidate)
})
$scenarioPath = $scenarioFiles[0]
$isBatch = $scenarioFiles.Count -gt 1
if ($isBatch -and -not $Network -and -not $CompileOnly) { throw 'Several scenarios are supported only with -Network.' }
if ($Session -ne 'Own' -and -not $Network) { throw '-Session needs -Network.' }
if ($isBatch -and $Session -ne 'Own') { throw 'A batch of scenarios manages its own session.' }
if ([string]::IsNullOrWhiteSpace($Label)) {
    if ($isBatch -and -not $CompileOnly) { throw 'A batch of scenarios needs -Label.' }
    $Label = if ($CompileOnly) { 'compile-check' } else { [System.IO.Path]::GetFileNameWithoutExtension($scenarioPath) }
}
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
$script:runStarted = Get-Date
$script:diagnosing = $false
$script:hung = $false   # set after the first killed CLI call: cleanup and diagnosis then use short timeouts
$markerPath = Join-Path $outputRoot '.active-run.json'

function Set-ActiveMarker {
    param([string]$Mode)
    $owner = if ($OwnerPid -gt 0) { $OwnerPid } else { $PID }
    $ownerProcess = Get-Process -Id $owner -ErrorAction SilentlyContinue
    $ownerStart = if ($ownerProcess) { $ownerProcess.StartTime.ToUniversalTime().ToString('o') } else { $null }
    $marker = [ordered]@{ owner_pid = $owner; owner_started = $ownerStart; mode = $Mode; label = $Label; started_at = (Get-Date).ToUniversalTime().ToString('o') }
    Set-Content -LiteralPath $markerPath -Value ($marker | ConvertTo-Json) -Encoding utf8
}

function Clear-ActiveMarker {
    if (Test-Path -LiteralPath $markerPath) { Remove-Item -LiteralPath $markerPath -Force -ErrorAction SilentlyContinue }
}

# A JSON date as UTC: Windows PowerShell 5.1 returns the ISO string, PowerShell 7 already a DateTime (parse invariantly).
function ConvertTo-UtcDate {
    param([object]$Value)
    if ($Value -is [datetime]) { return $Value.ToUniversalTime() }
    return [datetime]::Parse([string]$Value, [System.Globalization.CultureInfo]::InvariantCulture, [System.Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
}

# $null when no run of ours is recorded; otherwise the marker, with Alive telling whether its owner still runs.
function Get-ActiveMarker {
    if (-not (Test-Path -LiteralPath $markerPath)) { return $null }
    try { $m = (Get-Content -LiteralPath $markerPath -Raw) | ConvertFrom-Json } catch { return $null }
    # A reused pid is another process: the owner is alive only when its start time is the recorded one.
    # A marker that cannot be read counts as no marker.
    try {
        $process = Get-Process -Id ([int]$m.owner_pid) -ErrorAction SilentlyContinue
        $alive = [bool]$process
        if ($process -and $m.owner_started) {
            $recorded = ConvertTo-UtcDate $m.owner_started
            $alive = [math]::Abs(($process.StartTime.ToUniversalTime() - $recorded).TotalSeconds) -lt 2
        }
        $started = ConvertTo-UtcDate $m.started_at
    }
    catch { return $null }
    return [pscustomobject]@{ Mode = [string]$m.mode; Label = [string]$m.label; Alive = $alive; AgeHours = ((Get-Date).ToUniversalTime() - $started).TotalHours }
}

# What the caller does next with this result; $null when nothing is left to do. A batch or a `standard` run gets one
# instruction per outcome, with the cases it concerns. The rules are in the verification skill.
function Get-NextStep {
    param([string]$Status, [AllowNull()][object]$Scenario)
    $texts = @{
        failed = 'Read the failed checks and console errors. A mistake in the scenario setup, not in its expected result, may be fixed. If the case was not repeated yet, run it once more, alone. After the repeat: only if its evidence proves another mistake in the setup or measurement, fix that and run a second and last repeat. Otherwise the same check failed again = agent_failed, a different outcome = inconclusive; report all evidence paths and do not run it again.'
        inconclusive = 'Read "error" and "notes" in the result of the case. If a mistake in the scenario itself is the cause (an exception, a wrong setup) fix it and run the case once more, alone; a second and last repeat needs evidence of another such mistake. Otherwise report it as inconclusive with the reason and do not run it again.'
        setup_failed = 'The starting state was dirty, this is no verdict about the case. Report the baseline text and the evidence paths; do not run it again to diagnose it.'
        not_run = 'Report as not_run with the reason. A case skipped because it failed in an earlier profile runs in both profiles after the fix.'
        stalled = 'At most one recovery per case: do the suggested action from the message (also in diagnosis.txt). If this already was the recovery run, report the diagnosis and the evidence path. Start no Editor.'
        not_completed = 'If a scenario does not compile, fix it and run it once more. For any other reason report the case as inconclusive with this message.'
        editor_unavailable = 'Report the cases as unavailable with this message. Start no Editor.'
        project_changed = 'Mandatory stop: report the changed files. Do not revert them and do not run again.'
    }
    if ($Status -eq 'passed') { return $null }
    if ($Status -eq 'project_changed') { return $texts[$Status] }
    # Cases of a batch or profiles of a `standard` run; setup_retry was already repeated by the driver.
    $entries = @(@(Get-Prop $Scenario 'cases') + @(Get-Prop $Scenario 'profiles') | Where-Object { $_ -and $texts.ContainsKey([string](Get-Prop $_ 'status')) })
    if ($entries.Count -eq 0) {
        $setupFailed = @('host', 'client' | Where-Object { (Get-Prop (Get-Prop $Scenario $_) 'setup_failed') -eq $true }).Count -gt 0
        return $texts[$(if ($setupFailed -and $Status -eq 'inconclusive') { 'setup_failed' } else { $Status })]
    }
    $parts = foreach ($group in ($entries | Group-Object -Property status)) {
        $names = @($group.Group | ForEach-Object { @((Get-Prop $_ 'scenario'), (Get-Prop $_ 'profile') | Where-Object { $_ }) -join '@' })
        "$($group.Name) ($($names -join ', ')): $($texts[$group.Name])"
    }
    return $parts -join ' '
}

function Write-PlaytestResult {
    param([string]$Status, [int]$ExitCode, [string]$Message, [AllowNull()][object]$Scenario = $null, [AllowNull()][object]$Project = $null)

    # A stall (CLI call killed on timeout, or the run cap reached) is reported under its own status.
    if ($Status -eq 'not_completed' -and $Message -match 'STALLED:') { $Status = 'stalled' }

    $result = [ordered]@{
        schema_version = 1
        status = $Status
        exit_code = $ExitCode
        message = $Message
        next_step = Get-NextStep -Status $Status -Scenario $Scenario
        scenario_file = $scenarioPath
        expected_scene = $Scene
        label = $Label
        mode = $(if ($Network) { 'network' } else { 'single' })
        network_profile = $(if ($Network) { $NetworkProfile } else { $null })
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
# A clone is addressed by its own project path (Library/VP/<vpId>): resolving `--instance <name>` goes
# through the main Editor, which stays busy for the whole host scenario run.
function Get-TargetArguments {
    param([string]$Instance)
    $target = if ($Instance) { @('--project-path', $Instance) } else { @('--project-path', $projectRoot) }
    return $target + @('--caller', 'plugin', '--skill', 'unity-agent-playtest', '--format', 'json', '--no-banner', '--no-pager')
}

# Runs the Unity CLI as a child process with a timeout; a call past it is killed with its process tree (exit code 124).
# The command line is built here, so on Windows PowerShell 5.1 (which does not escape embedded quotes) the callers'
# pre-escaped quotes (\") pass through unchanged, and on PowerShell 7 they are escaped here.
function Invoke-CliProcess {
    param([string[]]$Arguments, [string]$OutPath, [string]$ErrPath, [int]$TimeoutSeconds)
    $line = (@($Arguments) | ForEach-Object {
        $a = [string]$_
        if ($PSVersionTable.PSVersion.Major -ge 7) { $a = $a -replace '"', '\"' }
        if ($a -eq '' -or $a -match '\s') { '"' + $a + '"' } else { $a }
    }) -join ' '
    $p = Start-Process -FilePath $script:cli -ArgumentList $line -NoNewWindow -PassThru -RedirectStandardOutput $OutPath -RedirectStandardError $ErrPath
    $null = $p.Handle   # keeps the exit code readable after WaitForExit(ms)
    if (-not $p.WaitForExit($TimeoutSeconds * 1000)) {
        & taskkill.exe /PID $p.Id /T /F 2>$null | Out-Null
        return [pscustomobject]@{ ExitCode = 124; TimedOut = $true }
    }
    $p.WaitForExit()
    return [pscustomobject]@{ ExitCode = [int]$p.ExitCode; TimedOut = $false }
}

function Invoke-Pipeline {
    param([string]$Name, [string[]]$Arguments, [string]$Instance, [int]$CliTimeout = 0)
    $seq = '{0:D2}' -f ($script:commandRecords.Count + 1)
    $slug = $(if ($Instance) { 'clone-' } else { '' }) + ($Name -replace '[^A-Za-z0-9]+', '_')
    $out = Join-Path $logDirectory "$seq-$slug.json"
    $err = Join-Path $logDirectory "$seq-$slug.stderr.log"
    $all = @('command') + @($Name -split ' ') + $Arguments + (Get-TargetArguments $Instance)
    # The CLI's own --timeout (seconds) plus 120 s; a call without one gets 600 s unless the caller says otherwise.
    $cliSeconds = if ($CliTimeout -gt 0) { $CliTimeout } else { 600 }
    $timeoutAt = [array]::IndexOf(@($all), '--timeout')
    if ($CliTimeout -le 0 -and $timeoutAt -ge 0 -and $timeoutAt + 1 -lt $all.Count) {
        $declared = 0
        if ([int]::TryParse([string]$all[$timeoutAt + 1], [ref]$declared)) { $cliSeconds = $declared + 120 }
    }
    # After a CLI call was killed the Editor is probably hung: later calls (diagnosis, cleanup) must not wait for long.
    if ($script:hung -and $cliSeconds -gt 45) { $cliSeconds = 45 }
    $proc = Invoke-CliProcess -Arguments $all -OutPath $out -ErrPath $err -TimeoutSeconds $cliSeconds
    $code = $proc.ExitCode
    $stdout = if (Test-Path -LiteralPath $out) { @(Get-Content -LiteralPath $out -Encoding UTF8) } else { @() }
    if ($proc.TimedOut) {
        $script:hung = $true
        Add-Content -LiteralPath $err -Value "STALLED: CLI command '$Name' exceeded $cliSeconds s (timed out) and was killed."
        # The first killed call gets its diagnosis at once (its own calls are bounded by the hung flag).
        if (-not $script:diagnosing -and -not (Test-Path -LiteralPath (Join-Path $runDirectory 'diagnosis.txt'))) {
            Add-Content -LiteralPath $err -Value "Diagnosis: $(Get-StallDiagnosis)"
        }
    }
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
    $script:commandRecords.Add([pscustomobject][ordered]@{ command = $(if ($Instance) { "$Name (clone $Instance)" } else { $Name }); exit_code = $code; stdout = $out })
    $errorCode = $null
    if ($code -ne 0) { $errorCode = if ($stderrText -match '(?i)timed? ?out') { 'EDITOR_TIMEOUT' } else { 'COMMAND_FAILED' } }
    return [pscustomobject]@{ ExitCode = $code; Payload = $payload; ErrorCode = $errorCode; Error = $stderrText.Trim(); Raw = (@($stdout) -join "`n") }
}

# Instances from 'editor.playmode list_instances' (one JSON object per line or an array).
function Get-Instances {
    $list = Invoke-Pipeline -Name 'editor.playmode list_instances' -Arguments @() -CliTimeout 60
    if ($list.ExitCode -ne 0) { return @() }
    try { return @($list.Raw | ConvertFrom-Json) } catch { }
    return @($list.Raw -split "`n" | Where-Object { $_.Trim() } | ForEach-Object { try { $_ | ConvertFrom-Json } catch { } })
}

function Get-ClonePlayMode {
    param([string]$Instance)
    $s = Invoke-Pipeline -Name 'editor status' -Arguments @() -Instance $Instance -CliTimeout 60
    if ($s.ExitCode -ne 0) { return $null }
    return [string](Get-Prop $s.Payload 'playMode')
}

# Polls the Pipeline command 'editor status' until the Editor is reachable and neither compiling nor
# reloading (the playtest records each poll; `unity status --until-ready` leaves no evidence).
function Wait-EditorReady {
    param([int]$Seconds = 180)
    if ($script:hung -and $Seconds -gt 30) { $Seconds = 30 }
    $seq = '{0:D2}' -f ($script:commandRecords.Count + 1)
    $out = Join-Path $logDirectory "$seq-wait-ready.txt"
    $log = New-Object System.Collections.Generic.List[string]
    $deadline = (Get-Date).AddSeconds($Seconds)
    $ready = $false
    do {
        $pollOut = Join-Path $logDirectory 'wait-ready-poll.json'
        $pollErr = Join-Path $logDirectory 'wait-ready-poll.err'
        $poll = Invoke-CliProcess -Arguments @('command', 'editor', 'status', '--project-path', $projectRoot, '--caller', 'plugin', '--skill', 'unity-agent-playtest', '--format', 'json', '--no-banner', '--no-pager') -OutPath $pollOut -ErrPath $pollErr -TimeoutSeconds 60
        $ok = $poll.ExitCode -eq 0
        $text = if (Test-Path -LiteralPath $pollOut) { Get-Content -LiteralPath $pollOut -Encoding UTF8 } else { @() }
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
    $s = Invoke-Pipeline -Name 'editor status' -Arguments @() -CliTimeout 60
    if ($s.ExitCode -ne 0) { return $null }
    return [pscustomobject]@{ Status = [string](Get-Prop $s.Payload 'status'); PlayMode = [string](Get-Prop $s.Payload 'playMode') }
}

# The game initializes from the first enabled build scene; playing another scene leaves services (input among
# them) uninitialized. Returns a message when the active Editor scene is a different one, else $null.
function Get-StartSceneProblem {
    $settings = Join-Path $projectRoot 'ProjectSettings\EditorBuildSettings.asset'
    if (-not (Test-Path -LiteralPath $settings)) { return $null }
    $match = [regex]::Match((Get-Content -LiteralPath $settings -Raw), '(?m)^\s*- enabled: 1\s*\r?\n\s*path: (.+?)\s*$')
    if (-not $match.Success) { return $null }
    $startScene = $match.Groups[1].Value
    $list = Invoke-Pipeline -Name 'scene list_open' -Arguments @()
    if ($list.ExitCode -ne 0) { return $null }
    $scenes = $null
    try { $scenes = @($list.Raw | ConvertFrom-Json) }
    catch { $scenes = @($list.Raw -split "`n" | Where-Object { $_.Trim() } | ForEach-Object { try { $_ | ConvertFrom-Json } catch { } }) }
    $active = @($scenes | Where-Object { (Get-Prop $_ 'isActive') -eq $true }) | Select-Object -First 1
    if (-not $active -or [string](Get-Prop $active 'path') -eq $startScene) { return $null }
    return "The active Editor scene is '$(Get-Prop $active 'path')', but the game starts from '$startScene'. Open that scene in the Editor and run again. Nothing ran."
}

# Git status of the project folders. A tracked file that the Editor rewrote with other line endings only has no
# content change: it is listed separately and does not count as a project change.
function Get-ProjectSnapshot {
    $ErrorActionPreference = 'Continue' # git warnings on stderr are not failures
    $git = @('-c', "safe.directory=$($projectRoot -replace '\\','/')", '-c', 'core.quotepath=off', '-c', 'core.safecrlf=false', '-C', $projectRoot, '--literal-pathspecs')
    # git prints file names in UTF-8; the console code page would garble other letters than Latin ones
    $encoding = [Console]::OutputEncoding
    try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false } catch { }
    $lines = @()
    $lineEndingOnly = @()
    foreach ($line in @(& git @git status --porcelain --untracked-files=all --ignored -- Assets ProjectSettings Packages 2>$null)) {
        if ($line -match '^ M "?(.+?)"?$') {
            $path = $Matches[1]
            & git @git diff --quiet --ignore-cr-at-eol -- $path 2>$null | Out-Null
            # a name git does not find also gives exit code 0, so the file must exist
            if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath (Join-Path $projectRoot $path))) { $lineEndingOnly += $path; continue }
        }
        $lines += $line
    }
    try { [Console]::OutputEncoding = $encoding } catch { }
    return [pscustomobject]@{ Lines = $lines; LineEndingOnly = $lineEndingOnly }
}

# Compares two snapshots; 'changed_files' has the status lines that appeared, disappeared or changed.
function Get-ProjectCheck {
    param([object]$Before, [object]$After)

    $strayAssets = Test-Path -LiteralPath (Join-Path $projectRoot 'Assets\.ai')
    $changed = @(@($After.Lines | Where-Object { $_ -cnotin $Before.Lines }) + @($Before.Lines | Where-Object { $_ -cnotin $After.Lines } | ForEach-Object { "no longer: $_" }))
    return [ordered]@{
        unchanged = ($changed.Count -eq 0 -and -not $strayAssets)
        changed_files = $changed
        line_ending_only = @($After.LineEndingOnly)
        before = ($Before.Lines -join "`n")
        after = ($After.Lines -join "`n")
        stray_assets_ai = $strayAssets
    }
}

function Get-ProjectChangeText {
    param([object]$Check, [string]$During)

    $files = @($Check.changed_files)
    if ($Check.stray_assets_ai) { $files += 'Assets/.ai' }
    $more = if ($files.Count -gt 10) { " and $($files.Count - 10) more (project_check.changed_files)" } else { '' }
    return "The project changed during the $During`: $((@($files | Select-Object -First 10) | ForEach-Object { $_.Trim() }) -join '; ')$more. Review before continuing."
}

# Stops Play Mode and confirms through 'editor status' that the Editor is back in Edit mode;
# $script:playModeStopped stays $false when the stop is not confirmed.
function Stop-PlayModeSafely {
    if (-not $script:enteredPlayMode) { return }
    $stop = Invoke-Pipeline -Name 'editor.playmode stop' -Arguments @() -CliTimeout 180
    $ready = Wait-EditorReady
    $deadline = (Get-Date).AddSeconds(30)
    $state = $null
    do {
        $state = Get-PlayMode
        if ($state -and $state.PlayMode -eq 'stopped') { break }
        Start-Sleep -Seconds 2
    } while ((Get-Date) -lt $deadline)
    $script:playModeStopped = [bool]($state -and $state.PlayMode -eq 'stopped')
    if ($script:playModeStopped) { Clear-ActiveMarker }
    if (-not $script:playModeStopped) {
        $script:stopProblem = "stop exit code $($stop.ExitCode), editor ready $ready, play mode '$(if ($state) { $state.PlayMode } else { 'unreachable' })'"
    }
    $script:enteredPlayMode = $false
}

# Collects what is needed to tell why a run is stuck, writes diagnosis.txt and returns it as one line.
function Get-StallDiagnosis {
    if ($script:diagnosing) { return '' }
    $script:diagnosing = $true
    try {
        $lines = @()
        $recent = @($script:commandRecords | Select-Object -Last 3 | ForEach-Object { "$($_.command)=$($_.exit_code)" })
        $lines += "last commands: $($recent -join '; ')"
        $status = Invoke-Pipeline -Name 'editor status' -Arguments @() -CliTimeout 30
        $action = $null
        if ($status.ExitCode -ne 0 -or $null -eq $status.Payload) {
            $lines += 'editor: unreachable (hung, closed or blocked)'
            $action = 'The Editor does not answer. Do not start another Editor or run; report it to the developer.'
        }
        else {
            $lines += "editor: status=$(Get-Prop $status.Payload 'status') compiling=$(Get-Prop $status.Payload 'compiling') reload=$(Get-Prop $status.Payload 'domainReloadInProgress') playMode=$(Get-Prop $status.Payload 'playMode')"
            if ((Get-Prop $status.Payload 'status') -eq 'blocked_by_dialog') { $action = 'A modal dialog blocks the Editor; the developer must close it.' }
            elseif ((Get-Prop $status.Payload 'compiling') -eq $true -or (Get-Prop $status.Payload 'domainReloadInProgress') -eq $true) { $action = 'The Editor is compiling or reloading. Wait until it is ready, then run once more.' }
            else { $action = 'The Editor answers and is idle. The scenario or the session did not progress: read the signals below; run the case once more in a fresh session, and report it if it stalls again.' }
        }
        # The clone is addressed through the main Editor's instance list: with an unreachable Editor there is nothing to ask.
        if ($status.ExitCode -eq 0 -and $null -ne $status.Payload) {
            foreach ($instance in (Get-Instances | Where-Object { (Get-Prop $_ 'role') -eq 'clone' })) {
                $mode = Get-ClonePlayMode ([string](Get-Prop $instance 'projectPath'))
                $lines += "clone: playMode=$mode"
                if (-not $mode) { $action = 'The virtual player does not answer: close the session (-Network -Session Close -Scenario <the same file>), then run the case once more; report it if it stalls again.' }
            }
        }
        $sync = Join-Path $runDirectory 'sync'
        if (Test-Path -LiteralPath $sync) { $lines += "signals: $((Get-ChildItem -LiteralPath $sync -File | ForEach-Object { $_.Name }) -join ', ')" }
        foreach ($role in @('host', 'client')) { $lines += "$role result file: $(Test-Path -LiteralPath (Join-Path $runDirectory "$role\scenario-result.json"))" }
        $lines += "suggested action: $action"
        Set-Content -LiteralPath (Join-Path $runDirectory 'diagnosis.txt') -Value ($lines -join "`n") -Encoding utf8
        return ($lines -join ' | ')
    }
    catch { return "diagnosis failed: $($_.Exception.Message)" }
    finally { $script:diagnosing = $false }
}

# Wait loops call this; past -MaxRunMinutes the run throws and the normal cleanup (stop Play Mode) runs.
function Assert-RunBudget {
    if (((Get-Date) - $script:runStarted).TotalMinutes -le $MaxRunMinutes) { return }
    throw "STALLED: the run exceeded $MaxRunMinutes min. $(Get-StallDiagnosis)"
}

$script:cli = Resolve-UnityCli
if (-not $script:cli) { Write-PlaytestResult -Status 'editor_unavailable' -ExitCode 4 -Message 'Unity CLI was not found.' }
foreach ($file in $scenarioFiles) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "Scenario file not found: $file" }
    if ($file.StartsWith((Join-Path $projectRoot 'Assets'), [StringComparison]::OrdinalIgnoreCase)) {
        Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message 'Scenario files must live outside Assets/.'
    }
}

# Harness + scenario -> one in-memory compilation unit (outside Assets/, no domain reload), compiled
# without running it.
function Invoke-ScenarioCompile {
    param([string]$File, [string]$CombinedPath)
    $harness = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'PlaytestHarness.cs') -Raw
    $scenarioText = Get-Content -LiteralPath $File -Raw
    # The feature's optional baseline (class PlaytestBaseline) sits next to its scenarios and joins every compilation.
    $baselineFile = Join-Path (Split-Path -Parent $File) '_baseline.cs'
    $baselineText = ''
    if ((Test-Path -LiteralPath $baselineFile -PathType Leaf) -and ([System.IO.Path]::GetFileName($File) -ne '_baseline.cs')) {
        $baselineText = Get-Content -LiteralPath $baselineFile -Raw
    }
    $usingPattern = '(?m)^\s*using\s+[A-Za-z0-9_.=\s]+;\s*$'
    $usings = @([regex]::Matches($harness + "`n" + $scenarioText + "`n" + $baselineText, $usingPattern) | ForEach-Object { $_.Value.Trim() }) | Sort-Object -Unique
    $body = ([regex]::Replace($harness, $usingPattern, '')) + "`n" + ([regex]::Replace($scenarioText, $usingPattern, '')) + "`n" + ([regex]::Replace($baselineText, $usingPattern, ''))
    Set-Content -LiteralPath $CombinedPath -Value (($usings -join "`n") + "`n" + $body) -Encoding utf8

    # 'script run' --timeout (seconds) bounds the whole command, default 60. The first in-memory compile
    # after an Editor start can be slow, so give it room and retry a timeout once; a timeout is not a
    # compile error.
    $compileArgs = @('--file', $CombinedPath, '--dry-run', 'true', '--timeout', '150')
    $compile = Invoke-Pipeline -Name 'script run' -Arguments $compileArgs
    if ($compile.ExitCode -ne 0 -and $compile.ErrorCode -eq 'EDITOR_TIMEOUT') {
        $compile = Invoke-Pipeline -Name 'script run' -Arguments $compileArgs
    }
    return $compile
}

if ($CompileOnly) {
    if ($null -eq (Get-PlayMode)) { Write-PlaytestResult -Status 'editor_unavailable' -ExitCode 4 -Message 'No connected Unity Editor for this project (Pipeline unreachable). Do not start a fallback Editor.' }
    $cases = @()
    for ($index = 0; $index -lt $scenarioFiles.Count; $index++) {
        $file = $scenarioFiles[$index]
        $compile = Invoke-ScenarioCompile -File $file -CombinedPath (Join-Path $runDirectory "compile-$($index + 1).cs")
        # Only compiler diagnostics mean the scenario is wrong.
        if ($compile.ExitCode -ne 0 -and $compile.ErrorCode -eq 'EDITOR_TIMEOUT') {
            Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message 'The Editor did not finish the scenario compile check in time (twice); it may be busy. Nothing ran.'
        }
        if ($compile.ExitCode -ne 0 -and -not (Get-Prop $compile.Payload 'diagnostics')) {
            Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "The compile check failed without compiler diagnostics: $($compile.Error) Nothing ran."
        }
        $cases += [pscustomobject][ordered]@{ scenario = [System.IO.Path]::GetFileNameWithoutExtension($file); compiles = ($compile.ExitCode -eq 0)
            error = $(if ($compile.ExitCode -ne 0) { $compile.Error } else { $null }); diagnostics = $(if ($compile.ExitCode -ne 0) { Get-Prop $compile.Payload 'diagnostics' } else { $null }) }
    }
    $broken = @($cases | Where-Object { -not $_.compiles } | ForEach-Object { $_.scenario })
    if ($broken.Count -gt 0) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "Does not compile: $($broken -join ', '). Nothing ran." -Scenario ([pscustomobject]@{ cases = $cases }) }
    Write-PlaytestResult -Status 'passed' -ExitCode 0 -Message "$($cases.Count) scenario(s) compile. Nothing ran; this is not a playtest result." -Scenario ([pscustomobject]@{ cases = $cases })
}

# Batch: per profile one MPPM start for all scenarios (child runs of this script: Open, one Attached per scenario, Close).
if ($isBatch) {
    $exe = (Get-Process -Id $PID).Path
    $severity = @{ 7 = 6; 4 = 5; 6 = 4; 1 = 3; 5 = 2; 0 = 1 }
    $worst = 0
    $profileList = @(if ($NetworkProfile -eq 'standard') { 'ideal'; 'poor' } else { $NetworkProfile })
    $cases = @()
    $restarts = 0
    # Scenarios of a profile that a stop left unstarted are listed, never silently dropped.
    function Add-NotRunCases {
        param([int]$FromIndex, [string]$ProfileName, [string]$Reason)
        for ($rest = $FromIndex; $rest -lt $profileFiles.Count; $rest++) {
            $script:cases += [pscustomobject][ordered]@{ scenario = [System.IO.Path]::GetFileNameWithoutExtension($profileFiles[$rest]); profile = $ProfileName; status = 'not_run'; exit_code = 5
                message = $Reason; evidence_directory = $null }
        }
    }
    function Invoke-Child {
        param([string]$File, [string]$ChildLabel, [string]$Profile, [string]$SessionMode)
        $childArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath, '-Network', '-NetworkProfile', $Profile,
            '-Session', $SessionMode, '-Scenario', $File, '-Scene', $Scene, '-Label', $ChildLabel, '-OutputDirectory', $outputRoot,
            '-TimeoutSeconds', [string]$TimeoutSeconds, '-MppmScenario', $MppmScenario, '-ProjectRoot', $projectRoot, '-OwnerPid', [string]$PID, '-MaxRunMinutes', [string]$MaxRunMinutes)
        if ($UnityCliPath) { $childArgs += @('-UnityCliPath', $UnityCliPath) }
        $text = & $exe @childArgs | Out-String
        $code = $LASTEXITCODE
        $child = $null
        try { $child = $text | ConvertFrom-Json } catch { }
        return [pscustomobject]@{ Code = $code; Child = $child; Text = $text }
    }
    # Session steps exit before their own comparison, so the batch compares the project around all of them.
    $batchBefore = Get-ProjectSnapshot
    $setupStop = $false
    $lastProfileIndex = -1
    foreach ($profileName in $profileList) {
        $lastProfileIndex++
        # A scenario that already failed in an earlier profile has its verdict and runs again after the fix anyway.
        $failedNames = @($cases | Where-Object { $_.status -eq 'failed' -or ($_.status -eq 'not_completed' -and $_.message -match 'does not compile') } | ForEach-Object { $_.scenario })
        $profileFiles = @($scenarioFiles | Where-Object { $failedNames -notcontains [System.IO.Path]::GetFileNameWithoutExtension($_) })
        foreach ($name in @($failedNames | Select-Object -Unique)) {
            $cases += [pscustomobject][ordered]@{ scenario = $name; profile = $profileName; status = 'not_run'; exit_code = 5
                message = "not run: $name already failed in an earlier profile"; evidence_directory = $null }
        }
        if ($profileFiles.Count -eq 0) { continue }
        $batchStarted = Get-Date
        $open = Invoke-Child -File $profileFiles[0] -ChildLabel "$Label/_session/$profileName" -Profile $profileName -SessionMode 'Open'
        if ($open.Code -ne 0) {
            $cases += [pscustomobject][ordered]@{ scenario = '(session)'; profile = $profileName; status = $(if ($open.Child) { $open.Child.status } else { 'not_completed' }); exit_code = $open.Code
                message = $(if ($open.Child) { $open.Child.message } else { "no result: $($open.Text.Trim())" }); evidence_directory = $(if ($open.Child) { $open.Child.evidence_directory } else { $null }) }
            if ($severity[$open.Code] -gt $severity[$worst]) { $worst = $open.Code }
            # Nothing of ours is open (Open stops its own partial start): never stop someone else's Play Mode.
            break
        }
        $sessionOpen = $true
        $fresh = $true
        $budgetEnds = $batchStarted.AddMinutes($MaxBatchMinutes)
        for ($index = 0; $index -lt $profileFiles.Count; $index++) {
            $file = $profileFiles[$index]
            $caseName = [System.IO.Path]::GetFileNameWithoutExtension($file)
            if ((Get-Date) -gt $budgetEnds) {
                # The time budget is per profile: the next profile starts with a fresh timer.
                Add-NotRunCases -FromIndex $index -ProfileName $profileName -Reason "batch budget of $MaxBatchMinutes min exhausted for this profile"
                if ($severity[5] -gt $severity[$worst]) { $worst = 5 }
                break
            }
            $run = Invoke-Child -File $file -ChildLabel "$Label/$caseName/$profileName" -Profile $profileName -SessionMode 'Attached'
            $roles = Get-Prop $run.Child 'scenario'
            $hostRole = Get-Prop $roles 'host'
            $clientRole = Get-Prop $roles 'client'
            $setupFailed = ((Get-Prop $hostRole 'setup_failed') -eq $true) -or ((Get-Prop $clientRole 'setup_failed') -eq $true)
            $entry = [pscustomobject][ordered]@{ scenario = $caseName; profile = $profileName; status = $(if ($run.Child) { $run.Child.status } else { 'not_completed' }); exit_code = $run.Code
                message = $(if ($run.Child) { $run.Child.message } else { "no result: $($run.Text.Trim())" }); evidence_directory = $(if ($run.Child) { $run.Child.evidence_directory } else { $null }) }
            # A stalled step needs its diagnosis first: the remaining scenarios would stall the same way.
            if ($entry.status -eq 'stalled') {
                $cases += $entry
                if ($severity[$run.Code] -gt $severity[$worst]) { $worst = $run.Code }
                Add-NotRunCases -FromIndex ($index + 1) -ProfileName $profileName -Reason "$caseName stalled; batch stopped"
                $setupStop = $true
                break
            }
            # A changed project or a missing Editor makes the remaining scenarios meaningless.
            if ($run.Code -eq 7 -or $run.Code -eq 4) {
                $cases += $entry
                if ($severity[$run.Code] -gt $severity[$worst]) { $worst = $run.Code }
                Add-NotRunCases -FromIndex ($index + 1) -ProfileName $profileName -Reason "$caseName ended with exit code $($run.Code); batch stopped"
                break
            }
            $needRestart = $false
            if ($setupFailed) {
                if ($fresh) {
                    # The start-up baseline is dirty even in a new session: the cause is not state left by an earlier scenario.
                    $entry.status = 'setup_failed'
                    $cases += $entry
                    if ($severity[$run.Code] -gt $severity[$worst]) { $worst = $run.Code }
                    Add-NotRunCases -FromIndex ($index + 1) -ProfileName $profileName -Reason "setup_failed in a fresh session ($caseName); batch stopped"
                    $setupStop = $true
                    break
                }
                # Probably state left by the previous scenario: this attempt is not a verdict. Fresh session, same case once;
                # a second setup_failed then takes the fresh-session branch above, so the retry cannot repeat.
                $entry.status = 'setup_retry'
                $cases += $entry
                $needRestart = $true
                $index--
            }
            if (-not $needRestart) {
                $cases += $entry
                if ($severity[$run.Code] -gt $severity[$worst]) { $worst = $run.Code }
                $fresh = $false
                if ($index -ge $profileFiles.Count - 1) { break }
                # A scenario that did not compile never touched the session.
                if ($run.Child -and $run.Child.message -match 'does not compile|compile check in time') { continue }
                # A scenario that left or broke the session (a peer is gone, or no role result) or left the shared game
                # state dirty (feature baseline) gets a fresh session for the next one.
                $intact = ((Get-Prop $hostRole 'session_intact') -eq $true) -and ((Get-Prop $clientRole 'session_intact') -eq $true)
                $clean = ((Get-Prop $hostRole 'state_clean') -ne $false) -and ((Get-Prop $clientRole 'state_clean') -ne $false)
                if ($intact -and $clean) { continue }
                $needRestart = $true
            }
            $restarts++
            $reset = Invoke-Child -File $file -ChildLabel "$Label/_session/$profileName-restart$restarts-close" -Profile $profileName -SessionMode 'Close'
            if ($reset.Code -eq 0) { $sessionOpen = $false; $reset = Invoke-Child -File $file -ChildLabel "$Label/_session/$profileName-restart$restarts" -Profile $profileName -SessionMode 'Open' }
            if ($reset.Code -eq 0) { $sessionOpen = $true; $fresh = $true }
            if ($reset.Code -ne 0) {
                $cases += [pscustomobject][ordered]@{ scenario = '(session restart)'; profile = $profileName; status = $(if ($reset.Child) { $reset.Child.status } else { 'not_completed' }); exit_code = $reset.Code
                    message = $(if ($reset.Child) { $reset.Child.message } else { "no result: $($reset.Text.Trim())" }); evidence_directory = $(if ($reset.Child) { $reset.Child.evidence_directory } else { $null }) }
                if ($severity[$reset.Code] -gt $severity[$worst]) { $worst = $reset.Code }
                break
            }
        }
        if (-not $sessionOpen) { break }
        $close = Invoke-Child -File $profileFiles[0] -ChildLabel "$Label/_session/$profileName-close" -Profile $profileName -SessionMode 'Close'
        if ($close.Code -ne 0) {
            $cases += [pscustomobject][ordered]@{ scenario = '(session close)'; profile = $profileName; status = $(if ($close.Child) { $close.Child.status } else { 'not_completed' }); exit_code = $close.Code
                message = $(if ($close.Child) { $close.Child.message } else { "no result: $($close.Text.Trim())" }); evidence_directory = $(if ($close.Child) { $close.Child.evidence_directory } else { $null }) }
            if ($severity[$close.Code] -gt $severity[$worst]) { $worst = $close.Code }
            break
        }
        if ($worst -eq 7 -or $worst -eq 4 -or $setupStop) { break }
    }
    # Profiles a stop kept from starting (standard = ideal, then poor) are listed as not_run.
    for ($skipped = $lastProfileIndex + 1; $skipped -lt $profileList.Count; $skipped++) {
        $cases += [pscustomobject][ordered]@{ scenario = '(all)'; profile = $profileList[$skipped]; status = 'not_run'; exit_code = 5
            message = "profile not started: the batch stopped in $($profileList[$lastProfileIndex])"; evidence_directory = $null }
        if ($severity[5] -gt $severity[$worst]) { $worst = 5 }
    }
    $names = @{ 0 = 'passed'; 1 = 'failed'; 4 = 'editor_unavailable'; 5 = 'inconclusive'; 6 = 'not_completed'; 7 = 'project_changed' }
    $summary = ($cases | ForEach-Object { "$($_.scenario)@$($_.profile)=$($_.status)" }) -join ', '
    $batchAfter = Get-ProjectSnapshot
    $projectCheck = Get-ProjectCheck -Before $batchBefore -After $batchAfter
    if (-not $projectCheck.unchanged) { $worst = 7 }
    # A stall inside the batch is reported as stalled at the top level, with that case's diagnosis in the message.
    $stalledCase = @($cases | Where-Object { $_.status -eq 'stalled' }) | Select-Object -First 1
    $batchStatus = if ($stalledCase -and $worst -eq 6) { 'stalled' } else { $names[$worst] }
    $stalledText = if ($stalledCase) { " Stalled: $($stalledCase.scenario)@$($stalledCase.profile): $($stalledCase.message)" } else { '' }
    Write-PlaytestResult -Status $batchStatus -ExitCode $worst -Message "Batch of $($scenarioFiles.Count) scenarios, $restarts session restart(s): $summary.$stalledText$(if (-not $projectCheck.unchanged) { " $(Get-ProjectChangeText -Check $projectCheck -During 'batch')" })" -Scenario ([pscustomobject]@{ cases = $cases }) -Project $projectCheck
}

# -NetworkProfile standard: one child run per standard profile (each its own MPPM start), one combined verdict.
if ($Network -and $NetworkProfile -eq 'standard') {
    $exe = (Get-Process -Id $PID).Path
    $severity = @{ 7 = 6; 4 = 5; 6 = 4; 1 = 3; 5 = 2; 0 = 1 }
    $worst = 0
    $profiles = @()
    foreach ($profileName in @('ideal', 'poor')) {
        $childArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath, '-Network', '-NetworkProfile', $profileName,
            '-Scenario', $scenarioPath, '-Scene', $Scene, '-Label', "$Label/$profileName", '-OutputDirectory', $outputRoot,
            '-TimeoutSeconds', [string]$TimeoutSeconds, '-MppmScenario', $MppmScenario, '-ProjectRoot', $projectRoot, '-MaxRunMinutes', [string]$MaxRunMinutes)
        if ($UnityCliPath) { $childArgs += @('-UnityCliPath', $UnityCliPath) }
        $text = & $exe @childArgs | Out-String
        $code = $LASTEXITCODE
        $child = $null
        try { $child = $text | ConvertFrom-Json } catch { }
        $roles = Get-Prop $child 'scenario'
        $setupFailed = @('host', 'client' | Where-Object { (Get-Prop (Get-Prop $roles $_) 'setup_failed') -eq $true }).Count -gt 0
        $profiles += [pscustomobject][ordered]@{
            profile = $profileName; status = $(if (-not $child) { 'not_completed' } elseif ($setupFailed -and $code -eq 5) { 'setup_failed' } else { $child.status }); exit_code = $code
            message = $(if ($child) { $child.message } else { "no result: $($text.Trim())" })
            evidence_directory = $(if ($child) { $child.evidence_directory } else { $null })
        }
        if ($severity[$code] -gt $severity[$worst]) { $worst = $code }
        # A changed project or a missing Editor makes the remaining profiles meaningless.
        if ($code -eq 7 -or $code -eq 4) { break }
        # A failed scenario has its verdict and runs again after the fix anyway.
        if ($profileName -eq 'ideal' -and ($code -eq 1 -or ($child -and $child.message -match 'does not compile'))) {
            $profiles += [pscustomobject][ordered]@{ profile = 'poor'; status = 'not_run'; exit_code = 5; message = 'not run: the scenario already failed in ideal'; evidence_directory = $null }
            break
        }
    }
    $names = @{ 0 = 'passed'; 1 = 'failed'; 4 = 'editor_unavailable'; 5 = 'inconclusive'; 6 = 'not_completed'; 7 = 'project_changed' }
    $summary = ($profiles | ForEach-Object { "$($_.profile)=$($_.status)" }) -join ', '
    $stalledProfile = @($profiles | Where-Object { $_.status -eq 'stalled' }) | Select-Object -First 1
    $resultStatus = if ($stalledProfile -and $worst -eq 6) { 'stalled' } else { $names[$worst] }
    $stalledText = if ($stalledProfile) { " Stalled in $($stalledProfile.profile): $($stalledProfile.message)" } else { '' }
    Write-PlaytestResult -Status $resultStatus -ExitCode $worst -Message "Standard network profiles: $summary.$stalledText" -Scenario ([pscustomobject]@{ profiles = $profiles })
}

$state = Get-PlayMode
if ($null -eq $state) { Write-PlaytestResult -Status 'editor_unavailable' -ExitCode 4 -Message 'No connected Unity Editor for this project (Pipeline unreachable). Do not start a fallback Editor.' }
if ($state.Status -eq 'blocked_by_dialog') { Write-PlaytestResult -Status 'editor_unavailable' -ExitCode 4 -Message 'The Editor is blocked by a modal dialog; ask the developer to close it.' }
# The Editor is in Edit mode: a marker still on disk belongs to a run that already ended.
if ($Session -in @('Own', 'Open') -and $state.PlayMode -eq 'stopped') { Clear-ActiveMarker }
# Play Mode left by a run of ours whose owner process is gone (an aborted playtester): stop it here instead of asking
# the developer. A live owner or a Play Mode with no marker (the developer's own) is never touched.
if ($Session -in @('Own', 'Open') -and $state.PlayMode -ne 'stopped') {
    $stale = Get-ActiveMarker
    # Only a recent marker counts: a Play Mode that began long after an interrupted run belongs to the developer.
    if ($stale -and -not $stale.Alive -and $stale.AgeHours -lt 3) {
        if ($stale.Mode -eq 'network') { [void](Invoke-Pipeline -Name 'editor.playmode stop_scenario' -Arguments @()) }
        else { [void](Invoke-Pipeline -Name 'editor.playmode stop' -Arguments @()) }
        [void](Wait-EditorReady)
        $until = (Get-Date).AddSeconds(60)
        do { $state = Get-PlayMode; if ($state -and $state.PlayMode -eq 'stopped') { break }; Start-Sleep -Seconds 2 } while ((Get-Date) -lt $until)
        if ($state -and $state.PlayMode -eq 'stopped') { Clear-ActiveMarker }
    }
}
# Attached and Close work on a session an earlier Open step left in play mode.
if ($Session -in @('Own', 'Open') -and $state.PlayMode -ne 'stopped') { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "The Editor is already in play mode '$($state.PlayMode)'; the developer may be using it." }
if ($Session -in @('Own', 'Open')) {
    $sceneProblem = Get-StartSceneProblem
    if ($sceneProblem) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message $sceneProblem }
}

$before = Get-ProjectSnapshot

# Open and Close only control the session; they do not depend on any scenario compiling.
if ($Session -in @('Own', 'Attached')) {
    $combinedPath = Join-Path $runDirectory 'playtest-run.cs'
    $compile = Invoke-ScenarioCompile -File $scenarioPath -CombinedPath $combinedPath
    if ($compile.ExitCode -ne 0) {
        if ($compile.ErrorCode -eq 'EDITOR_TIMEOUT') {
            Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message 'The Editor did not finish the scenario compile check in time (twice); it may be busy. Nothing ran.'
        }
        Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "Scenario does not compile: $($compile.Error)" -Scenario (Get-Prop $compile.Payload 'diagnostics')
    }
}

if ($Network) {
    # MPPM scenario: the commands exist only with com.unity.multiplayer.playmode (after an Editor restart).
    $status = Invoke-Pipeline -Name 'editor.playmode get_scenario_status' -Arguments @()
    if ($status.ExitCode -ne 0) {
        Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "MPPM scenario commands are unavailable ($($status.Error)); com.unity.multiplayer.playmode must be installed and the Editor restarted once after the install."
    }
    if ([string](Get-Prop (Get-Prop $status.Payload 'active') 'path') -ne $MppmScenario) {
        $activate = Invoke-Pipeline -Name 'editor.playmode set_active_scenario' -Arguments @('--path', $MppmScenario)
        if ($activate.ExitCode -ne 0) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "Could not activate the MPPM scenario $($MppmScenario): $($activate.Error)" }
        $status = Invoke-Pipeline -Name 'editor.playmode get_scenario_status' -Arguments @()
    }
    $clonePlayers = @(Get-Prop $status.Payload 'players' | Where-Object { (Get-Prop $_ 'type') -eq 'clone' })
    if ($clonePlayers.Count -lt 1) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "The MPPM scenario $MppmScenario declares no virtual player (clone)." }

    if ($Session -eq 'Close') {
        $stop = Invoke-Pipeline -Name 'editor.playmode stop_scenario' -Arguments @() -CliTimeout 180
        $ready = Wait-EditorReady
        $deadline = (Get-Date).AddSeconds(60)
        do {
            $state = Get-PlayMode
            $hostStopped = [bool]($state -and $state.PlayMode -eq 'stopped')
            $cloneStopped = $true
            foreach ($instance in (Get-Instances | Where-Object { (Get-Prop $_ 'role') -eq 'clone' })) {
                $mode = Get-ClonePlayMode ([string](Get-Prop $instance 'projectPath'))
                if ($mode -and $mode -ne 'stopped') { $cloneStopped = $false }
            }
            if ($hostStopped -and $cloneStopped) { break }
            Start-Sleep -Seconds 2
        } while ((Get-Date) -lt $deadline)
        if (-not ($hostStopped -and $cloneStopped)) {
            Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "The MPPM scenario did not stop (stop_scenario exit code $($stop.ExitCode), editor ready $ready, main stopped $hostStopped, clone stopped $cloneStopped)."
        }
        Clear-ActiveMarker
        Write-PlaytestResult -Status 'passed' -ExitCode 0 -Message 'The MPPM scenario is stopped.'
    }

    # A clone kept running from an earlier run keeps its console; clear it so only this run counts. An Attached
    # step keeps what the session logged while starting and clears after it has collected its results.
    function Clear-Consoles {
        foreach ($instance in (Get-Instances | Where-Object { (Get-Prop $_ 'role') -eq 'clone' })) {
            [void](Invoke-Pipeline -Name 'console clear' -Arguments @() -Instance ([string](Get-Prop $instance 'projectPath')))
        }
        [void](Invoke-Pipeline -Name 'console clear' -Arguments @())
    }
    if ($Session -ne 'Attached') { Clear-Consoles }
    $keepSession = $Session -in @('Open', 'Attached')
    if ($Session -eq 'Attached') {
        $open = Get-PlayMode
        if (-not ($open -and $open.PlayMode -eq 'playing')) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message 'No open MPPM session: the main Editor is not in play mode (run -Session Open first).' }
    }
    else {
        $start = Invoke-Pipeline -Name 'editor.playmode start_scenario' -Arguments @()
        if ($start.ExitCode -ne 0) {
            # A failed start may still have entered Play Mode (it was stopped before this step), so stop it.
            [void](Invoke-Pipeline -Name 'editor.playmode stop_scenario' -Arguments @())
            Clear-ActiveMarker
            Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "The MPPM scenario did not start: $($start.Error)"
        }
    }
    if ($Session -ne 'Attached') { Set-ActiveMarker -Mode 'network' }
    $script:enteredPlayMode = -not $keepSession
    $script:playModeStopped = $keepSession
    $script:stopProblem = $null

    $hostResult = $null; $clientResult = $null; $message = $null; $cloneId = $null; $sessionOpened = $false
    try {
        [void](Wait-EditorReady)
        # A clone's first launch can take minutes; later launches reuse the clone Editor.
        $deadline = (Get-Date).AddSeconds(240)
        $hostPlaying = $false; $clonePlaying = $false
        do {
            Assert-RunBudget
            if (-not $hostPlaying) { $state = Get-PlayMode; $hostPlaying = [bool]($state -and $state.PlayMode -eq 'playing') }
            if (-not $cloneId) {
                $clone = Get-Instances | Where-Object { (Get-Prop $_ 'role') -eq 'clone' } | Select-Object -First 1
                if ($clone) { $cloneId = [string](Get-Prop $clone 'projectPath') }
            }
            if ($cloneId -and -not $clonePlaying) { $clonePlaying = (Get-ClonePlayMode $cloneId) -eq 'playing' }
            if ($hostPlaying -and $clonePlaying) { break }
            Start-Sleep -Seconds 3
        } while ((Get-Date) -lt $deadline)
        if (-not $hostPlaying) { throw 'The main Editor did not enter play mode within 240 seconds.' }
        if (-not $clonePlaying) { throw "The MPPM virtual player did not reach play mode within 240 seconds (clone '$cloneId')." }
        if ($Session -eq 'Open') { $sessionOpened = $true }

        if (-not $sessionOpened) {
        # The clone compiles the scenario on its own; a fresh clone Editor compiles slowly the first time.
        $cloneCompile = Invoke-Pipeline -Name 'script run' -Arguments @('--file', $combinedPath, '--dry-run', 'true', '--timeout', '240') -Instance $cloneId
        if ($cloneCompile.ExitCode -ne 0) { throw "The scenario does not compile in the virtual player: $($cloneCompile.Error)" }

        $runPath = $runDirectory -replace '\\', '/'
        $room = 'agent-' + $runId
        # Each role's `script run` only starts the scenario (PlaytestEntry.StartNetwork) and returns: two long
        # `script run` calls in parallel are serialized by the CLI. The roles then run at once and each writes
        # <role>/scenario-result.json, polled here. The host also waits up to 300 s for the client to start.
        $runBudgetSeconds = 2 * $TimeoutSeconds + 300
        foreach ($role in @('client', 'host')) {
            $argsJson = ConvertTo-Json -Compress -InputObject @($runPath, $Scene, [double]$TimeoutSeconds, $role, $NetworkProfile, $room)
            if ($PSVersionTable.PSVersion.Major -lt 7) { $argsJson = $argsJson -replace '"', '\"' }
            $target = if ($role -eq 'client') { $cloneId } else { $null }
            $launch = Invoke-Pipeline -Name 'script run' -Instance $target -Arguments @('--file', $combinedPath, '--entry', 'PlaytestEntry.StartNetwork', '--args', $argsJson, '--timeout', '240')
            if ($launch.ExitCode -ne 0) { throw "The $role scenario did not start: $($launch.Error)" }
        }
        $resultFiles = @{ host = (Join-Path $runDirectory 'host\scenario-result.json'); client = (Join-Path $runDirectory 'client\scenario-result.json') }
        $deadline = (Get-Date).AddSeconds($runBudgetSeconds)
        while ((Get-Date) -lt $deadline -and -not ((Test-Path -LiteralPath $resultFiles.host) -and (Test-Path -LiteralPath $resultFiles.client))) { Assert-RunBudget; Start-Sleep -Seconds 2 }
        if ((-not (Test-Path -LiteralPath $resultFiles.host) -or -not (Test-Path -LiteralPath $resultFiles.client)) -and (Get-Date) -ge $deadline) {
            throw "STALLED: no scenario result from every role within $runBudgetSeconds s. $(Get-StallDiagnosis)"
        }
        $problems = @()
        foreach ($role in @('host', 'client')) {
            $parsed = $null
            if (Test-Path -LiteralPath $resultFiles[$role]) { try { $parsed = (Get-Content -LiteralPath $resultFiles[$role] -Raw) | ConvertFrom-Json } catch { } }
            if ($null -eq $parsed) { $problems += "$($role): no scenario result within $runBudgetSeconds s" }
            if ($role -eq 'host') { $hostResult = $parsed } else { $clientResult = $parsed }
        }
        if ($problems.Count -gt 0) { $message = $problems -join ' | ' }
        if ($Session -eq 'Attached') { Clear-Consoles }
        }
    }
    catch { $message = [string]$_ }
    finally {
        # Stop the whole MPPM scenario and confirm both Editors are back in Edit mode (an Open or Attached session
        # stays up for the next scenario of the batch, except when this step failed before the session was usable).
        if ($keepSession -and $message -and -not $sessionOpened -and $Session -eq 'Open') { $script:enteredPlayMode = $true }
        # A stalled Attached step stops the session too (its batch continues only through a fresh Open).
        if ($Session -eq 'Attached' -and $message -match 'STALLED:') { $script:enteredPlayMode = $true }
        if ($script:enteredPlayMode) {
            $stop = Invoke-Pipeline -Name 'editor.playmode stop_scenario' -Arguments @() -CliTimeout 180
            $ready = Wait-EditorReady
            $deadline = (Get-Date).AddSeconds(60)
            do {
                $state = Get-PlayMode
                $hostStopped = [bool]($state -and $state.PlayMode -eq 'stopped')
                # An unreachable clone (closed) counts as stopped.
                $cloneMode = if ($cloneId) { Get-ClonePlayMode $cloneId } else { $null }
                $cloneStopped = (-not $cloneMode) -or $cloneMode -eq 'stopped'
                if ($hostStopped -and $cloneStopped) { break }
                Start-Sleep -Seconds 2
            } while ((Get-Date) -lt $deadline)
            $script:playModeStopped = $hostStopped -and $cloneStopped
            if ($script:playModeStopped) { Clear-ActiveMarker }
            if (-not $script:playModeStopped) {
                $script:stopProblem = "stop_scenario exit code $($stop.ExitCode), editor ready $ready, main '$(if ($state) { $state.PlayMode } else { 'unreachable' })', clone '$cloneMode'"
            }
            $script:enteredPlayMode = $false
        }
    }

    if ($sessionOpened) {
        Write-PlaytestResult -Status 'passed' -ExitCode 0 -Message 'The MPPM session is open: the main Editor and the virtual player are playing.'
    }
    $roles = @(@($hostResult, $clientResult) | Where-Object { $null -ne $_ })
    $combinedStatus = if ($null -eq $hostResult -or $null -eq $clientResult) { $null }
        elseif (@($roles | Where-Object { $_.status -eq 'inconclusive' }).Count -gt 0) { 'inconclusive' }
        elseif (@($roles | Where-Object { $_.status -eq 'failed' }).Count -gt 0) { 'failed' }
        elseif (@($roles | Where-Object { $_.status -ne 'passed' }).Count -gt 0) { 'inconclusive' }
        else { 'passed' }
    $scenarioResult = $null
    if ($roles.Count -gt 0) {
        $scenarioResult = [pscustomobject][ordered]@{ status = $combinedStatus; clone = $cloneId; host = $hostResult; client = $clientResult }
    }

    $after = Get-ProjectSnapshot
    $projectCheck = Get-ProjectCheck -Before $before -After $after
    if (-not $projectCheck.unchanged) {
        Write-PlaytestResult -Status 'project_changed' -ExitCode 7 -Message (Get-ProjectChangeText -Check $projectCheck -During 'playtest') -Scenario $scenarioResult -Project $projectCheck
    }
    if (-not $script:playModeStopped) {
        Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message "The MPPM scenario did not stop ($($script:stopProblem)); stop it in the Editor before the next run. The scenario verdict is not reported." -Scenario $scenarioResult -Project $projectCheck
    }
    if ($null -eq $combinedStatus) { Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message $message -Scenario $scenarioResult -Project $projectCheck }
    switch ($combinedStatus) {
        'passed' { Write-PlaytestResult -Status 'passed' -ExitCode 0 -Message 'All checks passed in host and client with clean consoles.' -Scenario $scenarioResult -Project $projectCheck }
        'failed' { Write-PlaytestResult -Status 'failed' -ExitCode 1 -Message 'A check failed or a console has errors (host or client).' -Scenario $scenarioResult -Project $projectCheck }
        default { Write-PlaytestResult -Status 'inconclusive' -ExitCode 5 -Message 'Host or client could not establish a verdict.' -Scenario $scenarioResult -Project $projectCheck }
    }
}

[void](Invoke-Pipeline -Name 'console clear' -Arguments @())
$play = Invoke-Pipeline -Name 'editor.playmode start' -Arguments @() -CliTimeout 300
if ($play.ExitCode -ne 0) {
    # A failed or killed start may still have entered Play Mode: stop it before reporting.
    $script:enteredPlayMode = $true
    Stop-PlayModeSafely
    Write-PlaytestResult -Status 'not_completed' -ExitCode 6 -Message ("The Editor did not enter play mode: $($play.Error)").Trim()
}
$script:enteredPlayMode = $true
Set-ActiveMarker -Mode 'single'
$script:playModeStopped = $false
$script:stopProblem = $null

$scenarioResult = $null
$message = $null
try {
    [void](Wait-EditorReady)
    $deadline = (Get-Date).AddSeconds(60)
    do {
        Assert-RunBudget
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
$projectCheck = Get-ProjectCheck -Before $before -After $after
if (-not $projectCheck.unchanged) {
    Write-PlaytestResult -Status 'project_changed' -ExitCode 7 -Message (Get-ProjectChangeText -Check $projectCheck -During 'playtest') -Scenario $scenarioResult -Project $projectCheck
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
