# Release checklist / 版本发布

1. Review open issues and PRs. Record fixes, tests and remaining risks in the [changelog](../CHANGELOG.md). Use a patch for compatible fixes, a minor version for compatible features and a major version for breaking changes.
2. Update the version in Server.cs, the Chinese tool guide and the changelog heading. The protocol tests read the expected version from source. Review tool counts and help text separately.
3. Run [offline checks](development.md) from a clean checkout. For native code changes, obtain independent SOLIDWORKS results for affected mechanisms. Record any unavailable checks. Never label an untested build as physically verified.
4. Inspect the complete staged diff, including generated paths. Exclude credentials, executables, supplier models and team data. Commit reviewed source, tests and docs. Verify the two hosted CI jobs for this exact commit. If a job fails, fix it in a new commit and rerun.
5. Tag the green commit with vMAJOR.MINOR.PATCH. Check that the tag resolves to the reviewed commit. Publish a GitHub Release with English and Chinese notes covering changes, fixes, test scope, known issues and upgrade steps.
6. Verify the public tag, release URL and notes. If a regression appears, document it in an issue and use the previous trusted version until a new patch is ready. Preserve historical tags.

发布前核对源代码、测试、文档、标签和远端提交。发布后复查中英文更新说明及已知问题。原生验证与比赛规则复核各自记录。
