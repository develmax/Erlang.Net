# Branding checks

Windows, .NET SDK 10.0.404, isolated source subset.

- `dotnet run --project tools/Build/Erlang.Handbook -p:NuGetAudit=false` generated six HTML pages with mark.svg in both header and favicon and six Wiki chapters referencing the repository SVG.
- `dotnet pack src/Integration/Erlang.Net.Templates -p:NuGetAudit=false "-p:CustomAfterMicrosoftCommonTargets=$PWD/tools/Build/PackageIcon.targets" -o artifacts/packages -v:q` produced a package containing erlang-net.png with a matching nuspec icon.
- `dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj -v:q` with fixture server files verified staging only. Node deep comparison confirmed the icon was the only JSON change. Staged and source PNG SHA-256 both ABBEE97B9499DB99DC4909C559856672B5359556CF9206AFBC96F171C0DC9E5A.
- `dotnet run --project tools/Build/Erlang.Delivery -p:NuGetAudit=false -- test` passed. `dotnet run --project tools/Build/Erlang.Style -p:NuGetAudit=false -- --write .` changed zero files.

No live publication or interactive editor tests. Full VSIX and package verification runs in CI.
