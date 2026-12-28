[CmdletBinding()]
param()

# Regression checks for diagnostic guidance (ruleGuidance) and member order (MEMBER001).
Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
$validator = Join-Path $PSScriptRoot 'Validate-Architecture.ps1'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$tempParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$fixtureRoot = Join-Path $tempParent ('TroughGame-Diagnostics-' + [guid]::NewGuid().ToString('N'))
$passed = 0

function Assert-True {
    param([bool]$Condition, [string]$Name)
    if (-not $Condition) { throw "Failed: $Name" }
    $script:passed++
    Write-Output ('[PASS] ' + $Name)
}

function Invoke-Validator {
    param([string]$Mode)
    $reportPath = Join-Path $script:fixtureRoot 'report.json'
    $null = & powershell -NoProfile -ExecutionPolicy Bypass -File $script:validator `
        -ProjectRoot $script:project -Mode $Mode -SummaryOnly -OutputPath $reportPath
    return (Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json)
}

function Invoke-FixtureGit {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $null = & git -C $script:project -c user.name=fixture -c user.email=fixture@localhost `
        -c core.autocrlf=false -c commit.gpgsign=false @args 2>&1
    $code = $LASTEXITCODE
    $ErrorActionPreference = $previous
    if ($code -ne 0) { throw "git $args failed in the fixture." }
}

$source = Get-Content -LiteralPath $validator -Raw
$used = @([regex]::Matches($source, "(?:-Rule |Add-Diagnostic '(?:Error|Warning)' )'(?<id>[A-Z]+\d{3})'") |
    ForEach-Object { $_.Groups['id'].Value } | Sort-Object -Unique)
$guided = @{}
foreach ($entry in [regex]::Matches($source, "(?m)^    (?<id>[A-Z]+\d{3}) = @\('(?:[^']|'')+',\r?\n\s+'(?<doc>[^'#]+)#(?<anchor>[^']+)'\)")) {
    $guided[$entry.Groups['id'].Value] = $entry
}
Assert-True ($used.Count -gt 0 -and
    ($used -join ',') -ceq ((@($guided.Keys) | Sort-Object) -join ',')) `
    'Every rule has guidance and no guidance is left over'
$broken = @(foreach ($entry in $guided.Values) {
    $doc = Get-Content -LiteralPath (Join-Path $repository $entry.Groups['doc'].Value)
    $anchors = @($doc | Where-Object { $_ -match '^#+ ' } | ForEach-Object {
        (($_ -replace '^#+ ', '').ToLowerInvariant() -replace '[^\w\- ]', '') -replace ' ', '-' })
    if ($entry.Groups['anchor'].Value -notin $anchors) { $entry.Groups['id'].Value }
})
Assert-True ($broken.Count -eq 0) ('Guidance links to existing sections ' + ($broken -join ', '))

$ordered = @'
        private const int Limit = 1;
        private static readonly int Shared = 2;
        [SerializeField] private int _count;
        private readonly Func<int, int> _map = value => value;

        [Inject]
        private void Construct(int count)
        {
        }

        public int Count => _count;
        public event Action Changed;

        private void Awake()
        {
            var text = "public int Fake;";
        }

        public IReadOnlyList<(int Id, string Name)> GetItems() =>
            null;

        public bool TryGet(
            int id,
            out int value)
        {
            value = id;
            return true;
        }

        protected override void OnInitialize()
        {
        }

        private void Apply()
        {
        }

        private sealed class Entry
        {
            public int Value;
        }
'@
# Expected: the member that the diagnostic names, or '' for no diagnostic.
$cases = @(
    @{ Name = 'OrderedService'; Expected = ''; Body = $ordered }
    @{ Name = 'LateFieldService'; Expected = '_count'
       Body = "        public void Run()`n        {`n        }`n`n        private int _count;" }
    @{ Name = 'LateInjectService'; Expected = 'Construct'
       Body = "        public int Count { get; private set; }`n`n        [Inject]`n        private void Construct(int count)`n        {`n        }" }
    @{ Name = 'LatePublicService'; Expected = 'Run'
       Body = "        protected override void OnInitialize()`n        {`n        }`n`n        public void Run()`n        {`n        }" }
    @{ Name = 'LateConstructorService'; Expected = 'LateConstructorService'
       Body = "        public void Run()`n        {`n        }`n`n        public LateConstructorService(int count)`n        {`n        }" }
    @{ Name = 'NestedFirstService'; Expected = 'Run'
       Body = "        private struct Entry`n        {`n            public int Value;`n        }`n`n        private void Run()`n        {`n        }" }
    @{ Name = 'TupleFieldService'; Expected = ''
       Body = "        private readonly List<(int Id, int Count)> _items = new();`n        private int _count;`n`n        public IReadOnlyList<(int Id, int Count)> Items => _items;`n`n        public void Run()`n        {`n        }" }
    @{ Name = 'GenericMethodService'; Expected = 'GetItems'
       Body = "        private void Apply()`n        {`n        }`n`n        public IReadOnlyList<T> GetItems<T>() where T : class`n        {`n            return null;`n        }" }
    @{ Name = 'UnityCallbackService'; Expected = ''
       Body = "        private void Awake()`n        {`n        }`n`n        private void OnValidate()`n        {`n        }`n`n        private void OnTriggerEnter(Collider other)`n        {`n        }`n`n        public void Run()`n        {`n        }" }
    @{ Name = 'OrdinaryHandlerService'; Expected = ''
       Body = "        public void Run()`n        {`n        }`n`n        private void OnMouseSensitivityChanged(float value)`n        {`n        }`n`n        private void OnTriggerReleased()`n        {`n        }" }
    @{ Name = 'LateCallbackService'; Expected = 'OnApplicationFocus'
       Body = "        public void Run()`n        {`n        }`n`n        private void OnApplicationFocus(bool focused)`n        {`n        }" }
    @{ Name = 'OldDeviationService'; Expected = 'OldRun'
       Body = "        private void OldApply()`n        {`n        }`n`n        public void OldRun()`n        {`n        }" }
    @{ Name = 'OldNeighborService'; Expected = 'OldRun'
       Body = "        private void OldApply()`n        {`n        }`n`n        public void OldRun()`n        {`n        }" }
    @{ Name = 'UnplacedMembersService'; Expected = ''
       Body = "        private void Reset()`n        {`n        }`n`n        public void Run()`n        {`n        }`n`n        internal void Trace()`n        {`n        }`n`n        private int Hidden => 1;`n`n        void IFixture.Handle()`n        {`n        }" }
)

