# Changelog

## Unreleased

## v1.20.1

- Fixed incomplete MK5n evidence validation. Require all 11 named files, verify their digests and inspect native instance counts, module constraints, mates and collision status before STEP analysis.
- Added Windows CI for Python checks, C# compilation and 20 offline planning scenarios. Centralized the protocol test version and added contributor, triage, review and release guidance.
- Verification covers synthetic Python cases and offline planning. Existing CAD exports can be rechecked independently. No new physical or native assembly validation is claimed.
- Known limits include unresolved motor contacts and the absence of an installed encoder in the MK5n reference frame.

## v1.20.0

- Added MK5n planning with revision checks and a static frame builder. Two native sample sizes were checked. The yaw estimate covers the wheel and fork against four outer tubes at one wheel roll.

## v1.19.0

- Added the swerve perimeter frame and compound drivetrain workflows.

See [published releases](https://github.com/gunsans-cn/frc-solidworks-mcp/releases) for earlier versions and evidence.
