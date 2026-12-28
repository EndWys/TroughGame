[CmdletBinding()]
param(
    [ValidateSet('Report', 'Strict')]
    [string]$Mode = 'Report',

    [string]$ProjectRoot,

    [string]$OutputPath,

    [switch]$SummaryOnly
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($ProjectRoot)) {
    $ProjectRoot = [System.IO.Path]::GetFullPath(
        (Join-Path $PSScriptRoot '..\..'))
}

$ProjectRoot = (Resolve-Path -LiteralPath $ProjectRoot).Path
$diagnostics = New-Object System.Collections.ArrayList

# What removes the cause of each diagnostic, and the section that owns the rule.
$ruleGuidance = @{
    PATH001 = @('Move the type to Assets/ProjectCore/Shared when it uses only .NET, or to a Template feature when it needs Unity.',
        'docs/ARCHITECTURE_RULES.md#shared')
    PATH002 = @('Decide which context or feature owns the type and move it there; use Shared only for .NET-only primitives.',
        'docs/CONVENTIONS.md#source-layout')
    NS001 = @('Use the flat context namespace. If the expected one looks wrong, the file is in the wrong context: move the file.',
        'docs/ARCHITECTURE_RULES.md#namespace-convention')
    SHARED001 = @('Move the type that needs this dependency to its context, or keep a .NET-only contract in Shared and implement it in the context.',
        'docs/ARCHITECTURE_RULES.md#shared')
    SHARED002 = @('Move the type that needs this API to its context, or keep a .NET-only contract in Shared and implement it in the context.',
        'docs/ARCHITECTURE_RULES.md#shared')
    FEATURE001 = @('Place the feature directly under Features/<Feature> and sort its scripts by category, not by role folder.',
        'docs/CONVENTIONS.md#feature-layout')
    SCRIPT001 = @('Choose the category by what the type does, then move the file with its .meta to <Feature>/Scripts/<Category>.',
        'docs/CONVENTIONS.md#script-categories-and-suffixes')
    SCRIPT002 = @('Choose the listed category that matches what the type does; do not add a new category for one type.',
        'docs/CONVENTIONS.md#script-categories-and-suffixes')
    SCRIPT003 = @('Move the file into the subfolder of its role; the subfolder also defines the type suffix.',
        'docs/CONVENTIONS.md#script-categories-and-suffixes')
    SCRIPT004 = @('Choose the listed subfolder that matches the role of the type and give the type its suffix.',
        'docs/CONVENTIONS.md#script-categories-and-suffixes')
    CONTEXT001 = @('Move the file into a category folder, or into a feature when only that feature uses it.',
        'docs/ARCHITECTURE_RULES.md#context-owned-shared-scripts')
    CONTEXT002 = @('Choose a listed folder by the role of the type, or move the type into the feature that owns it.',
        'docs/ARCHITECTURE_RULES.md#context-owned-shared-scripts')
    CONTEXT003 = @('Move the injected type into the feature that owns it, or pass what it needs from the caller; context-shared scripts stay free of DI.',
        'docs/ARCHITECTURE_RULES.md#context-owned-shared-scripts')
    SUFFIX001 = @('Check the role first: rename the type and file when the folder is right, move the file when the name is right. Do not rename only to pass.',
        'docs/CONVENTIONS.md#script-categories-and-suffixes')
    NAME001 = @('Correct the spelling in the type, file and folder names; keep the .meta file.',
        'docs/CONVENTIONS.md#naming')
    NAME002 = @('Rename the interface to I<Role>.',
        'docs/CONVENTIONS.md#naming')
    NAME003 = @('Rename the class to Base<Role>, or make it concrete and sealed when nothing derives from it.',
        'docs/CONVENTIONS.md#abstract')
    NAME004 = @('Rename the contract to <Name>Mutator.',
        'docs/CONVENTIONS.md#naming')
    ABSTRACT001 = @('Move the concrete type to the category of its role and leave only its contract in Abstract.',
        'docs/CONVENTIONS.md#abstract')
    ABSTRACT002 = @('Move the concrete type to the category of its role and leave only its contract in Abstract.',
        'docs/CONVENTIONS.md#abstract')
    ENUM001 = @('Move the type to the category of its role; Enums holds one enum per file.',
        'docs/CONVENTIONS.md#enums')
    ENUM002 = @('Move the type to the category of its role; Enums holds one enum per file.',
        'docs/CONVENTIONS.md#enums')
    STATIC001 = @('Make the type a static class when it has no state; otherwise move it to Managers or Other by its role.',
        'docs/CONVENTIONS.md#static')
    STATIC002 = @('Make the type a static class when it has no state; otherwise move it to a feature category by its role.',
        'docs/CONVENTIONS.md#static')
    TYPE001 = @('Declare one top-level type in the file, or delete the file with its .meta when it is empty.',
        'docs/CONVENTIONS.md#naming')
    TYPE002 = @('Rename the file with its .meta to the type name, or the type when the file name is right.',
        'docs/CONVENTIONS.md#naming')
    TYPE003 = @('Move every further top-level type to its own file in the folder of its role.',
        'docs/CONVENTIONS.md#naming')
    TYPE004 = @('Qualify the base type with its namespace or add a using alias.',
        'docs/CONVENTIONS.md#naming')
    MANAGER001 = @('Move the logic to a plain class bound by DI and leave the Unity part in a Component that calls it.',
        'docs/CONVENTIONS.md#managers')
    VIEW001 = @('Move a plain class to Managers or Other by its role; keep only MonoBehaviour and VisualElement types in Components.',
        'docs/CONVENTIONS.md#components')
    VIEW002 = @('Move a plain class to Managers or Other by its role; keep only MonoBehaviour and VisualElement types in Components.',
        'docs/CONVENTIONS.md#components')
    DI001 = @('Bind the type in the installer of its feature with the intended lifetime. When a factory creates it on purpose, name that factory in the result.',
        'docs/ARCHITECTURE_RULES.md#dependency-injection')
    INIT001 = @('Move the startup work to the feature initializer run by FeatureInitializationFlow; keep only local component setup in the callback.',
        'docs/ARCHITECTURE_RULES.md#initialization-flow')
    INIT002 = @('Return UniTask and await it from the owning flow; observe a fire-and-forget call at its root with error handling.',
        'docs/ARCHITECTURE_RULES.md#initialization-flow')
    INIT003 = @('Register the feature in its installer with AddFeatureFromComponent<TFeature>() or through a serialized group reference.',
        'docs/ARCHITECTURE_RULES.md#feature-groups')
    TEST001 = @('Move the fixture to Tests/Editor or Tests/Play of the context that owns the tested code.',
        'docs/CONVENTIONS.md#tests')
    MEMBER001 = @('Move the members this change added or edited; leave the rest of an old file as it is.',
        'docs/CONVENTIONS.md#member-order')
    ASSET001 = @('Let the Editor import the resource and commit the .meta it creates; never write a .meta by hand.',
        'docs/CONVENTIONS.md#unity-resource-naming')
    ASSET002 = @('Move the resource in the Editor to the Assets folder of the feature or context that owns it.',
        'docs/CONVENTIONS.md#unity-resource-naming')
    ASSET003 = @('Rename the resource in the Editor so that its references stay valid.',
        'docs/CONVENTIONS.md#unity-resource-naming')
    ASSET004 = @('Move the resource in the Editor to the expected folder of the same owner; a SceneDefinition stays beside its scene.',
        'docs/CONVENTIONS.md#unity-resource-naming')
    ASSET005 = @('Rename the config when it is in the right context, or move it to the context named in it.',
        'docs/CONVENTIONS.md#unity-resource-naming')
    ASSET006 = @('Delete the empty folder with its .meta, unless this change is about to fill it.',
        'docs/CONVENTIONS.md#unity-resource-naming')
    ASSET007 = @('Change the first part of menuName after SO/ to the expected context.',
        'docs/CONVENTIONS.md#unity-resource-naming')
}

function Add-Diagnostic {
    param(
        [string]$Severity,
        [string]$Rule,
        [string]$Path,
        [int]$Line,
        [string]$Message
    )

    $guidance = $script:ruleGuidance[$Rule]
    if ($null -eq $guidance) { throw "Rule '$Rule' has no entry in ruleGuidance." }

    [void]$script:diagnostics.Add([pscustomobject][ordered]@{
        Severity = $Severity
        Rule = $Rule
        Path = $Path
        Line = $Line
        Message = $Message
        Fix = $guidance[0]
        Standard = $guidance[1]
    })
}