try {
    $project = Join-Path $fixtureRoot 'project'
    $folder = 'Assets/ProjectCore/Contexts/Template/Features/Fixture/Scripts/Managers/Services'
    New-Item -ItemType Directory -Path (Join-Path $project $folder) -Force | Out-Null
    foreach ($case in $cases) {
        Set-Content -LiteralPath (Join-Path $project ($folder + '/' + $case.Name + '.cs')) -Encoding UTF8 `
            -Value ("namespace ProjectCore.Template`n{`n    public sealed class " + $case.Name +
                "`n    {`n" + $case.Body + "`n    }`n}")
    }
    $documents = Join-Path $project 'Assets/ProjectCore/Contexts/Template/Features/Fixture/Assets/UI/UXML'
    New-Item -ItemType Directory -Path $documents -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $documents 'Wrong.uxml') -Value 'fixture'

    $report = Invoke-Validator -Mode 'Report'
    foreach ($case in $cases) {
        $found = @($report.Diagnostics | Where-Object {
            $_.Rule -eq 'MEMBER001' -and $_.Path -like ('*/' + $case.Name + '.cs') })
        $name = if ($found.Count -eq 1) { [regex]::Match($found[0].Message, "^'([^']+)'").Groups[1].Value } else { '' }
        Assert-True ($found.Count -le 1 -and $name -ceq $case.Expected) `
            ("Member order: {0} reports '{1}', expected '{2}'" -f $case.Name, $name, $case.Expected)
    }
    $asset = @($report.Diagnostics | Where-Object Rule -eq 'ASSET003')
    Assert-True ($asset.Count -eq 1 -and $asset[0].Message.Contains('_<Owner>_<Purpose>') -and
        $asset[0].Fix -and $asset[0].Standard) 'A resource name diagnostic states the expected name and the fix'

    # Strict reports member order only when the change against origin/main touches it.
    Invoke-FixtureGit init -q
    Invoke-FixtureGit add -A
    Invoke-FixtureGit commit -q -m base
    Invoke-FixtureGit update-ref refs/remotes/origin/main HEAD
    $services = Join-Path $project $folder
    Add-Content -LiteralPath (Join-Path $services 'LateFieldService.cs') -Value '// changed'
    Copy-Item -LiteralPath (Join-Path $services 'LatePublicService.cs') `
        -Destination (Join-Path $services 'NewFileService.cs')
    $other = Join-Path $project 'Assets/ProjectCore/Contexts/Template/Features/Moved/Scripts/Managers/Services'
    New-Item -ItemType Directory -Path $other -Force | Out-Null
    Move-Item -LiteralPath (Join-Path $services 'LateConstructorService.cs') -Destination $other
    Invoke-FixtureGit add -A
    Invoke-FixtureGit commit -q -m change
    # A new misplaced member below, and a new member above, an old deviation.
    $edits = @(
        @{ File = 'OldDeviationService.cs'; Old = "(?s)(public void OldRun\(\).*?\n        \})"
           New = "`$1`n`n        private int _added;" }
        @{ File = 'OldNeighborService.cs'; Old = "(        public void OldRun)"
           New = "        private void Added()`n        {`n        }`n`n`$1" }
    )
    foreach ($edit in $edits) {
        $path = Join-Path $services $edit.File
        $text = (Get-Content -LiteralPath $path -Raw) -replace $edit.Old, $edit.New
        Set-Content -LiteralPath $path -Value $text -Encoding UTF8
    }
    $strict = @((Invoke-Validator -Mode 'Strict').Diagnostics | Where-Object Rule -eq 'MEMBER001' |
        ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_.Path) + ': ' + $_.Message } | Sort-Object)
    Assert-True ($strict.Count -eq 3) ('Strict skips untouched deviations and moved files: ' + $strict.Count)
    Assert-True ($strict[0] -like "NewFileService: 'Run'*") 'Strict checks a new file as a whole'
    Assert-True ($strict[1] -like "OldDeviationService: '_added'*'OldApply'*") `
        'Strict names a new misplaced member after an old deviation'
    Assert-True ($strict[2] -like "OldNeighborService: 'OldRun'*'Added'*") `
        'Strict names a new member placed too high'
    Write-Output ("Diagnostic regression checks: {0} passed." -f $passed)
} finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        $resolvedRoot = (Resolve-Path -LiteralPath $fixtureRoot).Path
        if (-not $resolvedRoot.StartsWith($tempParent, [StringComparison]::OrdinalIgnoreCase) -or
            (Split-Path -Leaf $resolvedRoot) -notmatch '^TroughGame-Diagnostics-[a-f0-9]{32}$') {
            throw 'Refusing to remove a fixture directory outside the expected temporary location.'
        }
        Remove-Item -LiteralPath $resolvedRoot -Recurse -Force
    }
}
