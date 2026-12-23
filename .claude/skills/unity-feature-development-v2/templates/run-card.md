# Run Card: <feature> (<FEAT range>)

<!-- Only on developer request, to compare runs. Facts only; "unknown" when a value is not available.
No secrets, dumps or personal data. Models, runs, time and tokens come from Tools/AI/Run-Report.mjs. -->

- **Request (developer's wording, short):**
- **Class and mode:** reclassified?
- **Base commit → last commit; branch:**
- **Process snapshot:** last commit touching `.claude/` (`git log -1 --format=%h -- .claude`)

## Results

- **Review:** rounds per milestone; findings by severity (P0/P1/P2/P3) and how many were fixed,
  deferred or rejected.
- **Agent playtest:** cases `agent_passed` / `agent_failed` / `inconclusive`; failures the agent
  found before the developer.
- **Developer playtest:** cases passed / failed; problems the agent playtest missed.
- **Checks unavailable:** which and why.
- **Rework and repeated stages:** which, why.
- **Mandatory stops and developer corrections:** which.
- **PR review:** result.

## Models, time and tokens

<!-- node ./Tools/AI/Run-Report.mjs --feature <feature> [--since <ISO>] ; paste the output. -->
