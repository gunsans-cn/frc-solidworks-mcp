# FRC SOLIDWORKS MCP

> **Early development · Work in progress**
>
> The robot shown below is a CAD test assembly. It has no ball storage hopper or indexing mechanism, so it cannot demonstrate how balls move from intake through storage to a shooter. A complete game-piece path and physical testing are still ahead.

A local Model Context Protocol (MCP) server that helps FIRST Robotics Competition teams inspect SOLIDWORKS models, build editable mechanisms, and check whether moving parts fit together. The project pairs a Windows C# server with Python geometry checks and a [Chinese-language CAD guide](frc-solidworks/SKILL.md).

[Build and test guide (中文)](solidworks-mcp/使用指南.md) · [Integrated robot walkthrough (中文)](frc-solidworks/references/integrated.md) · [Changelog](CHANGELOG.md) · [Development](docs/development.md) · [Contributing](CONTRIBUTING.md) · [Release process](docs/releasing.md)

![CAD review model with twin rollers, a curved guide, a belt drive and a two-axis sensor mount](docs/vehicle.png)

*We use this assembly to test parametric modeling, motion and clearance checks, and drawing generation. The results below describe the CAD model only.*

## Current status

[![CI](https://github.com/gunsans-cn/frc-solidworks-mcp/actions/workflows/ci.yml/badge.svg)](https://github.com/gunsans-cn/frc-solidworks-mcp/actions/workflows/ci.yml)

The server exposes 33 tools. The [MK5n frame workflow](frc-solidworks/references/mk5n.md) uses two locally supplied SDS revisions. It checks static placement and estimates wheel and fork clearance to the outer tubes. Motors, wiring and encoder installation remain separate engineering work. The older robot example below illustrates the motion and drawing pipeline.

GitHub Actions compiles the Windows server and audit utility, exercises offline MCP plans and tests Python calculations. Native rebuilds, export quality and interference checks require separate SOLIDWORKS runs. See the [test instructions](docs/development.md) for coverage and dependencies.

中文入口 · [使用指南](solidworks-mcp/使用指南.md) · [开发与验证](docs/development.md) · [报告问题](CONTRIBUTING.md)

## A collision that endpoint checks missed

In the reference model, the sensor mount turns from 30° to 60° while tilting from 0° to 15°. Both endpoints clear the red test post. Halfway through, at 45° and 7.5°, the arm intersects the post. An independent STEP calculation measured **729.62 mm³ of overlap**.

Moving the post from Y = 58 mm to Y = 110 mm cleared all 21 distinct poses checked in SOLIDWORKS. The original placement remains a regression test. A collision checker that misses it fails the test.

### What we verified in CAD

| Output | Verified in v1.14.0, model revision 62A9E8CEDE56 |
| --- | --- |
| Editable assembly | 60 part instances, 31 distinct parts and 4 assembly files |
| Roller drive | 37 chassis mates, with 10 moving components checked at five shaft angles |
| Lightweight side panel | Three windows reduced volume by 20.01% relative to the same drilled and grooved panel |
| Motion review | 1,770 component pairs classified by geometric method. Six mechanical stops tested 1° beyond their limits |
| Drawings | Four native A3 drawings and PDFs, with 10 views and 26 dimensions checked after reopening, editing and restoring |
| Manufacturing review | Three DXFs, an instance BOM, a shaft cut list and purchasing candidates grouped by supplier part number |

The chassis is rigid at the top level. Roller motion is tested inside the chassis assembly. The [continuous motion analysis](solidworks-mcp/motion-coverage.py) uses nominal rigid geometry, symmetry and conservative envelopes. It permits contact. It does not simulate belt tension, deflection, cable routing or manufacturing tolerances.

## Getting started

The tested setup uses Windows x64, SOLIDWORKS 2026 with the GB part, assembly and A3 templates, Windows PowerShell or PowerShell 7, the .NET Framework C# compiler, and Python 3.12. Check the SOLIDWORKS installation path in [build.ps1](solidworks-mcp/build.ps1) and template paths in [Builder.cs](solidworks-mcp/Builder.cs).

From the repository root, build the server and test planning without launching SOLIDWORKS.

```powershell
Set-Location solidworks-mcp
.\build.ps1
python3.12 .\test-vehicle.py .\SolidWorksMcp.exe --integrated
```

Register the executable as a local stdio server in your MCP client. For Codex, adapt this example in your user configuration. Use the absolute path to your build.

```toml
[mcp_servers.solidworks]
command = 'C:\path\to\frc-solidworks-mcp\solidworks-mcp\SolidWorksMcp.exe'
tool_timeout_sec = 1200
```

Start a new session and try a read-only request with a test part open.

> Inspect the active SOLIDWORKS document. Report its configuration, selected entities and underdefined sketches. Leave the model unchanged.

For a new assembly, start with a plan.

> Use sw_frc_integrated_plan with a 112 mm guide radius, 105 mm standoffs, a 10 mm shaft extension and the test post at Y = 110 mm. Explain the clearance assumptions before building.

## Reproduce the native example

Run this from the same directory with SOLIDWORKS closed and a fresh output directory. The build starts a separate hidden CAD session and can take more than ten minutes.

```powershell
python3.12 .\test-vehicle.py .\SolidWorksMcp.exe --integrated --build --root ..\local-review
```

The command prints the generated model directory. For independent checks, install the optional Python packages in a dedicated environment and obtain the REV-21-1916 STEP file identified in [bearings.json](solidworks-mcp/bearings.json). The checker verifies its hash. Set the two input paths below to your local files.

```powershell
python3.12 -m pip install cadquery-ocp-novtk==8.0.1.2.0 ezdxf reportlab pypdf
$model = 'C:\path\to\generated-model-directory'
$bearing = 'C:\path\to\REV-21-1916.STEP'
python3.12 .\bundle-drawings.py $model $bearing ..\review-pack --exe .\SolidWorksMcp.exe
python3.12 .\test-integrated.py ..\review-pack
python3.12 .\test-drawings.py ..\review-pack
```

Open the generated Vehicle.html to compare the two post positions. Transmission/Drive.html shows pulley removal. Transmission/Stops.html shows where each stop makes contact. Keep generated review files out of public commits.

## Scope and contributions

This is an engineering review tool. Before fabricating parts, verify material, fits, fasteners, loads and service access. Check the current FIRST manual separately for competition compliance. The server runs locally, but a connected AI client may receive model data and screenshots. Use copies when testing edits.

Useful contributions include reproducible clearance failures, supplier drawing corrections and test cases for other SOLIDWORKS configurations. Include the software version, input parameters, expected result and observed result. Use a minimal example you have permission to share. Keep private team designs and third-party CAD out of issues and pull requests.

## License

This project is licensed under the [MIT License](LICENSE).
