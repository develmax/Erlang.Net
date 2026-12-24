# Part 2695 validation

PowerShell 7 with locally cached YamlDotNet 16.3.0 parsed nine guarded jobs and three Visual Studio PowerShell steps without errors. This is a syntax check only.

```powershell
$ErrorActionPreference='Stop'
Add-Type -Path "$HOME/.nuget/packages/yamldotnet/16.3.0/lib/net8.0/YamlDotNet.dll"
$yaml=[YamlDotNet.Serialization.DeserializerBuilder]::new().Build().Deserialize[object]((Get-Content -Raw .github/workflows/delivery.yml))
if ($yaml['jobs'].Count -ne 9) { throw 'Expected nine jobs' }
foreach($j in $yaml['jobs'].Keys){if($yaml['jobs'][$j]['if'] -notlike '*-vsretry.*'){throw $j}}
foreach($s in $yaml['jobs']['publish-visualstudio']['steps']){if($s['run'] -and $s['shell'] -ne 'bash'){[void][scriptblock]::Create($s['run']); $s['name']}}
```
