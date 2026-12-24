# Branding checks

Windows, .NET SDK 10.0.404, isolated source subset.

- `dotnet run --project tools/Build/Erlang.Handbook -p:NuGetAudit=false` generated six HTML pages with mark.svg in both header and favicon and six Wiki chapters referencing the repository SVG.
- `dotnet pack src/Integration/Erlang.Net.Templates -p:NuGetAudit=false "-p:CustomAfterMicrosoftCommonTargets=$PWD/tools/Build/PackageIcon.targets" -o artifacts/packages -v:q` produced a package containing erlang-net.png with a matching nuspec icon.
- `dotnet msbuild src/Integration/Erlang.Net.VSCode/Pack.proj -v:q` with fixture server files verified staging only. Node deep comparison confirmed the icon was the only JSON change. Staged and source PNG SHA-256 both ABBEE97B9499DB99DC4909C559856672B5359556CF9206AFBC96F171C0DC9E5A.
- `dotnet run --project tools/Build/Erlang.Delivery -p:NuGetAudit=false -- test` passed. `dotnet run --project tools/Build/Erlang.Style -p:NuGetAudit=false -- --write .` changed zero files.

No live publication or interactive editor tests. Full VSIX and package verification runs in CI.

## Review follow-up

[Windows packaging at a498b3a](https://github.com/develmax/Erlang.Net/actions/runs/51566478275/job/159378014492) built and verified both VSIX files and 52 NuGet packages, including their icon bytes. Orders returned 42 in all four framework/backend cases. The separate macOS arm64 job was cancelled and collection skipped on this run.

Moved both validation messages to DeliveryErrors. Reran `dotnet run --project tools/Build/Erlang.Delivery --no-restore -- test` and `dotnet run --project tools/Build/Erlang.Style --no-build -- --check .` locally. Both passed.
