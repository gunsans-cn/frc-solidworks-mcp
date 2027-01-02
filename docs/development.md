# Development and testing / 开发与测试

## Repository map

| Location | Responsibility |
| --- | --- |
| solidworks-mcp/Server.cs | stdio JSON-RPC, version, tool schemas and dispatch |
| solidworks-mcp/Design.cs | parameter validation, plan tokens and build routing |
| solidworks-mcp/Builder.cs and mechanism files | SOLIDWORKS document ownership, construction and rebuild checks |
| solidworks-mcp/check-*.py | independent exported geometry or evidence checks |
| frc-solidworks/scripts | standalone calculations used for cross-checks |
| frc-solidworks/references | Chinese workflow notes and supplier assumptions |
| ci and tests | offline plan runner, reference build and Python regressions |

## Offline checks

From the repository root on Windows x64, use PowerShell 7 and Python 3.12. Use a virtual environment for packages. Leave Python assertions enabled.

```powershell
python -m pip install --only-binary=:all: cadquery-ocp-novtk==8.0.1.2.0
python -X utf8 -m compileall -q ci tests solidworks-mcp frc-solidworks/scripts
python -X utf8 -m unittest discover -s tests -v
./ci/build-interop.ps1
python -X utf8 ci/plan_tests.py
```

The reference build checks the SHA-256 of the [NuGet interop package](https://www.nuget.org/packages/SolidWorks.Interop.sldworks/32.1.0) and compiles SolidWorksMcp.exe and FrcAudit.exe with the .NET Framework compiler. Review the origin, assembly identity and hash before updating the pin. Use a clean checkout for this build. Never deploy the CI binaries to a CAD workstation.

[CI](../.github/workflows/ci.yml) runs on main pushes, PRs and manual requests. The Python job tests geometry, evidence validation and repository consistency. The Windows build job runs planning and negative cases against the compiled server. It has no SOLIDWORKS installation. The tests requiring native drawings or integrated review packs are separate.

## Independent native integration

For reviewed code on a licensed workstation, rebuild using the installed SOLIDWORKS interop. Follow the [MK5n setup](../frc-solidworks/references/mk5n.md) for the two local Parasolid inputs. Use a new empty output directory. The commands below start CAD only at the explicit build step.

```powershell
./solidworks-mcp/build.ps1
if ($LASTEXITCODE) { throw 'Compilation failed' }
$sample = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
python ./solidworks-mcp/test-mk5n.py ./solidworks-mcp/SolidWorksMcp.exe --build --root $sample
if ($LASTEXITCODE) { throw 'Native sample failed' }
$run = Get-ChildItem -LiteralPath $sample -Directory -ErrorAction Stop
if (@($run).Count -ne 1) { throw 'Expected one fresh sample' }
python ./solidworks-mcp/check-mk5n.py $run.FullName --write
```

Record the revision, installation, inputs, rebuild warnings, reopened references, mates, interferences and STEP evidence. Repeat with a different valid size. For other mechanisms use their own tests in the [guide](../solidworks-mcp/使用指南.md). For motion, exercise an intermediate collision and a clear control. For drawings, reopen, edit and restore on disposable copies. Archive the evidence privately.

云端测试不启动 SOLIDWORKS。原生验证请单独使用授权工作站和隔离目录，记录软件版本、重建警告、零件引用、尺寸和覆盖范围。仅重读旧样件时请明确注明，不能视作新版原生重建。