function Get-RelativePath {
    param([string]$FullName)

    return $FullName.Substring($script:ProjectRoot.Length).
        TrimStart([char]'\', [char]'/').Replace('\', '/')
}

function Get-LineNumber {
    param(
        [string]$Text,
        [int]$Index
    )

    if ($Index -le 0) {
        return 1
    }

    return ([regex]::Matches($Text.Substring(0, $Index), "`n").Count + 1)
}

function Split-TypeList {
    param([string]$Text)

    # Commas inside generic arguments do not separate base types.
    $depth = 0
    $start = 0
    for ($index = 0; $index -lt $Text.Length; $index++) {
        if ($Text[$index] -in @('<', '(')) { $depth++ }
        elseif ($Text[$index] -in @('>', ')')) { $depth-- }
        elseif ($Text[$index] -eq ',' -and $depth -eq 0) {
            $Text.Substring($start, $index - $start).Trim()
            $start = $index + 1
        }
    }
    if ($start -lt $Text.Length) {
        $Text.Substring($start).Trim()
    }
}

function Get-TypeReference {
    param([string]$Text)

    $value = $Text.Trim()
    $genericStart = $value.IndexOf('<')
    $arity = 0
    $name = $value
    if ($genericStart -ge 0) {
        $name = $value.Substring(0, $genericStart).Trim()
        $arguments = $value.Substring($genericStart + 1)
        if ($arguments.EndsWith('>')) {
            $arguments = $arguments.Substring(0, $arguments.Length - 1)
        }
        $arity = @(Split-TypeList -Text $arguments).Count
    }
    return [pscustomobject]@{ Name = $name; Arity = $arity; Text = $value }
}

function Get-TypeIdentity {
    param([string]$Name, [int]$Arity)

    return ('{0}#{1}' -f $Name, $Arity)
}

function Get-TypeInfo {
    param([string]$Text)

    $namespaceMatch = [regex]::Match(
        $Text,
        '(?m)^\s*namespace\s+(?<name>[A-Za-z_][A-Za-z0-9_\.]*)\s*[;{]')

    $typePattern = '(?m)^[ \t]{0,4}(?<mods>(?:(?:public|internal|private|protected|abstract|sealed|static|partial|readonly)\s+)*)' +
        '(?<kind>class|interface|struct|enum|record(?:\s+class|\s+struct)?)\s+' +
        '(?<name>[A-Za-z_][A-Za-z0-9_]*)(?<generic>\s*<[^{};]+?>)?' +
        '(?:\s*:\s*(?<bases>[^{;]+))?'

    $typeMatches = [regex]::Matches($Text, $typePattern)
    $primary = $null
    $namespace = if ($namespaceMatch.Success) { $namespaceMatch.Groups['name'].Value } else { '' }
    $usings = @()
    $aliases = @{}
    $usingMatches = [regex]::Matches($Text,
        '(?m)^\s*using\s+(?:(?<alias>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*)?(?<name>(?:global::)?[A-Za-z_][A-Za-z0-9_\.]*)\s*;')
    foreach ($usingMatch in $usingMatches) {
        $usedName = $usingMatch.Groups['name'].Value
        if ($usingMatch.Groups['alias'].Success) {
            $aliases[$usingMatch.Groups['alias'].Value] = $usedName
        } else {
            $usings += $usedName -replace '^global::', ''
        }
    }

    if ($typeMatches.Count -gt 0) {
        $match = $typeMatches[0]
        $baseReferences = @()
        if ($match.Groups['bases'].Success) {
            $baseText = $match.Groups['bases'].Value -replace '(?s)\s+where\s+.*$', ''
            $baseReferences = @(Split-TypeList -Text $baseText | ForEach-Object {
                Get-TypeReference -Text $_
            })
        }

        $declaration = Get-TypeReference -Text ($match.Groups['name'].Value + $match.Groups['generic'].Value)
        $fullName = if ($namespace) { $namespace + '.' + $declaration.Name } else { $declaration.Name }
        $primary = [pscustomobject]@{
            Name = $match.Groups['name'].Value
            Namespace = $namespace
            Identity = Get-TypeIdentity -Name $fullName -Arity $declaration.Arity
            Usings = $usings
            Aliases = $aliases
            Path = $null
            Kind = $match.Groups['kind'].Value
            Modifiers = $match.Groups['mods'].Value.Trim()
            # Short names remain available for the existing feature-registration heuristic.
            Bases = @($baseReferences | ForEach-Object { ($_.Name -split '\.')[-1] })
            BaseReferences = $baseReferences
            IsGeneric = $match.Groups['generic'].Success
            Line = Get-LineNumber -Text $Text -Index $match.Index
        }
    }

    return [pscustomobject]@{
        Namespace = if ($namespaceMatch.Success) {
            $namespaceMatch.Groups['name'].Value
        } else {
            $null
        }
        NamespaceLine = if ($namespaceMatch.Success) {
            Get-LineNumber -Text $Text -Index $namespaceMatch.Index
        } else {
            1
        }
        PrimaryType = $primary
        TopLevelTypeCount = $typeMatches.Count
    }
}

function Test-EndsWithAny {
    param(
        [string]$Name,
        [string[]]$Suffixes
    )

    foreach ($suffix in $Suffixes) {
        if ($Name.EndsWith($suffix, [System.StringComparison]::Ordinal)) {
            return $true
        }
    }

    return $false
}

function Add-SuffixDiagnostic {
    param(
        [pscustomobject]$FileRecord,
        [string[]]$Suffixes,
        [string]$Folder
    )

    $name = $FileRecord.BaseName
    if ($null -ne $FileRecord.TypeInfo.PrimaryType -and
        $FileRecord.TypeInfo.PrimaryType.IsGeneric -and
        $name -eq ($FileRecord.TypeInfo.PrimaryType.Name + 'T')) {
        $name = $FileRecord.TypeInfo.PrimaryType.Name
    }

    if (-not (Test-EndsWithAny -Name $name -Suffixes $Suffixes)) {
        $line = if ($null -ne $FileRecord.TypeInfo.PrimaryType) {
            $FileRecord.TypeInfo.PrimaryType.Line
        } else {
            1
        }
        Add-Diagnostic -Severity 'Error' -Rule 'SUFFIX001' `
            -Path $FileRecord.RelativePath -Line $line `
            -Message ("Folder '{0}' accepts only suffixes: {1}." -f `
                $Folder, ($Suffixes -join ', '))
    }
}

function Test-KnownTypeIdentity {
    param([string]$Identity)

    return ($script:typeMap.ContainsKey($Identity) -or $Identity -in @(
        'UnityEngine.MonoBehaviour#0', 'Fusion.NetworkBehaviour#0',
        'UnityEngine.UIElements.VisualElement#0'))
}

function Resolve-BaseTypeIdentity {
    param(
        [pscustomobject]$Reference,
        [pscustomobject]$DeclaringType
    )

    $cacheKey = $DeclaringType.Path + '|' + $Reference.Text
    if ($script:typeResolutionCache.ContainsKey($cacheKey)) {
        return $script:typeResolutionCache[$cacheKey]
    }

    $name = $Reference.Name
    $absolute = $name.StartsWith('global::')
    $name = $name -replace '^global::', ''
    $firstSegment = ($name -split '\.')[0]
    if (-not $absolute -and $DeclaringType.Aliases.ContainsKey($firstSegment)) {
        $name = ($DeclaringType.Aliases[$firstSegment] -replace '^global::', '') +
            $name.Substring($firstSegment.Length)
        $absolute = $true
    }

    $resolved = $null
    # Search the declaring namespace and its parents before file-level imports.
    $scope = if ($absolute) { '' } else { $DeclaringType.Namespace }
    while ($true) {
        $candidate = if ($scope) { $scope + '.' + $name } else { $name }
        $identity = Get-TypeIdentity -Name $candidate -Arity $Reference.Arity
        if (Test-KnownTypeIdentity -Identity $identity) {
            $resolved = $identity
            break
        }
        if (-not $scope) { break }
        $lastDot = $scope.LastIndexOf('.')
        $scope = if ($lastDot -ge 0) { $scope.Substring(0, $lastDot) } else { '' }
    }

    if (-not $absolute -and $null -eq $resolved) {
        $candidates = @($DeclaringType.Usings | ForEach-Object {
            $identity = Get-TypeIdentity -Name ($_ + '.' + $name) -Arity $Reference.Arity
            if (Test-KnownTypeIdentity -Identity $identity) { $identity }
        } | Sort-Object -Unique)
        if ($candidates.Count -eq 1) {
            $resolved = $candidates[0]
        } elseif ($candidates.Count -gt 1) {
            Add-Diagnostic -Severity 'Error' -Rule 'TYPE004' `
                -Path $DeclaringType.Path -Line $DeclaringType.Line `
                -Message ("Base type '{0}' is ambiguous between: {1}. Qualify the name or use an alias." -f `
                    $Reference.Text, ($candidates -join ', '))
        }
    }

    $script:typeResolutionCache[$cacheKey] = $resolved
    return $resolved
}

