# Working in this repository

These instructions cover the whole repository. Keep changes focused on FRC mechanical design in SOLIDWORKS.

- Start with the issue or a minimal reproduction. Inspect the current diff and preserve unrelated work.
- Keep units explicit. For supplier data record part number, revision, source and unverified assumptions. Do not infer fit or season legality from a file name.
- Keep generated CAD, binaries, credentials, workstation paths, team files and third-party models outside commits. Use synthetic fixtures.
- Preserve the plan and confirmation boundary. Planning must remain usable without starting SOLIDWORKS. Never use a personal workstation as a runner for untrusted PR code.
- Follow [the developer guide](docs/development.md). Add a failing control for changed behavior. Run the applicable checks and list any skipped ones.
- Use a fresh folder and isolated instance for native checks. Do not edit an existing team assembly. Verify rebuilds and references after reopening.
- Separate analytic bounds, sampled poses, native CAD results and physical evidence in reports. State coverage limits.
- Update relevant documentation and [CHANGELOG](CHANGELOG.md). Follow [the release checklist](docs/releasing.md) before publishing. Never change a published tag to hide a failure.
