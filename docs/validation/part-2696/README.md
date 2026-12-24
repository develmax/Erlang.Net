# Part 2696 — Editor packages

- Ran `dotnet build tools/Build/Erlang.Delivery --no-restore -v:q` and `dotnet Erlang.Delivery.dll test` with the staged delivery tool. Both passed.
- The [Windows dry run](https://github.com/develmax/Erlang.Net/actions/runs/51594598127) packaged both VSIX files with the verified 0.1.1 server and checked version 0.1.2 in both manifests, the VS Code package version and public flag, and the amd64 and arm64 Visual Studio installation targets. Publishing was skipped.
- These checks cover package structure. Native Arm64 IDE execution remains unverified.