function Test-InheritsKnownType {
    param(
        [string]$Identity,
        [string[]]$Roots,
        [hashtable]$Visited
    )

    if ([string]::IsNullOrWhiteSpace($Identity) -or $Visited.ContainsKey($Identity)) {
        return $false
    }
    $Visited[$Identity] = $true
    if (-not $script:typeMap.ContainsKey($Identity)) {
        return ($Identity -in $Roots)
    }
    foreach ($type in $script:typeMap[$Identity]) {
        foreach ($reference in $type.BaseReferences) {
            $baseIdentity = Resolve-BaseTypeIdentity -Reference $reference -DeclaringType $type
            if (Test-InheritsKnownType -Identity $baseIdentity -Roots $Roots -Visited $Visited) {
                return $true
            }
        }
    }
    return $false
}

function Test-IsMonoBehaviourType {
    param(
        [string]$Identity,
        [hashtable]$Visited
    )

    return (Test-InheritsKnownType -Identity $Identity -Visited $Visited `
        -Roots @('UnityEngine.MonoBehaviour#0', 'Fusion.NetworkBehaviour#0'))
}

function Test-IsViewType {
    param(
        [string]$Identity,
        [hashtable]$Visited
    )

    return (Test-InheritsKnownType -Identity $Identity -Visited $Visited `
        -Roots @('UnityEngine.MonoBehaviour#0', 'Fusion.NetworkBehaviour#0',
            'UnityEngine.UIElements.VisualElement#0'))
}

function Test-StaticClass {
    param([pscustomobject]$TypeInfo)

    if ($null -eq $TypeInfo.PrimaryType) {
        return $false
    }

    return ($TypeInfo.PrimaryType.Kind -eq 'class' -and
        $TypeInfo.PrimaryType.Modifiers -match '(^|\s)static($|\s)')
}

