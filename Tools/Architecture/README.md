# Architecture Validator

On-demand reference for `Validate-Architecture.ps1`. Reading this README is not
required for every feature task; the validation requirements in AGENTS still apply.
Read only the section needed to run the tool or understand a diagnostic.
Validator regression tests are for maintaining the tool.

The script checks project source/resource structure without loading Unity.
Architecture and naming policy belong to [ARCHITECTURE_RULES](../../docs/ARCHITECTURE_RULES.md)
and [CONVENTIONS](../../docs/CONVENTIONS.md); runtime UI policy belongs to
[UI_TOOLKIT_STANDARD](../../docs/UI_TOOLKIT_STANDARD.md).

## Usage

Run from the repository root. Normal project verification:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Architecture\Validate-Architecture.ps1 -Mode Strict
```

`Strict` exits with code `1` when Error diagnostics remain, otherwise `0`.
`Report` lists diagnostics without failing for those violations. Warnings require
review and do not themselves fail Strict mode. `-SummaryOnly` suppresses individual
diagnostics; omit it when investigating a failure.

For a JSON report when needed:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Architecture\Validate-Architecture.ps1 -Mode Report -OutputPath .ai/evidence/architecture/result.json
```

An alternate checkout or fixture can be selected with `-ProjectRoot`.

## Diagnostic Families

The message says what was found and what was expected. After the list, "How to fix"
gives each reported rule its cause fix and the section of the standard that owns it;
the JSON report has them as `Fix` and `Standard`. A diagnostic is not authorization
for unrelated cleanup.

| Prefix | Area |
| --- | --- |
| `PATH`, `NS`, `SHARED` | Source ownership, namespaces and Shared dependencies |
| `FEATURE`, `SCRIPT`, `CONTEXT` | Feature/context placement and script categories |
| `SUFFIX`, `NAME`, `ABSTRACT`, `ENUM`, `STATIC` | Naming and type categories |
| `TYPE` | File/type correspondence and type resolution |
| `MANAGER`, `VIEW`, `DI` | Managed types, components and DI placement |
| `INIT` | Initialization callbacks and async startup |
| `TEST` | Editor/Play test placement |
| `MEMBER` | Order of members in a class (Warning) |
| `ASSET` | Resource naming, ownership, placement and metadata |

`TYPE004` indicates ambiguous base-type resolution; inspect imports and qualified
names. `VIEW001`/`VIEW002` retain their original IDs but check `Scripts/Components`.
Other individual diagnostic messages describe the failed check.

`MEMBER001` names the first misplaced member of a file. `Strict` reports it only when that
member, or the one it must be above, is on a line added against `origin/main`, because
older files deviate; `Report`, and any run where Git cannot tell the changes, checks
everything.

## Analysis Limits

- Parsing is lightweight, not compiler-based. Nested types, global usings, aliases
  to constructed generic types and external custom bases may require manual review.
  Inheritance resolution uses project types and known MonoBehaviour/NetworkBehaviour/
  VisualElement roots, namespaces, imports, aliases and generic arity.
- DI binding discovery and initialization callback checks are heuristic; warnings
  need contextual review rather than automatic code changes.
- The member order check reads one top-level class or struct per file by its indentation.
  It skips members without an explicit modifier, `internal` methods, non-public
  properties and events, non-public `Reset`, and public methods named like Unity callbacks.
- Naming/category checks do not prove semantic responsibility or architecture quality.
  ViewModel/Presenter suffixes do not establish MVVM/MVP correctness or per-view lifetime.
- Resource checks cover project-owned resources; Plugins/ThirdParty are excluded.
  Serialized references, cross-context consumers and semantic ownership require
  inspection; path checks do not establish the dependency graph.
- A clean report does not replace compilation, behavior tests, scene/prefab checks
  or code review.

## Validator Maintenance

Add a rule only as [Repeated Mistakes](../../docs/ai-workflow/review-standard.md#repeated-mistakes)
allows. Its message states the found and the expected value, and `$ruleGuidance` gets an
entry that removes the cause; the validator stops on a rule without one.

Run the relevant regression runner when changing validator behavior or its fixtures,
not during ordinary feature development:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Architecture\Test-TypeResolution.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Architecture\Test-NamingValidation.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Architecture\Test-ResourceValidation.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Architecture\Test-Diagnostics.ps1
```

These cover type/inheritance resolution, naming rules, resource validation, member
order and the guidance of every rule, including negative cases and expected diagnostics/exit codes. Generated fixtures
are temporary. The checked-in positive fixture can also be run directly:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Architecture\Validate-Architecture.ps1 -ProjectRoot .\Tools\Architecture\Fixtures\Valid -Mode Strict
```

That fixture is expected to report zero errors and warnings. Fixture results describe
the validator's regression coverage, not the current game project's runtime readiness.
