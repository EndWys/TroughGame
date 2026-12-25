[CmdletBinding()]
param(
    [ValidateSet('Relevant', 'Compile', 'EditMode', 'PlayMode', 'Diagnose')]
    [string]$Mode = 'Relevant',

    [string]$Filter,

    [string[]]$ChangedFiles = @(),

    [string]$OutputDirectory = '.ai/evidence/validation',

    [ValidateRange(1, 3600)]
    [int]$TimeoutSeconds = 600,

    [string]$UnityCliPath,

    # Unity project to validate; defaults to the project this script lives in.
    [string]$ProjectRoot,

    # Run the check even when it already passed on identical Assets/, Packages/ and ProjectSettings/.
    [switch]$Force
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# -Filter is one test name or name prefix (for example ProjectCore.TechnicalPrototype.Enemy);
# alternatives with '|' are not supported by the Pipeline test filter. Run once per filter.
if ($Filter -and $Filter.Contains('|')) {
    throw "-Filter accepts one test name or prefix; '|' alternatives are not supported. Run validate-unity once per filter."
}

$projectRoot = if ($ProjectRoot) { [System.IO.Path]::GetFullPath($ProjectRoot) } else { [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..')) }
# The longest known runs: EditMode a few seconds, all PlayMode tests of one context 322 s. Compilation and tests
# together must fit the 600 s a foreground tool call may take.
$testTimeoutSeconds = if ($PSBoundParameters.ContainsKey('TimeoutSeconds')) { $TimeoutSeconds } elseif ($Mode -eq 'PlayMode') { 480 } else { 300 }
# How long the whole run may wait for an open Editor that is reloading scripts (a reload took up to about 40 s).
$script:reloadSecondsLeft = [Math]::Min($TimeoutSeconds, 120)
$resolvedOutputDirectory = if ([System.IO.Path]::IsPathRooted($OutputDirectory)) {
    $OutputDirectory
}
else {
    Join-Path $projectRoot $OutputDirectory
}

$runId = (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$runDirectory = Join-Path $resolvedOutputDirectory "$runId-$Mode"
New-Item -ItemType Directory -Path $runDirectory -Force | Out-Null
$resultPath = Join-Path $runDirectory 'result.json'
$script:resolvedUnityCliPath = $null
$script:commandRecords = [System.Collections.Generic.List[object]]::new()
$passedPath = Join-Path $projectRoot '.ai/evidence/validate-unity.passed.json'
$checkKey = "$Mode|$Filter"
$script:fingerprint = $null
$script:recordOutcome = $false

# Content hash of Assets/, Packages/ and ProjectSettings/ as blob ids, so that committing the same
# content does not change it. $null (no git, unreadable path) means nothing is reused.
function Get-SourceFingerprint {
    $previousPreference = $ErrorActionPreference
    $previousEncoding = [Console]::OutputEncoding
    $ErrorActionPreference = 'Continue'
    try {
        [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
        $git = @('-c', "safe.directory=$($projectRoot -replace '\\','/')", '-c', 'core.quotepath=off', '-C', $projectRoot)
        $paths = @('Assets', 'Packages', 'ProjectSettings')
        $files = [System.Collections.Generic.SortedDictionary[string,string]]::new([System.StringComparer]::Ordinal)
        $indexed = @(& git @git ls-files -s -- @paths 2>$null)
        if ($LASTEXITCODE -ne 0 -or $indexed.Count -eq 0) { return $null }
        foreach ($line in $indexed) {
            $parts = $line -split "`t", 2
            $files[$parts[1]] = ($parts[0] -split ' ')[1]
        }
        foreach ($path in @(& git @git ls-files -d -- @paths 2>$null)) { [void]$files.Remove($path) }
        $changed = @(& git @git ls-files -m -o --exclude-standard -- @paths 2>$null | Sort-Object -Unique)
        $present = @($changed | Where-Object { Test-Path -LiteralPath (Join-Path $projectRoot $_) -PathType Leaf })
        for ($start = 0; $start -lt $present.Count; $start += 50) {
            $chunk = @($present[$start..([Math]::Min($start + 49, $present.Count - 1))])
            $hashes = @(& git @git hash-object -- @chunk 2>$null)
            if ($LASTEXITCODE -ne 0 -or $hashes.Count -ne $chunk.Count) { return $null }
            for ($i = 0; $i -lt $chunk.Count; $i++) { $files[$chunk[$i]] = $hashes[$i] }
        }
        $text = ($files.GetEnumerator() | ForEach-Object { "$($_.Key) $($_.Value)" }) -join "`n"
        $sha = [System.Security.Cryptography.SHA256]::Create()
        return [System.BitConverter]::ToString($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($text))) -replace '-', ''
    }
    catch { return $null }
    finally {
        [Console]::OutputEncoding = $previousEncoding
        $ErrorActionPreference = $previousPreference
    }
}

function Read-PassedChecks {
    $checks = @{}
    $stored = Read-JsonFile -Path $passedPath
    if ($null -ne $stored) { foreach ($property in $stored.PSObject.Properties) { $checks[$property.Name] = $property.Value } }
    return $checks
}

function Write-PassedChecks {
    param([hashtable]$Checks)

    New-Item -ItemType Directory -Path (Split-Path $passedPath) -Force | Out-Null
    Set-Content -LiteralPath $passedPath -Value ($Checks | ConvertTo-Json -Depth 4) -Encoding utf8
}

# Remembers a pass for the content it ran on. A failure forgets every stored pass: other checks of the
# same content may include the failed test or compilation.
function Save-CheckOutcome {
    param([string]$Status)

    if (-not $script:recordOutcome -or $Status -notin @('passed', 'failed')) { return }
    if ($Status -eq 'failed') {
        Write-PassedChecks -Checks @{}
    }
    elseif ($script:fingerprint -and $script:fingerprint -eq (Get-SourceFingerprint)) {
        $checks = Read-PassedChecks
        $checks[$checkKey] = [ordered]@{ fingerprint = $script:fingerprint; result = $resultPath; recorded_at = (Get-Date).ToUniversalTime().ToString('o') }
        Write-PassedChecks -Checks $checks
    }
}

# The console result stays short: no command log, and of the test results only those that did not pass.
function Get-ShortDetails {
    param([AllowNull()][object]$Details)

    if ($null -eq $Details -or $Details.PSObject.Properties.Name -notcontains 'results') { return $Details }
    $short = [ordered]@{}
    foreach ($property in $Details.PSObject.Properties) { $short[$property.Name] = $property.Value }
    $short['results'] = @($Details.results | Where-Object { $_.status -ne 'Passed' } | Select-Object -First 20)
    return $short
}

function Write-ValidationResult {
    param(
        [ValidateSet('available', 'passed', 'failed', 'not_available', 'editor_unavailable', 'not_completed')]
        [string]$Status,
        [int]$ExitCode,
        [string]$Message,
        [string]$ResolvedMode = $Mode,
        [AllowNull()][object]$Details = $null
    )

    $result = [ordered]@{
        schema_version = 2
        status = $Status
        requested_mode = $Mode
        resolved_mode = $ResolvedMode
        validation_backend = 'connected_editor_pipeline'
        project_path = $projectRoot
        unity_cli_path = $script:resolvedUnityCliPath
        changed_files = @($ChangedFiles)
        exit_code = $ExitCode
        message = $Message
        details = $Details
        commands = @($script:commandRecords)
        evidence = [ordered]@{
            directory = $runDirectory
            result = $resultPath
        }
        recorded_at = (Get-Date).ToUniversalTime().ToString('o')
    }

    Set-Content -LiteralPath $resultPath -Value ($result | ConvertTo-Json -Depth 10) -Encoding utf8
    Save-CheckOutcome -Status $Status
    $short = [ordered]@{
        schema_version = 2
        status = $Status
        requested_mode = $Mode
        resolved_mode = $ResolvedMode
        exit_code = $ExitCode
        message = $Message
        details = Get-ShortDetails -Details $Details
        evidence = $result.evidence
    }
    Write-Output ($short | ConvertTo-Json -Depth 10)
    exit $ExitCode
}

function Resolve-UnityCliPath {
    $candidate = if (-not [string]::IsNullOrWhiteSpace($UnityCliPath)) {
        $UnityCliPath
    }
    elseif (-not [string]::IsNullOrWhiteSpace($env:TROUGHGAME_UNITY_CLI_PATH)) {
        $env:TROUGHGAME_UNITY_CLI_PATH
    }
    else {
        $command = Get-Command unity -ErrorAction SilentlyContinue
        if ($null -ne $command) {
            $command.Source
        }
        else {
            $defaultWindowsCli = if ($env:LOCALAPPDATA) { Join-Path $env:LOCALAPPDATA 'Unity\bin\unity.exe' } else { $null }
            if ($defaultWindowsCli -and (Test-Path -LiteralPath $defaultWindowsCli -PathType Leaf)) { $defaultWindowsCli } else { $null }
        }
    }

    if ([string]::IsNullOrWhiteSpace($candidate)) { return $null }
    if (-not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
        throw "Configured Unity CLI executable was not found: $candidate"
    }

    return [System.IO.Path]::GetFullPath($candidate)
}

function Read-JsonFile {
    param([string]$Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $null }
    try { return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json) }
    catch { return $null }
}

function Get-PropertyValue {
    param([AllowNull()][object]$Object, [string]$Name)

    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties | Where-Object { $_.Name -eq $Name } | Select-Object -First 1
    if ($null -eq $property) { return $null }
    return $property.Value
}

function Get-PipelinePayload {
    param([AllowNull()][object]$Envelope)

    $rawResult = Get-PropertyValue -Object (Get-PropertyValue -Object $Envelope -Name 'data') -Name 'result'
    if ($null -eq $rawResult) { return $null }
    if ($rawResult -isnot [string]) { return $rawResult }
    if ([string]::IsNullOrWhiteSpace($rawResult)) { return $null }
    try { return ($rawResult | ConvertFrom-Json) }
    catch { return $null }
}

function Invoke-UnityCli {
    param([string]$Label, [string[]]$Arguments)

    $sequence = '{0:D2}' -f ($script:commandRecords.Count + 1)
    $stdoutPath = Join-Path $runDirectory "$sequence-$Label.stdout.json"
    $stderrPath = Join-Path $runDirectory "$sequence-$Label.stderr.log"
    # Failures arrive on stderr; keep them as data instead of a terminating NativeCommandError.
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $script:resolvedUnityCliPath @Arguments 1> $stdoutPath 2> $stderrPath }
    finally { $ErrorActionPreference = $previousPreference }
    $exitCode = $LASTEXITCODE
    $record = [pscustomobject][ordered]@{
        label = $Label
        command = @($script:resolvedUnityCliPath) + @($Arguments)
        exit_code = $exitCode
        stdout_path = $stdoutPath
        stderr_path = $stderrPath
    }
    $script:commandRecords.Add($record)
    # Pipeline 1.0 prints only the result JSON on stdout and the error on stderr; wrap it in the
    # envelope shape the rest of this script reads.
    $result = Read-JsonFile -Path $stdoutPath
    $stderrText = ''
    if (Test-Path -LiteralPath $stderrPath) { $stderrText = "$(Get-Content -LiteralPath $stderrPath -Raw)" }
    # CLI-side failures (EDITOR_NOT_RUNNING ...) print an envelope with success=false on stdout.
    $errors = @()
    if ((Get-PropertyValue -Object $result -Name 'success') -eq $false) {
        if ($exitCode -eq 0) { $exitCode = 6 }
        $errors = @(Get-PropertyValue -Object $result -Name 'errors')
        $result = $null
    }
    elseif ($exitCode -ne 0) { $errors = @([pscustomobject]@{ code = 'COMMAND_FAILED'; message = $stderrText.Trim() }) }
    $envelope = [pscustomobject]@{ success = ($exitCode -eq 0); data = [pscustomobject]@{ result = $result }; errors = $errors }
    return [pscustomobject]@{ ExitCode = $exitCode; Envelope = $envelope }
}

function Invoke-PipelineCommand {
    param([string]$Label, [string[]]$CommandArguments)

    $arguments = @('command') + @($CommandArguments[0] -split ' ') + @($CommandArguments | Select-Object -Skip 1) + @('--project-path', $projectRoot, '--caller', 'plugin', '--skill', 'unity-feature-implementation-v2', '--format', 'json', '--no-banner', '--no-pager')
    return Invoke-UnityCli -Label $Label -Arguments $arguments
}

# The Editor holds this file open while it runs, also during a domain reload, when its Pipeline instance is gone.
function Test-EditorProcessOpen {
    $lockPath = Join-Path $projectRoot 'Temp/UnityLockfile'
    if (-not (Test-Path -LiteralPath $lockPath)) { return $false }
    try {
        [System.IO.File]::Open($lockPath, 'Open', 'ReadWrite', 'None').Dispose()
        return $false
    }
    catch { return ($_.Exception.GetBaseException() -is [System.IO.IOException]) }
}

# Repeats a command the reloading Editor could not receive. A closed connection leaves it unknown whether the
# command ran, so it is repeated only with -RetryClosedConnection, for commands that are safe to run twice.
function Invoke-PipelineCommandWhenReady {
    param([string]$Label, [string[]]$CommandArguments, [switch]$RetryClosedConnection)

    while ($true) {
        $command = Invoke-PipelineCommand -Label $Label -CommandArguments $CommandArguments
        if ($command.ExitCode -eq 0) { return $command }
        $cliError = Get-FirstCliError -Envelope $command.Envelope
        $isReloading = (Get-PropertyValue -Object $cliError -Name 'code') -eq 'EDITOR_NOT_RUNNING' -or
            ($RetryClosedConnection -and [string](Get-PropertyValue -Object $cliError -Name 'message') -match 'closed the connection')
        if (-not $isReloading -or $script:reloadSecondsLeft -le 0 -or -not (Test-EditorProcessOpen)) { return $command }
        Start-Sleep -Seconds 2
        $script:reloadSecondsLeft -= 2
    }
}

function Get-FirstCliError {
    param([AllowNull()][object]$Envelope)

    $errors = Get-PropertyValue -Object $Envelope -Name 'errors'
    if ($null -eq $errors -or @($errors).Count -eq 0) { return $null }
    return @($errors)[0]
}

function Wait-ForRecompile {
    param([datetime]$Deadline)

    do {
        Start-Sleep -Seconds 1
        $statusCommand = Invoke-PipelineCommand -Label 'recompile-status' -CommandArguments @('script recompile_status')
        # A failed result can arrive with a non-zero exit code, so read the payload before judging the call.

        $payload = Get-PipelinePayload -Envelope $statusCommand.Envelope
        $statusValue = [string](Get-PropertyValue -Object $payload -Name 'status')
        # Until the compilation ends, compilationFailed still describes the previous one.
        if ($statusValue -eq 'compiling') { continue }
        $errorCount = @(Get-PropertyValue -Object $payload -Name 'errors' | Where-Object { $_ }).Count
        if ((Get-PropertyValue -Object $payload -Name 'failed') -eq $true -or $statusValue -eq 'failed' -or $errorCount -gt 0) {
            return [pscustomobject]@{ Outcome = 'failed'; Payload = $payload }
        }
        if ((Get-PropertyValue -Object $payload -Name 'compilationFailed') -eq $true) {
            return [pscustomobject]@{ Outcome = 'no_errors'; Payload = $payload }
        }
        if ($statusCommand.ExitCode -eq 0 -and $statusValue -in @('completed', 'up_to_date', 'idle')) {
            return [pscustomobject]@{ Outcome = 'passed'; Payload = $payload }
        }
    }
    while ((Get-Date) -lt $Deadline)

    return [pscustomobject]@{ Outcome = 'timeout'; Payload = $null }
}

function Wait-ForTests {
    param([datetime]$Deadline)

    do {
        Start-Sleep -Seconds 1
        $statusCommand = Invoke-PipelineCommand -Label 'test-status' -CommandArguments @('test status')
        # 'test status' exits non-zero when a test failed and still returns the result on stdout.
        $payload = Get-PipelinePayload -Envelope $statusCommand.Envelope
        $statusValue = [string](Get-PropertyValue -Object $payload -Name 'status')
        if ($statusValue -in @('running', 'queued', 'starting')) { continue }
        if ($statusValue -in @('failed', 'failure')) {
            return [pscustomobject]@{ Outcome = 'failed'; Payload = $payload }
        }
        if ($statusValue -in @('completed', 'passed', 'success')) {
            $success = Get-PropertyValue -Object $payload -Name 'success'
            $failedCount = Get-PropertyValue -Object $payload -Name 'failed'
            if ($null -eq $failedCount) {
                $failedCount = Get-PropertyValue -Object (Get-PropertyValue -Object $payload -Name 'summary') -Name 'failed'
            }
            if ($success -eq $false -or ($failedCount -is [ValueType] -and [int]$failedCount -gt 0)) {
                return [pscustomobject]@{ Outcome = 'failed'; Payload = $payload }
            }
            # A non-zero exit never counts as success.
            if ($statusCommand.ExitCode -ne 0) { return [pscustomobject]@{ Outcome = 'not_completed'; Payload = $payload } }
            $passedCount = Get-PropertyValue -Object $payload -Name 'passed'
            if ($null -eq $passedCount) {
                $passedCount = Get-PropertyValue -Object (Get-PropertyValue -Object $payload -Name 'summary') -Name 'passed'
            }
            if ($success -eq $true -or ($failedCount -is [ValueType] -and [int]$failedCount -eq 0 -and $passedCount -is [ValueType] -and [int]$passedCount -gt 0)) {
                return [pscustomobject]@{ Outcome = 'passed'; Payload = $payload }
            }
            return [pscustomobject]@{ Outcome = 'not_completed'; Payload = $payload }
        }
        if ($statusValue -in @('no_tests', 'cancelled', 'timeout', 'error')) {
            return [pscustomobject]@{ Outcome = 'not_completed'; Payload = $payload }
        }
    }
    while ((Get-Date) -lt $Deadline)

    return [pscustomobject]@{ Outcome = 'timeout'; Payload = $null }
}

try {
    $script:resolvedUnityCliPath = Resolve-UnityCliPath
}
catch {
    Write-ValidationResult -Status 'not_available' -ExitCode 4 -Message $_.Exception.Message
}

if ($null -eq $script:resolvedUnityCliPath) {
    Write-ValidationResult -Status 'not_available' -ExitCode 4 -Message 'Unity CLI was not found. Set -UnityCliPath, TROUGHGAME_UNITY_CLI_PATH, or add the Unity CLI executable to PATH.'
}

if ($Mode -ne 'Diagnose') {
    $script:fingerprint = Get-SourceFingerprint
    if ($script:fingerprint -and -not $Force) {
        $earlier = (Read-PassedChecks)[$checkKey]
        if ($earlier -and $earlier.fingerprint -eq $script:fingerprint) {
            Write-ValidationResult -Status 'passed' -ExitCode 0 -ResolvedMode 'reused' -Details ([pscustomobject]@{ reused_result = $earlier.result }) -Message "Reused: this check already passed at $($earlier.recorded_at) on identical Assets/, Packages/ and ProjectSettings/. Nothing ran; use -Force to run it again."
        }
    }
    # A run is starting: until it passes, nothing is reusable for this check, also when it hangs or is killed.
    $checks = Read-PassedChecks
    if ($checks.ContainsKey($checkKey)) {
        $checks.Remove($checkKey)
        Write-PassedChecks -Checks $checks
    }
}

$pipelineStatus = Invoke-PipelineCommandWhenReady -RetryClosedConnection -Label 'pipeline-editor-status' -CommandArguments @('editor status')
if ($pipelineStatus.ExitCode -ne 0) {
    $cliError = Get-FirstCliError -Envelope $pipelineStatus.Envelope
    $errorCode = Get-PropertyValue -Object $cliError -Name 'code'
    $errorMessage = Get-PropertyValue -Object $cliError -Name 'message'
    $message = 'A connected Unity Editor with Pipeline is required; no fallback Editor will be started. Pipeline ''editor status'' failed'
    if ($errorCode) { $message += " ($errorCode)" }
    if ($errorMessage) { $message += ": $errorMessage" }
    Write-ValidationResult -Status 'editor_unavailable' -ExitCode 4 -Message $message -ResolvedMode 'connected_editor'
}

if ($Mode -eq 'Diagnose') {
    Write-ValidationResult -Status 'available' -ExitCode 0 -Message 'Connected Unity Editor and Pipeline are available.' -ResolvedMode 'connected_editor'
}

# One validation at a time per project: two test runs in one Editor hang it. The handle is released when
# this process ends, also when it is killed.
$lockDirectory = Join-Path $projectRoot '.ai/evidence'
New-Item -ItemType Directory -Path $lockDirectory -Force | Out-Null
try { $script:validationLock = [System.IO.File]::Open((Join-Path $lockDirectory 'validate-unity.lock'), 'OpenOrCreate', 'ReadWrite', 'None') }
catch [System.IO.IOException] {
    Write-ValidationResult -Status 'not_completed' -ExitCode 6 -Message 'Another validate-unity run is in progress for this project. Wait for it to finish; do not start a second one.' -ResolvedMode 'connected_editor'
}
$script:recordOutcome = $true
# A run whose script was stopped keeps going inside the Editor.
$previousTests = Invoke-PipelineCommandWhenReady -RetryClosedConnection -Label 'previous-test-status' -CommandArguments @('test status')
$previousStatus = [string](Get-PropertyValue -Object (Get-PipelinePayload -Envelope $previousTests.Envelope) -Name 'status')
if ($previousStatus -in @('running', 'queued', 'starting')) {
    Write-ValidationResult -Status 'not_completed' -ExitCode 6 -Message "The Editor is still running an earlier test run (status '$previousStatus'). Wait for it; if it does not finish, restart the Editor." -ResolvedMode 'connected_editor'
}

$autotick = Invoke-PipelineCommandWhenReady -RetryClosedConnection -Label 'set-autotick' -CommandArguments @('editor set_auto_tick', '--enabled', 'true')
if ($autotick.ExitCode -ne 0) {
    Write-ValidationResult -Status 'not_completed' -ExitCode 6 -Message 'Could not enable Pipeline auto-tick for the connected Editor.' -ResolvedMode 'connected_editor'
}

$recompileCommand = Invoke-PipelineCommandWhenReady -RetryClosedConnection -Label 'recompile' -CommandArguments @('script recompile')
if ($recompileCommand.ExitCode -ne 0) {
    # Compile errors left from an earlier attempt come back here as a failed result, not as a rejection.
    $recompilePayload = Get-PipelinePayload -Envelope $recompileCommand.Envelope
    if ([string](Get-PropertyValue -Object $recompilePayload -Name 'status') -eq 'failed') {
        Write-ValidationResult -Status 'failed' -ExitCode 6 -Message 'Connected Editor compilation failed.' -ResolvedMode 'connected_editor' -Details $recompilePayload
    }
    Write-ValidationResult -Status 'not_completed' -ExitCode 6 -Message 'Connected Editor did not accept the recompile command.' -ResolvedMode 'connected_editor'
}
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$recompileResult = Wait-ForRecompile -Deadline $deadline
if ($recompileResult.Outcome -eq 'failed') {
    Write-ValidationResult -Status 'failed' -ExitCode 6 -Message 'Connected Editor compilation failed.' -ResolvedMode 'connected_editor' -Details $recompileResult.Payload
}
if ($recompileResult.Outcome -eq 'no_errors') {
    # Seen when bee_backend.exe crashed (0xc0000005) while Windows was almost out of memory.
    $freeMemory = try { "$([int]((Get-CimInstance Win32_OperatingSystem -ErrorAction Stop).FreeVirtualMemory / 1024)) MB" } catch { 'unknown' }
    Write-ValidationResult -Status 'not_completed' -ExitCode 6 -Message "The Editor reports a failed compilation but no compiler errors, so this is not a verdict about the code. Look for the cause in the Editor Console and Editor.log: the build tool may have crashed (free Windows memory now: $freeMemory), or errors of an earlier compilation still stand." -ResolvedMode 'connected_editor' -Details $recompileResult.Payload
}
if ($recompileResult.Outcome -eq 'timeout') {
    Write-ValidationResult -Status 'not_completed' -ExitCode 6 -Message 'Connected Editor compilation did not complete before the timeout.' -ResolvedMode 'connected_editor'
}

if ($Mode -eq 'Compile') {
    Write-ValidationResult -Status 'passed' -ExitCode 0 -Message 'Connected Editor compilation completed.' -ResolvedMode 'connected_editor' -Details $recompileResult.Payload
}

$testMode = if ($Mode -eq 'PlayMode') { 'playmode' } else { 'editor' }
$testArguments = @('test run', '--mode', $testMode, '--async-tests', 'true', '--timeout', $testTimeoutSeconds)
if (-not [string]::IsNullOrWhiteSpace($Filter)) {
    $testArguments += @('--filter', $Filter, '--filter-type', 'TestName')
}

# Compilation reports completed before the domain reload, so the Editor may be unreachable here for a while.
$testRun = Invoke-PipelineCommandWhenReady -Label "run-tests-$testMode" -CommandArguments $testArguments
if ($testRun.ExitCode -ne 0) {
    Write-ValidationResult -Status 'not_completed' -ExitCode 6 -Message 'Connected Editor did not accept the test run.' -ResolvedMode $testMode
}

$testResult = Wait-ForTests -Deadline (Get-Date).AddSeconds($testTimeoutSeconds)
if ($testResult.Outcome -eq 'failed') {
    Write-ValidationResult -Status 'failed' -ExitCode 8 -Message "Connected Editor $testMode tests failed." -ResolvedMode $testMode -Details $testResult.Payload
}
if ($testResult.Outcome -eq 'timeout') {
    $answers = (Invoke-PipelineCommand -Label 'editor-status-after-timeout' -CommandArguments @('editor status')).ExitCode -eq 0
    $advice = if ($answers) { "The Editor still answers, so the run may only be long: do not start another run or restart the Editor; check 'unity command test status --project-path $projectRoot' in a few minutes. For a set that is known to be long pass -TimeoutSeconds or a narrower -Filter." }
        else { 'The Editor does not answer and is likely hung: do not start another run; restart the Editor.' }
    Write-ValidationResult -Status 'not_completed' -ExitCode 6 -Message "Connected Editor $testMode tests did not finish within $testTimeoutSeconds s. $advice" -ResolvedMode $testMode
}
if ($testResult.Outcome -ne 'passed') {
    Write-ValidationResult -Status 'not_completed' -ExitCode 6 -Message "Connected Editor $testMode tests did not complete." -ResolvedMode $testMode -Details $testResult.Payload
}

$message = if ($Mode -eq 'Relevant') {
    'Relevant validation ran connected-Editor compilation and the full Editor test suite because no approved selective-test mapping exists.'
}
else {
    "Connected Editor $testMode tests passed."
}
Write-ValidationResult -Status 'passed' -ExitCode 0 -Message $message -ResolvedMode $testMode -Details $testResult.Payload