function Test-ComponentScriptPath {
    param([pscustomobject]$FileRecord, [string[]]$Segments, [string]$Rule)
    $roles = @{
        Navigation = @('NavigationView'); Popups = @('PopupView'); Screens = @('ScreenView')
        StateMachines = @('StateMachine'); States = @('State'); Widgets = @('WidgetView')
        Handlers = @('Handler'); Networking = @('Component')
    }
    $suffixes = @('Component')
    if ($Segments.Count -gt 2) {
        if (-not $roles.ContainsKey($Segments[1])) {
            Add-Diagnostic -Severity 'Error' -Rule 'SCRIPT004' -Path $FileRecord.RelativePath -Line 1 `
                -Message ("Unsupported Components subfolder '{0}'; allowed: {1}." -f `
                    $Segments[1], (@($roles.Keys | Sort-Object) -join ', '))
            return
        }
        $suffixes = $roles[$Segments[1]]
    }
    Add-SuffixDiagnostic -FileRecord $FileRecord -Suffixes $suffixes -Folder 'Scripts/Components'
    $primary = $FileRecord.TypeInfo.PrimaryType
    if ($null -ne $primary -and -not (Test-IsViewType -Identity $primary.Identity -Visited @{})) {
        Add-Diagnostic -Severity 'Error' -Rule $Rule -Path $FileRecord.RelativePath -Line $primary.Line `
            -Message 'Components must inherit from MonoBehaviour or VisualElement.'
    }
}

function Test-FeatureScriptPath {
    param([pscustomobject]$FileRecord)

    $match = [regex]::Match(
        $FileRecord.RelativePath,
        '^Assets/ProjectCore/Contexts/(?<context>[^/]+)/Features/(?<rest>.+)$')

    if (-not $match.Success) {
        return $false
    }

    $segments = @($match.Groups['rest'].Value.Split('/'))
    $legacyRoleFolders = @('Modules', 'Implementations', 'Infrastructure', 'Bridges')

    if ($segments.Count -ge 3 -and $segments[0] -in $legacyRoleFolders -and
        $segments[1] -ne 'Scripts') {
        Add-Diagnostic -Severity 'Error' -Rule 'FEATURE001' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message 'Feature role folders are obsolete; use Features/<Feature>/Scripts/<Category>.'
        return $true
    }

    if ($segments.Count -lt 3 -or $segments[1] -ne 'Scripts') {
        Add-Diagnostic -Severity 'Error' -Rule 'SCRIPT001' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message 'Feature C# files must be placed under <Feature>/Scripts/<Category>.'
        return $true
    }

    $scriptSegments = @($segments[2..($segments.Count - 1)])
    $category = $scriptSegments[0]
    if ($category -eq 'Tests') {
        Add-Diagnostic -Severity 'Error' -Rule 'TEST001' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message 'Feature tests must be moved to Contexts/<Context>/Tests/Editor or Tests/Play.'
        return $true
    }

    $allowedRoots = @(
        'Abstract', 'DataHolders', 'Enums', 'Init', 'Managers', 'Navigation',
        'Other', 'Static', 'Components')

    if ($category -notin $allowedRoots) {
        Add-Diagnostic -Severity 'Error' -Rule 'SCRIPT002' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message ("Unsupported Scripts category '{0}'; allowed: {1}." -f `
                $category, ($allowedRoots -join ', '))
        return $true
    }

    $primary = $FileRecord.TypeInfo.PrimaryType
    if ($null -eq $primary) {
        return $true
    }

    if ($category -eq 'Components') {
        Test-ComponentScriptPath -FileRecord $FileRecord -Segments $scriptSegments -Rule 'VIEW001'
        return $true
    }

    if ($category -eq 'Abstract') {
        $isInterface = $primary.Kind -eq 'interface'
        $isAbstract = $primary.Kind -eq 'class' -and
            $primary.Modifiers -match '(^|\s)abstract($|\s)'

        if (-not $isInterface -and -not $isAbstract) {
            Add-Diagnostic -Severity 'Error' -Rule 'ABSTRACT001' `
                -Path $FileRecord.RelativePath -Line $primary.Line `
                -Message 'Abstract contains only interfaces and abstract classes.'
        }

        if ($isInterface -and -not $primary.Name.StartsWith('I')) {
            Add-Diagnostic -Severity 'Error' -Rule 'NAME002' `
                -Path $FileRecord.RelativePath -Line $primary.Line `
                -Message 'Interface names must start with I.'
        }

        return $true
    }

    if ($category -eq 'Enums') {
        if ($primary.Kind -ne 'enum') {
            Add-Diagnostic -Severity 'Error' -Rule 'ENUM001' `
                -Path $FileRecord.RelativePath -Line $primary.Line `
                -Message 'Enums contains only enum declarations.'
        }
        return $true
    }

    if ($category -eq 'Init') {
        Add-SuffixDiagnostic -FileRecord $FileRecord `
            -Suffixes @('FeatureGroup', 'Feature', 'Installer', 'Initializer', 'EntryPoint') `
            -Folder 'Init'
        return $true
    }

    if ($scriptSegments.Count -lt 2) {
        Add-Diagnostic -Severity 'Error' -Rule 'SCRIPT003' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message ("Category root '{0}' cannot contain C# files directly." -f $category)
        return $true
    }

    $subfolder = $scriptSegments[1]
    $suffixMaps = @{
        DataHolders = @{
            Attributes = @('Attribute')
            Configs = @('Config')
            Data = @('Data')
            Definitions = @('Definition')
            Descriptors = @('Descriptor')
            DTOs = @('DTO')
            Models = @('Model')
            Payloads = @('Payload')
            Settings = @('Settings')
        }
        Managers = @{
            Accumulators = @('Accumulator')
            Controllers = @('Controller')
            Coordinators = @('Coordinator')
            Factories = @('Factory')
            Flows = @('Flow')
            Handlers = @('Handler')
            Mediators = @('Mediator')
            Providers = @('Provider')
            Registries = @('Registry')
            Repositories = @('Repository')
            Serializers = @('Serializer')
            Services = @('Service')
            Storages = @('Storage')
            Spawners = @('Spawner')
            Systems = @('System')
        }
        Other = @{
            Adapters = @('Adapter')
            Builders = @('Builder')
            Commands = @('Command')
            Converters = @('Converter')
            Decorators = @('Decorator')
            Editor = @('Editor', 'EditorWindow', 'AttributeDrawer')
            Mappers = @('Mapper')
            Processors = @('Processor')
            StateMachines = @('StateMachine')
            States = @('State')
            Strategies = @('Strategy')
            ViewModels = @('ViewModel')
            Presenters = @('Presenter')
        }
        Static = @{
            Constants = @('Constants', 'Keys', 'Defaults')
            Errors = @('Errors')
            Extensions = @('Extensions')
            Utilities = @('Utility')
            Validation = @('Validation')
        }
    }

    if (-not $suffixMaps.ContainsKey($category) -or
        -not $suffixMaps[$category].ContainsKey($subfolder)) {
        $allowedSubfolders = if ($suffixMaps.ContainsKey($category)) {
            @($suffixMaps[$category].Keys | Sort-Object) -join ', '
        } else {
            'none'
        }
        Add-Diagnostic -Severity 'Error' -Rule 'SCRIPT004' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message ("Unsupported {0} subfolder '{1}'; allowed: {2}." -f `
                $category, $subfolder, $allowedSubfolders)
        return $true
    }

    Add-SuffixDiagnostic -FileRecord $FileRecord `
        -Suffixes $suffixMaps[$category][$subfolder] -Folder ("{0}/{1}" -f $category, $subfolder)

    if ($category -eq 'Static' -and -not (Test-StaticClass -TypeInfo $FileRecord.TypeInfo)) {
        Add-Diagnostic -Severity 'Error' -Rule 'STATIC001' `
            -Path $FileRecord.RelativePath -Line $primary.Line `
            -Message 'Every production type under Static must be declared as a static class.'
    }

    if ($category -eq 'Managers') {
        if (Test-IsMonoBehaviourType -Identity $primary.Identity -Visited @{}) {
            Add-Diagnostic -Severity 'Error' -Rule 'MANAGER001' `
                -Path $FileRecord.RelativePath -Line $primary.Line `
                -Message 'Managers must not inherit from MonoBehaviour.'
        }

        $typeNamePattern = [regex]::Escape($primary.Name)
        $directBindingPattern = '(?s)' + $typeNamePattern + '.{0,500}?\.AsSingle\s*\('
        $baseFeatureBindingPattern = '(?s)Bind(?:Interfaces(?:AndSelf)?)?(?:FromComponentInHierarchy)?AsSingle\s*<[^>]*\b' + $typeNamePattern + '\b[^>]*>'
        $cachedGenericBindingPattern = '(?s)\.To\s*\(\s*typeof\s*\(\s*' + $typeNamePattern + '<>\s*\)\s*\).{0,100}?\.AsCached\s*\('

        if (-not [regex]::IsMatch($script:allSourceText, $directBindingPattern) -and
            -not [regex]::IsMatch($script:allSourceText, $baseFeatureBindingPattern) -and
            -not [regex]::IsMatch($script:allSourceText, $cachedGenericBindingPattern)) {
            Add-Diagnostic -Severity 'Warning' -Rule 'DI001' `
                -Path $FileRecord.RelativePath -Line $primary.Line `
                -Message 'Manager type was not found in a nearby AsSingle or Feature binding. Verify its DI lifetime.'
        }
    }


    return $true
}

function Test-ContextSharedScriptPath {
    param([pscustomobject]$FileRecord)

    $match = [regex]::Match(
        $FileRecord.RelativePath,
        '^Assets/ProjectCore/Contexts/(?<context>[^/]+)/Scripts/(?<rest>.+)$')

    if (-not $match.Success) {
        return $false
    }

    $segments = @($match.Groups['rest'].Value.Split('/'))
    if ($segments.Count -lt 2) {
        Add-Diagnostic -Severity 'Error' -Rule 'CONTEXT001' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message 'Context Scripts files must be placed under a semantic category folder.'
        return $true
    }

    $category = $segments[0]
    $primary = $FileRecord.TypeInfo.PrimaryType
    $staticSuffixes = @{
        Constants = @('Constants', 'Keys', 'Defaults')
        Errors = @('Errors')
        Extensions = @('Extensions')
        Utilities = @('Utility')
        Validation = @('Validation')
    }

    if ($category -eq 'Components') {
        Test-ComponentScriptPath -FileRecord $FileRecord -Segments $segments -Rule 'VIEW002'
        if ($FileRecord.Text -match '(?m)^\s*using\s+Zenject\s*;|\[\s*Inject\s*\]|\bDiContainer\b|\.Bind(?:Interfaces|InterfacesAndSelf|InterfacesTo)?\s*[<(]') {
            Add-Diagnostic -Severity 'Error' -Rule 'CONTEXT003' -Path $FileRecord.RelativePath -Line 1 `
                -Message 'Context-shared components must not participate in DI.'
        }
        return $true
    }

    if ($category -eq 'Initialization') {
        if ($segments.Count -lt 3) {
            Add-Diagnostic -Severity 'Error' -Rule 'CONTEXT002' `
                -Path $FileRecord.RelativePath -Line 1 `
                -Message 'Context Scripts/Initialization requires a semantic subfolder.'
            return $true
        }

        $subfolder = $segments[1]
        if ($subfolder -eq 'Abstract') {
            if ($null -ne $primary) {
                $isInterface = $primary.Kind -eq 'interface'
                $isAbstract = $primary.Kind -eq 'class' -and
                    $primary.Modifiers -match '(^|\s)abstract($|\s)'

                if (-not $isInterface -and -not $isAbstract) {
                    Add-Diagnostic -Severity 'Error' -Rule 'ABSTRACT002' `
                        -Path $FileRecord.RelativePath -Line $primary.Line `
                        -Message 'Context Scripts/Initialization/Abstract contains only interfaces and abstract classes.'
                }
            }
        } elseif ($subfolder -eq 'Init') {
            Add-SuffixDiagnostic -FileRecord $FileRecord `
                -Suffixes @('FeatureGroup', 'Feature', 'Installer', 'Initializer', 'EntryPoint') `
                -Folder 'Context/Scripts/Initialization/Init'
        } elseif ($subfolder -eq 'Managers' -and $segments[2] -eq 'Flows') {
            Add-SuffixDiagnostic -FileRecord $FileRecord `
                -Suffixes @('Flow') -Folder 'Context/Scripts/Initialization/Managers/Flows'
        } elseif ($subfolder -eq 'Other' -and $segments[2] -eq 'Adapters') {
            Add-SuffixDiagnostic -FileRecord $FileRecord `
                -Suffixes @('Adapter') -Folder 'Context/Scripts/Initialization/Other/Adapters'
        } else {
            Add-Diagnostic -Severity 'Error' -Rule 'CONTEXT002' `
                -Path $FileRecord.RelativePath -Line 1 `
                -Message ("Unsupported Context Scripts/Initialization subfolder '{0}'; allowed: Abstract, Init, Managers/Flows, Other/Adapters." -f $subfolder)
        }

        return $true
    }

    if ($staticSuffixes.ContainsKey($category)) {
        Add-SuffixDiagnostic -FileRecord $FileRecord `
            -Suffixes $staticSuffixes[$category] -Folder ("Context/Scripts/{0}" -f $category)

        if (-not (Test-StaticClass -TypeInfo $FileRecord.TypeInfo)) {
            $line = if ($null -ne $FileRecord.TypeInfo.PrimaryType) {
                $FileRecord.TypeInfo.PrimaryType.Line
            } else {
                1
            }
            Add-Diagnostic -Severity 'Error' -Rule 'STATIC002' `
                -Path $FileRecord.RelativePath -Line $line `
                -Message ("Shared context category '{0}' contains only static classes." -f $category)
        }
        return $true
    }

    if ($category -eq 'Init') {
        Add-SuffixDiagnostic -FileRecord $FileRecord `
            -Suffixes @('FeatureGroup', 'Feature', 'Installer', 'Initializer', 'EntryPoint') `
            -Folder 'Context/Scripts/Init'
        return $true
    }

    if ($category -eq 'Abstract') {
        if ($null -ne $primary) {
            $isInterface = $primary.Kind -eq 'interface'
            $isAbstract = $primary.Kind -eq 'class' -and
                $primary.Modifiers -match '(^|\s)abstract($|\s)'

            if (-not $isInterface -and -not $isAbstract) {
                Add-Diagnostic -Severity 'Error' -Rule 'ABSTRACT002' `
                    -Path $FileRecord.RelativePath -Line $primary.Line `
                    -Message 'Context Scripts/Abstract contains only interfaces and abstract classes.'
            }

            if ($isInterface -and -not $primary.Name.StartsWith('I')) {
                Add-Diagnostic -Severity 'Error' -Rule 'NAME002' `
                    -Path $FileRecord.RelativePath -Line $primary.Line `
                    -Message 'Interface names must start with I.'
            }

        }
    } elseif ($category -eq 'Enums') {
        if ($null -ne $primary -and $primary.Kind -ne 'enum') {
            Add-Diagnostic -Severity 'Error' -Rule 'ENUM002' `
                -Path $FileRecord.RelativePath -Line $primary.Line `
                -Message 'Context Scripts/Enums contains only enum declarations.'
        }
    } elseif ($category -eq 'Navigation') {
        Add-SuffixDiagnostic -FileRecord $FileRecord `
            -Suffixes @('Scene', 'SceneDefinition') -Folder 'Context/Scripts/Navigation'
    } elseif ($category -in @('DataHolders', 'Other', 'Tests')) {
        if ($segments.Count -lt 3) {
            Add-Diagnostic -Severity 'Error' -Rule 'CONTEXT002' `
                -Path $FileRecord.RelativePath -Line 1 `
                -Message ("Context Scripts/{0} requires a documented subfolder." -f $category)
            return $true
        }

        $subfolder = $segments[1]
        $contextSuffixMaps = @{
            DataHolders = @{
                Attributes = @('Attribute')
                Configs = @('Config')
                Data = @('Data')
                Definitions = @('Definition')
                DTOs = @('DTO')
                Models = @('Model')
                Payloads = @('Payload')
            }
            Other = @{
                Editor = @('Editor', 'EditorWindow', 'AttributeDrawer')
                Adapters = @('Adapter')
                Builders = @('Builder')
                Commands = @('Command')
                Converters = @('Converter')
                Decorators = @('Decorator')
                Mappers = @('Mapper')
                Processors = @('Processor')
                StateMachines = @('StateMachine')
                States = @('State')
                Strategies = @('Strategy')
                ViewModels = @('ViewModel')
                Presenters = @('Presenter')
            }

        }

        if ($category -eq 'Tests') {
            if ($subfolder -notin @('Editor', 'Play') -or $segments.Count -gt 3) {
                Add-Diagnostic -Severity 'Error' -Rule 'TEST001' `
                    -Path $FileRecord.RelativePath -Line 1 `
                    -Message 'Context tests must be placed directly under Tests/Editor or Tests/Play.'
            }
            Add-SuffixDiagnostic -FileRecord $FileRecord -Suffixes @('Tests') -Folder 'Context/Tests'
        } elseif (-not $contextSuffixMaps[$category].ContainsKey($subfolder)) {
            Add-Diagnostic -Severity 'Error' -Rule 'CONTEXT002' `
                -Path $FileRecord.RelativePath -Line 1 `
                -Message ("Unsupported Context Scripts/{0} subfolder '{1}'; allowed: {2}." -f `
                    $category, $subfolder, (@($contextSuffixMaps[$category].Keys | Sort-Object) -join ', '))
        } else {
            Add-SuffixDiagnostic -FileRecord $FileRecord `
                -Suffixes $contextSuffixMaps[$category][$subfolder] `
                -Folder ("Context/Scripts/{0}/{1}" -f $category, $subfolder)

        }
    } else {
        Add-Diagnostic -Severity 'Error' -Rule 'CONTEXT002' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message ("Unsupported Context Scripts category '{0}'; allowed: Abstract, Components, Constants, DataHolders, Enums, Errors, Extensions, Init, Initialization, Navigation, Other, Utilities, Validation." -f $category)
        return $true
    }

    if ($category -notin @('Init', 'Initialization') -and $FileRecord.Text -match
        '(?m)^\s*using\s+Zenject\s*;|\[\s*Inject\s*\]|\bDiContainer\b|\.Bind(?:Interfaces|InterfacesAndSelf|InterfacesTo)?\s*[<(]') {
        Add-Diagnostic -Severity 'Error' -Rule 'CONTEXT003' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message 'Context-shared scripts outside Init must not participate in DI.'
    }

    return $true
}

