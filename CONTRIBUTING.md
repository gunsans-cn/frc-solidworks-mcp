# Contributing / 参与维护

Start with a [bug report](https://github.com/gunsans-cn/frc-solidworks-mcp/issues/new?template=bug.yml) or [feature request](https://github.com/gunsans-cn/frc-solidworks-mcp/issues/new?template=feature.yml). English and Chinese are welcome. Use synthetic inputs and public product links. Keep private CAD and credentials out of the discussion.

## Issue triage

1. Check duplicates and link related reports. Label the report as bug, enhancement, documentation or question. Prioritize potential file loss, false clearance results and broken builds.
2. Record the first affected revision, environment, units and smallest reproduction. For missing evidence, ask for the specific parameter or sanitized log that would distinguish the causes.
3. Reproduce on a disposable sample, state the expected result and add a regression. Link the fix and evidence before closing. Document unresolved limitations.

## Review

Use a topic branch and the PR template. Keep one behavior change per review. Reviewers should inspect the diff for unrelated files, unit conversions, stale plan tokens, model ownership, failed rebuilds and untested motion intervals. Check the two CI jobs at the exact PR head. For CAD changes, inspect independent native evidence before approval. Request changes for missing controls, unverifiable claims or unsafe file handling. Use the [developer guide](docs/development.md) for reproduction.

中文反馈请附版本、输入与单位、最短复现步骤、预期和实际结果。评审时把离线计算、原生 CAD 和实物结果分开，保留尚未验证的条件。
