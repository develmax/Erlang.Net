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

- [Recovery run](https://github.com/develmax/Erlang.Net/actions/runs/51590993596) verified both SHA256SUMS entries and compared the repackaged payload with the originals. VsixPub0038 confirmed upload through OIDC with VSIXValidatorWarning03 acknowledged only for 0.1.1. Uploaded SHA-256 was `2BE133868B72AC00ECD735FAFE2FBA37272E9DEDD0163AE5859D4F6ED8C797F2`.
- [Windows packaging check](https://github.com/develmax/Erlang.Net/actions/runs/51591570208) ran `dotnet msbuild src/Integration/Erlang.Net.VisualStudio/Pack.proj` with the released server files. Verified the asynchronous debugger build, installer metadata and three templates. CS1701 warned about the VS threading assembly version. No interactive IDE test.
- Local staging ran `dotnet ../vsretry-check/tools/Build/Erlang.Delivery/bin/Debug/net10.0/Erlang.Delivery.dll test` from the extracted source tree. Release version, restoration, dependency, selection, integrity and VSIX tests passed.