function Test-ContextTestPath {
    param([pscustomobject]$FileRecord)

    $match = [regex]::Match(
        $FileRecord.RelativePath,
        '^Assets/ProjectCore/Contexts/(?<context>[^/]+)/Tests/(?<rest>.+)$')

    if (-not $match.Success) {
        return $false
    }

    $segments = @($match.Groups['rest'].Value.Split('/'))
    if ($segments.Count -ne 2 -or $segments[0] -notin @('Editor', 'Play')) {
        Add-Diagnostic -Severity 'Error' -Rule 'TEST001' `
            -Path $FileRecord.RelativePath -Line 1 `
            -Message 'Context tests must be placed directly under Tests/Editor or Tests/Play.'
    }

    Add-SuffixDiagnostic -FileRecord $FileRecord -Suffixes @('Tests') -Folder 'Context/Tests'
    return $true
}

function Get-ChangedLine {
    # Path -> set of lines added against origin/main ($null: a new file, every line).
    # Returns $null when Git cannot tell.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $git = @('-c', 'safe.directory=*', '-c', 'core.quotepath=off', '-C', $script:ProjectRoot)
        $top = & git @git rev-parse --show-toplevel 2>$null
        if ($LASTEXITCODE -ne 0 -or
            [IO.Path]::GetFullPath($top).TrimEnd('\') -ne $script:ProjectRoot.TrimEnd('\')) { return $null }
        $base = & git @git merge-base origin/main HEAD 2>$null
        if ($LASTEXITCODE -ne 0) { return $null }
        $changed = @{}
        $path = $null
        foreach ($line in @(& git @git diff -U0 -M --no-color --no-ext-diff `
                --src-prefix=a/ --dst-prefix=b/ $base -- '*.cs' 2>$null)) {
            if ($line -match '^\+\+\+ (?:b/(?<path>.+?)|/dev/null)\t?$') {
                $path = $Matches['path']
                if ($null -ne $path) { $changed[$path] = @{} }
            } elseif ($null -ne $path -and
                $line -match '^@@ -\S+ \+(?<start>\d+)(?:,(?<count>\d+))? @@') {
                $start = [int]$Matches['start']
                $count = if ($null -ne $Matches['count']) { [int]$Matches['count'] } else { 1 }
                for ($number = $start; $number -lt $start + $count; $number++) {
                    $changed[$path][$number] = $true
                }
            }
        }
        if ($LASTEXITCODE -ne 0) { return $null }
        foreach ($path in @(& git @git ls-files --others --exclude-standard -- '*.cs' 2>$null)) {
            $changed[$path] = $null
        }
        return $changed
    } catch {
        return $null
    } finally {
        $ErrorActionPreference = $previous
    }
}

$memberOrderNames = @{
    1 = 'constant or static field'; 2 = 'instance field'
    3 = 'constructor or injection method'; 4 = 'public property or event'
    5 = 'Unity lifecycle method'; 6 = 'public method'; 7 = 'protected method'
    8 = 'private method'; 9 = 'nested type'
}
# Exact names: an ordinary handler may start like a Unity callback.
$unityCallbackPattern = '^(?:Awake|Start|Update|FixedUpdate|LateUpdate|' +
    'On(?:Enable|Disable|Destroy|Validate|GUI|BecameVisible|BecameInvisible|' +
    'Application(?:Focus|Pause|Quit)|(?:Trigger|Collision)(?:Enter|Stay|Exit)(?:2D)?|' +
    'Mouse(?:Down|Up|UpAsButton|Enter|Exit|Over|Drag)|DrawGizmos(?:Selected)?|' +
    'Animator(?:Move|IK)|Particle(?:Collision|Trigger|SystemStopped)))$'
$memberPattern = [regex]('^(?<mods>(?:(?:public|private|protected|internal|static|readonly|const|abstract|' +
    'sealed|override|virtual|async|new|extern|partial|unsafe|volatile|event)\s+)+)(?<rest>.*)$')

function Get-MemberOrderRank {
    # 0 means that the documented order does not place this member.
    param([string]$Declaration, [string]$TypeName, [bool]$Injected)

    $match = $script:memberPattern.Match($Declaration)
    if (-not $match.Success) { return 0, '' }
    $mods = @($match.Groups['mods'].Value.Trim() -split '\s+')
    $rest = $match.Groups['rest'].Value

    $nested = [regex]::Match($rest, '^(?:class|struct|enum|interface|record)\s+(?<name>\w+)')
    if ($nested.Success) { return 9, $nested.Groups['name'].Value }
    if ($rest -match '^(?:delegate|implicit|explicit)\s' -or $rest -match '\boperator\b') { return 0, '' }

    # The head ends where the body, value or accessor list starts.
    $head = ($rest -split '=>|[={;]', 2)[0].Trim()
    $method = [regex]::Match($head, '(?<name>\w+)\s*(?:<[^()<>]*>)?\s*\(')
    if ($method.Success) {
        $name = $method.Groups['name'].Value
        if ($name -eq $TypeName -or $Injected) { return 3, $name }
        if ($name -cmatch $script:unityCallbackPattern) {
            # A public method with such a name may be an ordinary operation.
            if ('public' -in $mods) { return 0, '' }
            return 5, $name
        }
        if ('public' -in $mods) { return 6, $name }
        # A Unity callback or an ordinary method: the name does not tell.
        if ($name -eq 'Reset') { return 0, '' }
        if ('protected' -in $mods) { return 7, $name }
        if ('private' -in $mods) { return 8, $name }
        return 0, ''
    }

    $name = ($head -split '\s+')[-1]
    if ('event' -in $mods -or $rest -match '^[^=;]*(?:\{|=>)') {
        if ('public' -in $mods) { return 4, $name }
        return 0, ''
    }
    if ('const' -in $mods -or 'static' -in $mods) { return 1, $name }
    return 2, $name
}

function Test-MemberOrder {
    # Reports the first misplaced member; with $AddedLines, the first one where the member
    # or the one it must be above is on an added line. Relies on the project's indentation:
    # members are one level (four spaces) deeper than their type.
    param([pscustomobject]$FileRecord, [hashtable]$AddedLines)

    $primary = $FileRecord.TypeInfo.PrimaryType
    if ($null -eq $primary -or $primary.Kind -notmatch '^(class|struct)') { return }

    $lines = $FileRecord.Text -split "`r?`n"
    $indent = [regex]::Match($lines[$primary.Line - 1], '^ *').Value + '    '
    $closing = $indent.Substring(4) + '}'
    $highest = $null
    $highestAdded = $null
    $injected = $false

    for ($index = $primary.Line; $index -lt $lines.Count; $index++) {
        $line = $lines[$index]
        if ($line.StartsWith($closing, [StringComparison]::Ordinal)) { break }
        if ($line.Length -le $indent.Length -or
            -not $line.StartsWith($indent, [StringComparison]::Ordinal)) { continue }
        $text = $line.Substring($indent.Length)
        if (-not ([char]::IsLetter($text[0]) -or $text[0] -eq '[')) { continue }

        if ($text[0] -eq '[') {
            if ($text -match '^\[[^\]]*\bInject\b') { $injected = $true }
            $text = $text -replace '^(?:\[(?:[^\[\]]|\[[^\]]*\])*\]\s*)+', ''
            if ($text -eq '' -or $text[0] -eq '[') { continue }
        }

        $declaration = $text -replace '\s*//.*$', ''
        for ($next = $index + 1; $declaration -notmatch '[;{]|=>|=' -and
            $next -lt $lines.Count -and $next -lt $index + 20; $next++) {
            $declaration += ' ' + ($lines[$next].Trim() -replace '\s*//.*$', '')
        }

        $rank, $name = Get-MemberOrderRank -Declaration $declaration `
            -TypeName $primary.Name -Injected $injected
        $injected = $false
        if ($rank -eq 0) { continue }
        $member = @{ Rank = $rank; Name = $name }
        $added = $null -eq $AddedLines -or $AddedLines.ContainsKey($index + 1)
        $above = if ($added) { $highest } else { $highestAdded }
        if ($null -ne $above -and $rank -lt $above.Rank) {
            Add-Diagnostic -Severity 'Warning' -Rule 'MEMBER001' `
                -Path $FileRecord.RelativePath -Line ($index + 1) `
                -Message ("'{0}' ({1}) must be above '{2}' ({3})." -f $name,
                    $script:memberOrderNames[$rank], $above.Name, $script:memberOrderNames[$above.Rank])
            return
        }
        if ($null -eq $highest -or $rank -gt $highest.Rank) { $highest = $member }
        if ($added -and ($null -eq $highestAdded -or $rank -gt $highestAdded.Rank)) {
            $highestAdded = $member
        }
    }
}

$sourceRoots = New-Object System.Collections.ArrayList
foreach ($candidate in @(
    (Join-Path $ProjectRoot 'Assets\ProjectCore'),
    (Join-Path $ProjectRoot 'Assets\Shared'),
    (Join-Path $ProjectRoot 'Assets\Domain')
)) {
    if (Test-Path -LiteralPath $candidate) {
        [void]$sourceRoots.Add($candidate)
    }
}

$sourceFiles = @($sourceRoots | ForEach-Object {
    Get-ChildItem -LiteralPath $_ -Recurse -Filter '*.cs' -File
} | Where-Object {
    $normalized = $_.FullName.Replace('\', '/')
    $normalized -notmatch '/ThirdParty/' -and
    $normalized -notmatch '/Plugins/'
} | Sort-Object FullName -Unique)

$fileRecords = New-Object System.Collections.ArrayList
$typeMap = @{}
$typeResolutionCache = @{}

foreach ($file in $sourceFiles) {
    $text = Get-Content -LiteralPath $file.FullName -Raw
    $typeInfo = Get-TypeInfo -Text $text
    $record = [pscustomobject]@{
        File = $file
        RelativePath = Get-RelativePath -FullName $file.FullName
        BaseName = $file.BaseName
        Text = $text
        TypeInfo = $typeInfo
    }
    [void]$fileRecords.Add($record)

    if ($null -ne $typeInfo.PrimaryType) {
        $primary = $typeInfo.PrimaryType
        $primary.Path = $record.RelativePath
        # Partial declarations share an identity; names from different namespaces do not.
        $typeMap[$primary.Identity] = @($typeMap[$primary.Identity]) + @($primary) |
            Where-Object { $null -ne $_ }
    }
}

$allSourceText = ($fileRecords | ForEach-Object { $_.Text }) -join "`n"

$knownTypos = [ordered]@{
    Proyotype = 'Prototype'
    Enteties = 'Entities'
    Paterns = 'Patterns'
    Extansions = 'Extensions'
    Paloads = 'Payloads'
}

# Old deviations stay until a change edits those members; Report lists them all.
$changedLines = if ($Mode -eq 'Strict') { Get-ChangedLine } else { $null }

foreach ($record in $fileRecords) {
    $typeInfo = $record.TypeInfo

    if ($null -eq $changedLines) {
        Test-MemberOrder -FileRecord $record
    } elseif ($changedLines.ContainsKey($record.RelativePath)) {
        Test-MemberOrder -FileRecord $record -AddedLines $changedLines[$record.RelativePath]
    }

    foreach ($typo in $knownTypos.Keys) {
        $pathMatch = [regex]::Match($record.RelativePath, [regex]::Escape($typo), 'IgnoreCase')
        $textMatch = [regex]::Match($record.Text, '\b' + [regex]::Escape($typo) + '\b', 'IgnoreCase')

        if ($pathMatch.Success -or $textMatch.Success) {
            $line = if ($textMatch.Success) {
                Get-LineNumber -Text $record.Text -Index $textMatch.Index
            } else {
                1
            }

            Add-Diagnostic -Severity 'Error' -Rule 'NAME001' `
                -Path $record.RelativePath -Line $line `
                -Message ("Spelling '{0}' must be replaced with '{1}'." -f $typo, $knownTypos[$typo])
        }
    }

    $changerMatch = [regex]::Match($record.Text, '\b[A-Za-z_][A-Za-z0-9_]*Changer\b')
    if ($changerMatch.Success) {
        Add-Diagnostic -Severity 'Error' -Rule 'NAME004' `
            -Path $record.RelativePath `
            -Line (Get-LineNumber -Text $record.Text -Index $changerMatch.Index) `
            -Message "Legacy suffix 'Changer' must be replaced with 'Mutator'."
    }

    if ($null -eq $typeInfo.PrimaryType) {
        Add-Diagnostic -Severity 'Error' -Rule 'TYPE001' `
            -Path $record.RelativePath -Line 1 `
            -Message 'No top-level type declaration was found.'
    } else {
        $isGenericFileName = $typeInfo.PrimaryType.IsGeneric -and
            $record.BaseName -eq ($typeInfo.PrimaryType.Name + 'T')

        if ($typeInfo.PrimaryType.Name -ne $record.BaseName -and -not $isGenericFileName) {
            Add-Diagnostic -Severity 'Error' -Rule 'TYPE002' `
                -Path $record.RelativePath -Line $typeInfo.PrimaryType.Line `
                -Message ("File name must match primary type '{0}'." -f $typeInfo.PrimaryType.Name)
        }

        if ($typeInfo.TopLevelTypeCount -gt 1) {
            Add-Diagnostic -Severity 'Error' -Rule 'TYPE003' `
                -Path $record.RelativePath -Line $typeInfo.PrimaryType.Line `
                -Message 'Only one top-level type is allowed per file.'
        }
    }

    $expectedNamespace = $null
    $contextMatch = [regex]::Match(
        $record.RelativePath,
        '^Assets/ProjectCore/Contexts/(?<context>[^/]+)/')

    if ($contextMatch.Success) {
        $expectedNamespace = 'ProjectCore.' + $contextMatch.Groups['context'].Value
        $primary = $typeInfo.PrimaryType
        if ($null -ne $primary -and $primary.Kind -eq 'class' -and
            $primary.Modifiers -match '(^|\s)abstract($|\s)' -and
            -not $primary.Name.StartsWith('Base')) {
            # These generic API families intentionally sit above a non-generic
            # Base*Definition. The exception does not permit arbitrary *Definition types.
            $genericDefinitionFamilies = @{
                ScreenDefinition = @{ Feature = 'ScreenNavigation'; Arity = 2 }
                SceneDefinition = @{ Feature = 'SceneFlow'; Arity = 2 }
                PopupDefinition = @{ Feature = 'Popup'; Arity = 3 }
                LoadingScreenDefinition = @{ Feature = 'LoadingScreen'; Arity = 2 }
            }
            $isGenericDefinition = $false
            if ($genericDefinitionFamilies.ContainsKey($primary.Name)) {
                $family = $genericDefinitionFamilies[$primary.Name]
                $familyPath = 'Assets/ProjectCore/Contexts/Template/Features/' +
                    $family.Feature + '/Scripts/DataHolders/Definitions/'
                $isGenericDefinition = $primary.IsGeneric -and
                    $primary.Identity.EndsWith('#' + $family.Arity) -and
                    $record.RelativePath.StartsWith($familyPath, [System.StringComparison]::Ordinal) -and
                    ('Base' + $primary.Name) -in $primary.Bases
            }
            if (-not $isGenericDefinition) {
                Add-Diagnostic -Severity 'Error' -Rule 'NAME003' `
                    -Path $record.RelativePath -Line $primary.Line `
                    -Message 'Top-level abstract context classes must start with Base, except documented generic definition families.'
            }
        }
    } elseif ($record.RelativePath -match '^Assets/ProjectCore/Shared/' -or
        $record.RelativePath -match '^Assets/Shared/') {
        $expectedNamespace = 'Shared'
    } elseif ($record.RelativePath -match '^Assets/ProjectCore/') {
        Add-Diagnostic -Severity 'Error' -Rule 'PATH002' `
            -Path $record.RelativePath -Line 1 `
            -Message 'Project-owned C# file is outside Contexts, Shared, or ThirdParty.'
    }

    if ($record.RelativePath -match '^Assets/Shared/' -or
        $record.RelativePath -match '^Assets/(?:ProjectCore/)?Domain/') {
        Add-Diagnostic -Severity 'Error' -Rule 'PATH001' `
            -Path $record.RelativePath -Line 1 `
            -Message 'Legacy shared code must move to Assets/ProjectCore/Shared; Unity-dependent types belong to Template.'
    }

    if ($null -ne $expectedNamespace -and $typeInfo.Namespace -ne $expectedNamespace) {
        $actual = if ([string]::IsNullOrWhiteSpace($typeInfo.Namespace)) {
            '<missing>'
        } else {
            $typeInfo.Namespace
        }
        Add-Diagnostic -Severity 'Error' -Rule 'NS001' `
            -Path $record.RelativePath -Line $typeInfo.NamespaceLine `
            -Message ("Expected namespace '{0}', found '{1}'." -f $expectedNamespace, $actual)
    }

    $isSharedPath = $record.RelativePath -match '^Assets/ProjectCore/Shared/' -or
        $record.RelativePath -match '^Assets/Shared/'

    if ($isSharedPath) {
        $usingMatches = [regex]::Matches(
            $record.Text,
            '(?m)^\s*using\s+(?:static\s+)?(?:(?:[A-Za-z_][A-Za-z0-9_]*)\s*=\s*)?(?<namespace>[A-Za-z_][A-Za-z0-9_\.]*)(?:\s*;|\s*=)')

        foreach ($usingMatch in $usingMatches) {
            $usedNamespace = $usingMatch.Groups['namespace'].Value
            $allowed = $usedNamespace -eq 'System' -or $usedNamespace.StartsWith('System.') -or
                $usedNamespace -eq 'Shared' -or $usedNamespace.StartsWith('Shared.')

            if (-not $allowed) {
                Add-Diagnostic -Severity 'Error' -Rule 'SHARED001' `
                    -Path $record.RelativePath `
                    -Line (Get-LineNumber -Text $record.Text -Index $usingMatch.Index) `
                    -Message ("Shared cannot depend on external namespace '{0}'." -f $usedNamespace)
            }
        }

        foreach ($externalPrefix in @('UnityEngine.', 'UnityEditor.', 'ProjectCore.', 'Fusion.', 'Zenject.', 'Cysharp.', 'Newtonsoft.', 'Photon.')) {
            $externalMatch = [regex]::Match($record.Text, '\b' + [regex]::Escape($externalPrefix))
            if ($externalMatch.Success) {
                Add-Diagnostic -Severity 'Error' -Rule 'SHARED002' `
                    -Path $record.RelativePath `
                    -Line (Get-LineNumber -Text $record.Text -Index $externalMatch.Index) `
                    -Message ("Shared contains external API reference '{0}'." -f $externalPrefix.TrimEnd('.'))
            }
        }
    }

    $asyncVoidMatch = [regex]::Match($record.Text, '(?m)\basync\s+void\s+[A-Za-z_][A-Za-z0-9_]*\s*\(')
    if ($asyncVoidMatch.Success) {
        Add-Diagnostic -Severity 'Error' -Rule 'INIT002' `
            -Path $record.RelativePath `
            -Line (Get-LineNumber -Text $record.Text -Index $asyncVoidMatch.Index) `
            -Message 'async void is forbidden for project initialization and runtime workflows.'
    }

    $primary = $record.TypeInfo.PrimaryType
    if ($null -ne $primary -and
        ($primary.Bases -contains 'BaseMonoBehaviourFeature' -or
         $primary.Bases -contains 'BaseMonoBehaviourFeatureGroup')) {
        $componentFeaturePattern = 'AddFeatureFromComponent\s*<\s*' +
            [regex]::Escape($primary.Name) + '\s*>'
        $isRegisteredInComponentGroup = $false

        foreach ($groupRecord in $fileRecords) {
            $groupPrimary = $groupRecord.TypeInfo.PrimaryType
            if ($null -eq $groupPrimary -or
                -not ($groupPrimary.Bases -contains 'BaseMonoBehaviourFeatureGroup')) {
                continue
            }

            $groupFieldPattern = '\b' + [regex]::Escape($primary.Name) +
                '\s+(?<field>_[A-Za-z_][A-Za-z0-9_]*)\s*;'
            $groupFieldMatches = [regex]::Matches($groupRecord.Text, $groupFieldPattern)

            foreach ($groupFieldMatch in $groupFieldMatches) {
                $fieldName = $groupFieldMatch.Groups['field'].Value
                $groupRegistrationPattern = 'AddFeature\s*\(\s*' +
                    [regex]::Escape($fieldName) + '\s*\)'

                if ([regex]::IsMatch($groupRecord.Text, $groupRegistrationPattern)) {
                    $isRegisteredInComponentGroup = $true
                    break
                }
            }

            if ($isRegisteredInComponentGroup) {
                break
            }
        }

        if (-not [regex]::IsMatch($allSourceText, $componentFeaturePattern) -and
            -not $isRegisteredInComponentGroup) {
            Add-Diagnostic -Severity 'Error' -Rule 'INIT003' `
                -Path $record.RelativePath -Line $primary.Line `
                -Message 'MonoBehaviour Feature or FeatureGroup must be registered through AddFeatureFromComponent<TFeature>() or a serialized BaseMonoBehaviourFeatureGroup reference.'
        }
    }

    $lines = @($record.Text -split "`r?`n")
    $lifecycleDeclarationPattern = '^\s*(?:public|private|protected|internal)?\s*' +
        '(?:(?:override|virtual|sealed|async)\s+)*void\s+' +
        '(?:Awake|Start|OnEnable)\s*\('

    for ($index = 0; $index -lt $lines.Count; $index++) {
        if ($lines[$index] -match $lifecycleDeclarationPattern -and
            $record.BaseName -ne 'ApplicationEntryPoint') {
            $last = [Math]::Min($lines.Count - 1, $index + 30)
            $window = ($lines[$index..$last] -join "`n")
            if ($window -match '\b(?:Init|Initialize|Setup|Resolve|AddFeature)[A-Za-z0-9_]*\s*\(' -or
                $window -match '\.Forget\s*\(') {
                Add-Diagnostic -Severity 'Warning' -Rule 'INIT001' `
                    -Path $record.RelativePath -Line ($index + 1) `
                    -Message 'Unity lifecycle callback appears to start or resolve an initialization chain. Review manually.'
            }
        }
    }

    $handled = Test-FeatureScriptPath -FileRecord $record
    if (-not $handled) {
        $handled = Test-ContextTestPath -FileRecord $record
    }
    if (-not $handled) {
        [void](Test-ContextSharedScriptPath -FileRecord $record)
    }
}

# Own Unity resources: dependencies and imported SDK assets are excluded.
$assetRoot = Join-Path $ProjectRoot 'Assets/ProjectCore'
$resourceCount = 0
if (Test-Path -LiteralPath $assetRoot) {
    $resources = @(Get-ChildItem -LiteralPath $assetRoot -Recurse -File | Where-Object {
        $_.Extension -notin @('.meta', '.cs', '.md', '.asmdef', '.asmref') -and
        $_.FullName.Replace('\', '/') -notmatch '/(ThirdParty|Plugins)/'
    })
    $resourceCount = $resources.Count
    foreach ($asset in $resources) {
        $path = Get-RelativePath $asset.FullName
        if (-not (Test-Path -LiteralPath ($asset.FullName + '.meta'))) {
            Add-Diagnostic 'Error' 'ASSET001' $path 1 'Unity resources require a matching .meta file.'
        }
        if ($path -eq 'Assets/ProjectCore/Resources/ProjectContext.prefab') { continue }
        if ($path -notmatch '^Assets/ProjectCore/(Assets/|Contexts/[^/]+/(Features/[^/]+/)?Assets/)') {
            Add-Diagnostic 'Error' 'ASSET002' $path 1 'Own resources belong in project, context or feature Assets.'
        }
        $pattern = switch ($asset.Extension.ToLowerInvariant()) {
            '.unity' { '^Scene_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)*$' }
            '.prefab' { '^Prefab_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+$' }
            '.asset' { '^Config_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+){2,}$' }
            '.inputactions' { '^InputActions_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)*$' }
            '.controller' { '^AnimatorController_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+$' }
            '.anim' { '^Animation_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+$' }
            '.mat' { '^Material_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)*$' }
            '.png' { '^(Sprite|Reference)_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+$' }
            '.ttf' { '^Font_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+$' }
            '.otf' { '^Font_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+$' }
            '.uxml' { '^(Document|Screen|Popup|Widget|LoadingScreen)_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+$' }
            '.uss' { '^(Document|Screen|Popup|Widget|LoadingScreen)_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+$' }
            '.tss' { '^Theme_[A-Z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)+$' }
            default { $null }
        }
        if ($null -ne $pattern -and $asset.BaseName -notmatch $pattern) {
            $expectedName = switch ($asset.Extension.ToLowerInvariant()) {
                '.unity' { 'Scene_<Context>[_<Detail>]' }
                '.prefab' { 'Prefab_<Feature>_<Purpose>' }
                '.asset' { 'Config_<OwnerContext>_<FeatureOrRole>_<Detail>' }
                '.inputactions' { 'InputActions_<OwnerContext>[_<Purpose>]' }
                '.controller' { 'AnimatorController_<Feature>_<Purpose>' }
                '.anim' { 'Animation_<Feature>_<Action>[_<Direction>]' }
                '.mat' { 'Material_<Purpose>' }
                '.png' { 'Sprite_<FeatureOrRole>_<Purpose> or Reference_<Context>_<Purpose>' }
                '.ttf' { 'Font_<FeatureOrRole>_<Purpose>' }
                '.otf' { 'Font_<FeatureOrRole>_<Purpose>' }
                '.tss' { 'Theme_<Owner>_<Purpose>' }
                default { '<Document|Screen|Popup|Widget|LoadingScreen>_<Owner>_<Purpose>' }
            }
            Add-Diagnostic 'Error' 'ASSET003' $path 1 `
                ("Resource name '{0}' does not match {1}." -f $asset.BaseName, $expectedName)
        }
        $location = switch ($asset.Extension.ToLowerInvariant()) {
            '.unity' { '/Assets/Scenes/' }
            '.prefab' { '/Assets/Prefabs/' }
            '.inputactions' { '/Assets/InputActions/' }
            '.controller' { '/Assets/Animations/' }
            '.anim' { '/Assets/Animations/' }
            '.mat' { '/Assets/Materials/|/Assets/Rendering/' }
            '.png' { '/Assets/(Sprites|Animations/Frames|References)/' }
            '.ttf' { '/Assets/Fonts/' }
            '.otf' { '/Assets/Fonts/' }
            '.uxml' { '/Assets/UI/UXML/' }
            '.uss' { '/Assets/UI/USS/' }
            '.tss' { '/Assets/UI/USS/' }
            '.asset' {
                if ($asset.BaseName -match '_PanelSettings$') { '/Assets/UI/PanelSettings/' }
                elseif ($asset.BaseName -match 'Catalog$') { '/Assets/Catalogs/' }
                elseif ($asset.BaseName -match '^Config_Project_Rendering_') { '/Assets/Rendering/' }
                else { '/Assets/(Configs|Definitions)/' }
            }
            default { $null }
        }
        $sceneDefinition = $asset.Extension -eq '.asset' -and $path -match '/Assets/Scenes/Config_([^_]+)_SceneFlow_(.+)\.asset$'
        if ($sceneDefinition) {
            $context = $Matches[1]; $detail = $Matches[2]
            $sceneName = if ($detail -eq $context) { "Scene_$context.unity" } else { "Scene_${context}_$detail.unity" }
            $sceneDefinition = Test-Path -LiteralPath (Join-Path $asset.DirectoryName $sceneName)
        }
        if ($null -ne $location -and $path -notmatch $location -and -not $sceneDefinition) {
            Add-Diagnostic 'Error' 'ASSET004' $path 1 `
                ('Resource is outside the folder for its type; expected: {0}.' -f ($location -replace '\|', ' or '))
        }
        if ($asset.Extension -eq '.asset' -and $path -match '/Contexts/([^/]+)/') {
            $owner = $Matches[1]
            if ($asset.BaseName -notmatch ('^Config_' + [regex]::Escape($owner) + '_')) {
                Add-Diagnostic 'Error' 'ASSET005' $path 1 `
                    ("Config name must start with 'Config_{0}_', the context that contains it." -f $owner)
            }
        }
    }
    foreach ($directory in Get-ChildItem -LiteralPath $assetRoot -Recurse -Directory | Where-Object {
        $_.FullName.Replace('\', '/') -notmatch '/(ThirdParty|Plugins)/'
    }) {
        $contents = @(Get-ChildItem -LiteralPath $directory.FullName -Recurse -File | Where-Object Extension -ne '.meta')
        if ($contents.Count -eq 0) {
            Add-Diagnostic 'Warning' 'ASSET006' (Get-RelativePath $directory.FullName) 1 'Empty folder: remove obsolete structure rather than creating unused categories.'
        }
    }
}
foreach ($record in $fileRecords) {
    if ($record.Text.Contains('CreateAssetMenu') -and $record.RelativePath -match '/Contexts/([^/]+)/') {
        $context = $Matches[1]
        foreach ($menu in [regex]::Matches($record.Text, 'menuName\s*=\s*"SO/([^/]+)/')) {
            if ($menu.Groups[1].Value -cne $context) {
                Add-Diagnostic 'Error' 'ASSET007' $record.RelativePath (Get-LineNumber $record.Text $menu.Index) `
                    ("CreateAssetMenu menuName must start with 'SO/{0}/', found 'SO/{1}/'." -f `
                        $context, $menu.Groups[1].Value)
            }
        }
    }
}

$orderedDiagnostics = @($diagnostics | Sort-Object `
    @{ Expression = { if ($_.Severity -eq 'Error') { 0 } else { 1 } } }, `
    Rule, Path, Line)

$errorCount = @($orderedDiagnostics | Where-Object { $_.Severity -eq 'Error' }).Count
$warningCount = @($orderedDiagnostics | Where-Object { $_.Severity -eq 'Warning' }).Count

if (-not $SummaryOnly) {
    foreach ($diagnostic in $orderedDiagnostics) {
        Write-Output ("[{0}] {1} {2}:{3} - {4}" -f `
            $diagnostic.Severity.ToUpperInvariant(),
            $diagnostic.Rule,
            $diagnostic.Path,
            $diagnostic.Line,
            $diagnostic.Message)
    }

    if ($orderedDiagnostics.Count -gt 0) {
        Write-Output ''
        Write-Output 'How to fix (remove the cause, not the message):'
        foreach ($group in @($orderedDiagnostics | Group-Object Rule | Sort-Object Name)) {
            Write-Output ("  {0}: {1} See {2}" -f $group.Name, $group.Group[0].Fix, $group.Group[0].Standard)
        }
    }
}

Write-Output ''
Write-Output ("Architecture validation ({0}): {1} scripts, {2} resources, {3} errors, {4} warnings." -f `
    $Mode, $fileRecords.Count, $resourceCount, $errorCount, $warningCount)

$ruleSummary = @($orderedDiagnostics | Group-Object Rule | Sort-Object Name)
foreach ($group in $ruleSummary) {
    Write-Output ("  {0}: {1}" -f $group.Name, $group.Count)
}

if (-not [string]::IsNullOrWhiteSpace($OutputPath)) {
    $resolvedOutput = if ([System.IO.Path]::IsPathRooted($OutputPath)) {
        $OutputPath
    } else {
        Join-Path $ProjectRoot $OutputPath
    }

    $outputDirectory = Split-Path -Parent $resolvedOutput
    if (-not [string]::IsNullOrWhiteSpace($outputDirectory) -and
        -not (Test-Path -LiteralPath $outputDirectory)) {
        New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
    }

    $report = [pscustomobject][ordered]@{
        Mode = $Mode
        ProjectRoot = $ProjectRoot
        FilesChecked = $fileRecords.Count
        ResourcesChecked = $resourceCount
        Errors = $errorCount
        Warnings = $warningCount
        Diagnostics = $orderedDiagnostics
    }
    $report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $resolvedOutput -Encoding UTF8
    Write-Output ("JSON report: {0}" -f $resolvedOutput)
}

if ($Mode -eq 'Strict' -and $errorCount -gt 0) {
    exit 1
}

exit 0
