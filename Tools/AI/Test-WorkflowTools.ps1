[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$previousScenario = $env:TROUGH_WORKFLOW_TEST_SCENARIO
$testRoot = Join-Path $env:TEMP ('trough-workflow-tests-' + [guid]::NewGuid().ToString('N'))
$fixtureRoot = Join-Path $testRoot 'project'
$fixtureTools = Join-Path $fixtureRoot 'Tools/AI'
New-Item -ItemType Directory -Path $fixtureTools -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'validate-unity.ps1') -Destination $fixtureTools

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}

function Invoke-Fixture {
    param([string]$Script, [string[]]$Arguments)
    $ErrorActionPreference = 'Continue' # Capture expected native stderr in negative cases.
    $output = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $fixtureTools $Script) @Arguments 2>&1
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($output -join "`n") }
}

try {
    $cliScript = Join-Path $testRoot 'fake-cli.ps1'
    Set-Content -LiteralPath $cliScript -Value @'
# Pipeline 1.0 contract: 'command <group> <name> ...', result JSON on stdout, errors on stderr + exit code.
$command = "$($args[1]) $($args[2])"
$scenario = $env:TROUGH_WORKFLOW_TEST_SCENARIO
if ($command -eq 'script recompile' -and $scenario -eq 'reject') { [Console]::Error.WriteLine('error: rejected'); exit 6 }
if ($command -eq 'script recompile' -and $scenario -eq 'standing-compile-error') { @{ status = 'failed' } | ConvertTo-Json -Compress; [Console]::Error.WriteLine('error: compilation failed'); exit 6 }
# A domain reload: the first two calls of the command find no Pipeline instance or lose the connection.
$reloads = @{ 'reload-before-tests' = 'test run'; 'reload-on-recompile' = 'script recompile'; 'closed-test-run' = 'test run'; 'editor-gone' = 'editor status' }
if ($reloads[$scenario] -eq $command) {
    $calls = Join-Path $PSScriptRoot 'reload-calls'
    Add-Content -LiteralPath $calls -Value $command
    if ($scenario -eq 'editor-gone' -or @(Get-Content -LiteralPath $calls).Count -le 2) {
        $reloadError = if ($scenario -in @('reload-on-recompile', 'closed-test-run')) { @{ code = 'COMMAND_FAILED'; message = 'the Editor closed the connection without answering' } } else { @{ code = 'EDITOR_NOT_RUNNING'; message = 'No Pipeline instance found' } }
        @{ success = $false; data = $null; errors = @($reloadError) } | ConvertTo-Json -Compress -Depth 8
        exit 12
    }
}
$exitCode = 0
$started = Join-Path $PSScriptRoot 'test-run-started'
if ($command -eq 'test run') { Set-Content -LiteralPath $started -Value '1' }
$payload = switch ($command) {
    'editor status' { if ($scenario -eq 'hung-editor' -and (Test-Path -LiteralPath $started)) { $exitCode = 12 }; @{ status = 'ready' } }
    'script recompile_status' {
        if ($scenario -eq 'compile-failed-exit') { $exitCode = 6; @{ status = 'completed'; failed = $true; compilationFailed = $true } }
        elseif ($scenario -eq 'build-tool-crash') { @{ status = 'completed'; failed = $false; errors = @(); compilationFailed = $true } }
        # While compiling, compilationFailed still describes the previous compilation.
        elseif ($scenario -eq 'compiling-after-failure' -and -not (Test-Path -LiteralPath $started)) { Set-Content -LiteralPath $started -Value '1'; @{ status = 'compiling'; failed = $false; errors = @(); compilationFailed = $true } }
        else { @{ status = 'completed'; failed = $false; compilationFailed = $false } }
    }
    'test status' {
        if ($scenario -eq 'busy' -or ($scenario -in @('hung', 'hung-editor') -and (Test-Path -LiteralPath $started))) { @{ status = 'running' } }
        elseif ($scenario -eq 'run-error' -and (Test-Path -LiteralPath $started)) { $exitCode = 6; [Console]::Error.WriteLine('error: Tests did not complete'); @{ status = 'error'; message = 'Tests did not complete' } }
        elseif ($scenario -eq 'empty') { @{ status = 'completed' } }
        # The real CLI exits 6 when a test failed and still prints the result.
        elseif ($scenario -eq 'failed-exit') { $exitCode = 6; [Console]::Error.WriteLine('error: 1 of 2 tests failed'); @{ status = 'completed'; summary = @{ passed = 1; failed = 1 } } }
        elseif ($scenario -eq 'failed') { @{ status = 'completed'; summary = @{ passed = 1; failed = 1 } } }
        else { @{ status = 'completed'; summary = @{ passed = 2; failed = 0 } } }
    }
    default { @{ status = 'accepted' } }
}
$payload | ConvertTo-Json -Compress -Depth 8
exit $exitCode
'@
    $fakeCli = Join-Path $testRoot 'fake-cli.cmd'
    Set-Content -LiteralPath $fakeCli -Value ('@powershell -NoProfile -ExecutionPolicy Bypass -File "' + $cliScript + '" %*') -Encoding ascii
    foreach ($case in @(
        @{ Scenario = 'pass'; Status = 'passed'; Exit = 0 },
        @{ Scenario = 'reject'; Status = 'not_completed'; Exit = 6; Message = 'did not accept the recompile' },
        @{ Scenario = 'empty'; Status = 'not_completed'; Exit = 6 },
        @{ Scenario = 'failed'; Status = 'failed'; Exit = 8 },
        @{ Scenario = 'failed-exit'; Status = 'failed'; Exit = 8 },
        @{ Scenario = 'compile-failed-exit'; Status = 'failed'; Exit = 6; Message = 'compilation failed' },
        @{ Scenario = 'standing-compile-error'; Status = 'failed'; Exit = 6; Message = 'compilation failed' },
        @{ Scenario = 'run-error'; Status = 'not_completed'; Exit = 6; Message = 'tests did not complete'; Detail = 'Tests did not complete' },
        @{ Scenario = 'busy'; Status = 'not_completed'; Exit = 6; Message = 'still running an earlier test run' },
        @{ Scenario = 'build-tool-crash'; Status = 'not_completed'; Exit = 6; Message = 'no compiler errors' },
        @{ Scenario = 'compiling-after-failure'; Status = 'passed'; Exit = 0 },
        @{ Scenario = 'hung'; Status = 'not_completed'; Exit = 6; Message = 'did not finish within.*still answers' },
        @{ Scenario = 'hung-editor'; Status = 'not_completed'; Exit = 6; Message = 'did not finish within.*likely hung' }
    )) {
        Remove-Item -LiteralPath (Join-Path $testRoot 'test-run-started') -ErrorAction SilentlyContinue
        $env:TROUGH_WORKFLOW_TEST_SCENARIO = $case.Scenario
        $validation = Invoke-Fixture 'validate-unity.ps1' @('-Mode', 'EditMode', '-UnityCliPath', $fakeCli, '-TimeoutSeconds', '5')
        try { $result = $validation.Output | ConvertFrom-Json }
        catch { throw "Invalid validation JSON for $($case.Scenario) (exit $($validation.ExitCode)): $($validation.Output)" }
        Assert-True ($validation.ExitCode -eq $case.Exit -and $result.status -eq $case.Status) "Validation scenario failed: $($case.Scenario)"
        if ($case.ContainsKey('Message')) { Assert-True ($result.message -match $case.Message) "Validation scenario gave another reason: $($case.Scenario): $($result.message)" }
        if ($case.ContainsKey('Detail')) { Assert-True ($result.details.message -eq $case.Detail) "Validation scenario lost the run error: $($case.Scenario)" }
    }
    $env:TROUGH_WORKFLOW_TEST_SCENARIO = 'pass'
    # The Editor holds Temp/UnityLockfile while it is open; without it a missing Pipeline means no Editor.
    New-Item -ItemType Directory -Path (Join-Path $fixtureRoot 'Temp') -Force | Out-Null
    $editorLockPath = Join-Path $fixtureRoot 'Temp/UnityLockfile'
    foreach ($case in @(
        @{ Scenario = 'reload-before-tests'; Open = $true; Status = 'passed'; Exit = 0; Calls = 3 },
        @{ Scenario = 'reload-on-recompile'; Open = $true; Status = 'passed'; Exit = 0; Calls = 3 },
        @{ Scenario = 'closed-test-run'; Open = $true; Status = 'not_completed'; Exit = 6; Calls = 1 },
        @{ Scenario = 'reload-before-tests'; Open = $false; Status = 'not_completed'; Exit = 6; Calls = 1 },
        @{ Scenario = 'editor-gone'; Open = $false; Status = 'editor_unavailable'; Exit = 4; Calls = 1 },
        # An open Editor that never answers: 5 s allow three waits of 2 s, then the run gives up.
        @{ Scenario = 'editor-gone'; Open = $true; Status = 'editor_unavailable'; Exit = 4; Calls = 4; Timeout = '5' }
    )) {
        Remove-Item -LiteralPath (Join-Path $testRoot 'test-run-started'), (Join-Path $testRoot 'reload-calls') -ErrorAction SilentlyContinue
        $env:TROUGH_WORKFLOW_TEST_SCENARIO = $case.Scenario
        $editorLock = [IO.File]::Open($editorLockPath, 'OpenOrCreate', 'ReadWrite', 'None')
        if (-not $case.Open) { $editorLock.Dispose() }
        try { $validation = Invoke-Fixture 'validate-unity.ps1' @('-Mode', 'EditMode', '-UnityCliPath', $fakeCli, '-TimeoutSeconds', $(if ($case.ContainsKey('Timeout')) { $case.Timeout } else { '30' })) }
        finally { $editorLock.Dispose() }
        $calls = @(Get-Content -LiteralPath (Join-Path $testRoot 'reload-calls')).Count
        $result = $validation.Output | ConvertFrom-Json
        Assert-True ($validation.ExitCode -eq $case.Exit -and $result.status -eq $case.Status -and $calls -eq $case.Calls) "Reload scenario failed: $($case.Scenario), Editor open: $($case.Open) (exit $($validation.ExitCode), calls $calls): $($validation.Output)"
    }
    $env:TROUGH_WORKFLOW_TEST_SCENARIO = 'pass'
    $lock = [IO.File]::Open((Join-Path $fixtureRoot '.ai/evidence/validate-unity.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
    try { $second = Invoke-Fixture 'validate-unity.ps1' @('-Mode', 'EditMode', '-UnityCliPath', $fakeCli, '-TimeoutSeconds', '5') }
    finally { $lock.Dispose() }
    Assert-True ($second.ExitCode -eq 6 -and $second.Output -match 'Another validate-unity run') 'A second concurrent validation was not refused.'
    # Reuse of a passed check needs a git project.
    New-Item -ItemType Directory -Path (Join-Path $fixtureRoot 'Assets') -Force | Out-Null
    $source = Join-Path $fixtureRoot 'Assets/Code.cs'
    Set-Content -LiteralPath $source -Value 'one'
    function Invoke-Git { $ErrorActionPreference = 'Continue'; & git -C $fixtureRoot -c core.autocrlf=true -c user.name=fixture -c user.email=fixture@localhost @args 2>&1 | Out-Null }
    Invoke-Git init
    Invoke-Git add Assets
    function Assert-Run {
        param([string]$Step, [string]$Scenario, [bool]$Reused, [int]$Exit = 0, [string[]]$Extra = @())
        Remove-Item -LiteralPath (Join-Path $testRoot 'test-run-started') -ErrorAction SilentlyContinue
        $env:TROUGH_WORKFLOW_TEST_SCENARIO = $Scenario
        $run = Invoke-Fixture 'validate-unity.ps1' (@('-Mode', 'EditMode', '-UnityCliPath', $fakeCli, '-TimeoutSeconds', '5') + $Extra)
        Assert-True ($run.ExitCode -eq $Exit -and (($run.Output | ConvertFrom-Json).message -match '^Reused:') -eq $Reused) "Reuse step failed: $Step (exit $($run.ExitCode)): $($run.Output)"
    }
    Assert-Run 'first run' 'pass' $false
    Assert-Run 'unchanged project' 'pass' $true
    Invoke-Git commit -m one
    Assert-Run 'same content committed' 'pass' $true
    Set-Content -LiteralPath $source -Value 'two'
    Assert-Run 'changed file' 'pass' $false
    Set-Content -LiteralPath (Join-Path $fixtureRoot 'Assets/New.cs') -Value 'new'
    Assert-Run 'new file' 'pass' $false
    Assert-Run 'forced run that fails' 'failed' $false 8 @('-Force')
    Assert-Run 'after a failure' 'pass' $false
    Assert-Run 'forced run that hangs' 'hung' $false 6 @('-Force')
    Assert-Run 'after an unfinished run' 'pass' $false
    Assert-Run 'another check' 'pass' $false 0 @('-Filter', 'Some.Tests')
    Assert-Run 'other filter fails' 'failed' $false 8 @('-Filter', 'Other.Tests')
    Assert-Run 'earlier pass after a failure elsewhere' 'pass' $false

    # Project comparison of the playtest driver: its functions run here against a small git project.
    $driverErrors = $null
    $driver = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Playtest/Invoke-Playtest.ps1'), [ref]$null, [ref]$driverErrors)
    Assert-True ($driverErrors.Count -eq 0) "Invoke-Playtest.ps1 does not parse: $($driverErrors -join '; ')"
    foreach ($name in @('Get-ProjectSnapshot', 'Get-ProjectCheck', 'Get-ProjectChangeText', 'Get-Prop', 'Get-NextStep')) {
        $definition = $driver.Find({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name }, $true)
        Assert-True ($null -ne $definition) "Function not found in Invoke-Playtest.ps1: $name"
        . ([scriptblock]::Create($definition.Extent.Text))
    }
    # Every result except a pass tells the playtester what to do next; the instructions rely on it.
    Assert-True ($null -eq (Get-NextStep -Status 'passed' -Scenario $null)) 'A passed playtest has a next step.'
    foreach ($status in @('failed', 'inconclusive', 'stalled', 'not_completed', 'editor_unavailable', 'project_changed')) {
        Assert-True ([bool](Get-NextStep -Status $status -Scenario $null)) "No next step for status $status"
    }
    $setupRole = [pscustomobject]@{ host = [pscustomobject]@{ setup_failed = $true }; client = $null }
    Assert-True ((Get-NextStep -Status 'inconclusive' -Scenario $setupRole) -match 'starting state was dirty') 'setup_failed of a single run is not named in the next step.'
    $cleanRole = [pscustomobject]@{ host = [pscustomobject]@{ setup_failed = $false } }
    Assert-True ((Get-NextStep -Status 'inconclusive' -Scenario $cleanRole) -notmatch 'starting state was dirty') 'A clean start is reported as setup_failed.'
    $standard = [pscustomobject]@{ profiles = @([pscustomobject]@{ profile = 'ideal'; status = 'setup_failed' }, [pscustomobject]@{ profile = 'poor'; status = 'passed' }) }
    $step = Get-NextStep -Status 'inconclusive' -Scenario $standard
    Assert-True ($step -match '^setup_failed \(ideal\)' -and $step -notmatch 'poor') "Wrong next step for a standard run: $step"
    # A batch with several outcomes names each of them with its cases, and nothing for the passed one.
    $mixed = [pscustomobject]@{ cases = @('failed', 'setup_failed', 'not_run', 'inconclusive', 'not_completed', 'passed', 'setup_retry' | ForEach-Object { [pscustomobject]@{ scenario = "CASE-$_"; profile = 'ideal'; status = $_ } }) }
    $step = Get-NextStep -Status 'failed' -Scenario $mixed
    foreach ($status in @('failed', 'setup_failed', 'not_run', 'inconclusive', 'not_completed')) { Assert-True ($step.Contains("$status (CASE-$status@ideal): ")) "The next step of a mixed batch misses ${status}: $step" }
    Assert-True ($step -notmatch 'CASE-passed|CASE-setup_retry') "The next step names a case with nothing to do: $step"
    $projectRoot = Join-Path $testRoot 'snapshot project'
    New-Item -ItemType Directory -Path (Join-Path $projectRoot 'Assets') -Force | Out-Null
    $settingsFile = Join-Path $projectRoot 'Assets/Panel Settings.asset'
    $codeFile = Join-Path $projectRoot 'Assets/Code.cs'
    function Invoke-SnapshotGit { $ErrorActionPreference = 'Continue'; & git -C $projectRoot -c user.name=fixture -c user.email=fixture@localhost @args 2>&1 | Out-Null }
    Invoke-SnapshotGit init
    Invoke-SnapshotGit config core.autocrlf true
    [IO.File]::WriteAllText((Join-Path $projectRoot '.gitattributes'), "* text=auto`n")
    [IO.File]::WriteAllText($settingsFile, "a: 1`r`nb: 2`r`n")
    [IO.File]::WriteAllText($codeFile, "one`r`n")
    # a Cyrillic name and a name that is also a git pattern (this script stays ASCII)
    $specialFiles = @((-join [char[]](0x0444, 0x0430, 0x0439, 0x043B)), 'List[1]') | ForEach-Object { Join-Path $projectRoot "Assets/$_.asset" }
    foreach ($file in $specialFiles) { [IO.File]::WriteAllText($file, "a: 1`r`n") }
    Invoke-SnapshotGit add .
    Invoke-SnapshotGit commit -m one
    $before = Get-ProjectSnapshot
    [IO.File]::WriteAllText($settingsFile, "a: 1`nb: 2`n")
    $check = Get-ProjectCheck -Before $before -After (Get-ProjectSnapshot)
    Assert-True ($check.unchanged -and $check.line_ending_only -contains 'Assets/Panel Settings.asset') "Line-ending rewrite counted as a project change: $($check | ConvertTo-Json)"
    [IO.File]::WriteAllText($settingsFile, "a: 1`nb: 3`n")
    $check = Get-ProjectCheck -Before $before -After (Get-ProjectSnapshot)
    Assert-True (-not $check.unchanged -and (Get-ProjectChangeText -Check $check -During 'playtest') -match 'Panel Settings\.asset') "Content change with new line endings missed: $($check | ConvertTo-Json)"
    foreach ($file in $specialFiles) { [IO.File]::WriteAllText($file, "a: 1`n") }
    $check = Get-ProjectCheck -Before $before -After (Get-ProjectSnapshot)
    Assert-True (@($check.line_ending_only).Count -eq 2 -and @($check.changed_files).Count -eq 1) "Line-ending rewrite of special names not recognized: $($check | ConvertTo-Json)"
    foreach ($file in $specialFiles) { [IO.File]::WriteAllText($file, "a: 2`n") }
    $check = Get-ProjectCheck -Before $before -After (Get-ProjectSnapshot)
    Assert-True (@($check.line_ending_only).Count -eq 0 -and @($check.changed_files).Count -eq 3) "Content change of special names missed: $($check | ConvertTo-Json)"
    foreach ($file in $specialFiles) { [IO.File]::WriteAllText($file, "a: 1`r`n") }
    $check = Get-ProjectCheck -Before (Get-ProjectSnapshot) -After $before
    Assert-True (-not $check.unchanged) 'A reverted change was missed'
    [IO.File]::WriteAllText($settingsFile, "a: 1`r`nb: 2`r`n")
    [IO.File]::WriteAllText((Join-Path $projectRoot 'Assets/New.cs'), "new`n")
    Remove-Item -LiteralPath $codeFile
    $check = Get-ProjectCheck -Before $before -After (Get-ProjectSnapshot)
    Assert-True (@($check.changed_files).Count -eq 2) "New and deleted files not reported: $($check | ConvertTo-Json)"
    Write-Output 'Workflow tool regression checks: passed (validation success/rejection/inconclusive/failure/busy/hung/reload/concurrent/reuse; playtest project comparison).'
}
finally {
    if ($null -eq $previousScenario) { Remove-Item Env:TROUGH_WORKFLOW_TEST_SCENARIO -ErrorAction SilentlyContinue }
    else { $env:TROUGH_WORKFLOW_TEST_SCENARIO = $previousScenario }
    $resolvedTestRoot = [IO.Path]::GetFullPath($testRoot)
    $resolvedTemp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
    if ($resolvedTestRoot.StartsWith($resolvedTemp, [StringComparison]::OrdinalIgnoreCase) -and (Split-Path $resolvedTestRoot -Leaf) -like 'trough-workflow-tests-*') {
        Remove-Item -LiteralPath $resolvedTestRoot -Recurse -Force
    }
}
