param([string]$SwDir="C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS")
$ErrorActionPreference="Stop"
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll "/link:$SwDir\SolidWorks.Interop.sldworks.dll" "/out:$PSScriptRoot\SolidWorksMcp.exe" "/resource:$PSScriptRoot\bearings.json,bearings.json" "/resource:$PSScriptRoot\htd5.json,htd5.json" "$PSScriptRoot\Transmission.cs" "$PSScriptRoot\BeltSelection.cs" "$PSScriptRoot\NativeSheet.cs" "$PSScriptRoot\Guide.cs" "$PSScriptRoot\GuideModule.cs" "$PSScriptRoot\Vehicle.cs" "$PSScriptRoot\Pivot.cs" "$PSScriptRoot\PivotAudit.cs" "$PSScriptRoot\BearingSelection.cs" "/resource:$PSScriptRoot\spur20.json,spur20.json" "$PSScriptRoot\Spur.cs" "$PSScriptRoot\Mk5.cs" "$PSScriptRoot\Perimeter.cs" "$PSScriptRoot\Compound.cs" "$PSScriptRoot\Lift.cs" "$PSScriptRoot\BallSweep.cs" "$PSScriptRoot\BallPath.cs" "$PSScriptRoot\Server.cs" "$PSScriptRoot\Cad.cs" "$PSScriptRoot\Edits.cs" "$PSScriptRoot\Builder.cs" "$PSScriptRoot\Module.cs" "$PSScriptRoot\Design.cs" "$PSScriptRoot\Detail.cs" "$PSScriptRoot\Hub.cs" "$PSScriptRoot\DetailAudit.cs" "$PSScriptRoot\Precise.cs" "$PSScriptRoot\Corner.cs" "$PSScriptRoot\CornerPlan.cs" "$PSScriptRoot\FuelParts.cs" "$PSScriptRoot\FuelAssembly.cs" "$PSScriptRoot\Envelope.cs" "$PSScriptRoot\EnvelopeCad.cs" "$PSScriptRoot\EnvelopeAudit.cs" "$PSScriptRoot\Chassis.cs"
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
& $csc /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /r:System.Web.Extensions.dll "/link:$SwDir\SolidWorks.Interop.sldworks.dll" "/out:$PSScriptRoot\FrcAudit.exe" "$PSScriptRoot\Audit.cs" "$PSScriptRoot\Builder.cs" "$PSScriptRoot\Module.cs" "$PSScriptRoot\Chassis.cs"
if ($LASTEXITCODE -ne 0) { throw "Audit compilation failed" }



