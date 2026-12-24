# Delivery verification

Historical GitHub Actions results on e5a9560d0143d554b65fc24e7f3ed67484c4ce1a:

- [Delivery](https://github.com/develmax/Erlang.Net/actions/runs/51540385018) built both solutions and checked the eight extracted standalone archives on four platforms. The SDK 11 stage created 102 package and symbol archives.
- [Consumer log](https://github.com/develmax/Erlang.Net/actions/runs/51540385018/job/159293480149) for `dotnet run --no-build --project tools/Build/Erlang.Delivery -- build v0.1.1 --separate-examples` recorded Orders returning 42 on net10.0 and net11.0, each with CLR and BEAM. The version is for the dry run only.
- [Interop](https://github.com/develmax/Erlang.Net/actions/runs/51540385111) ran `./examples/Interop/run-sketches.ps1` with both SDKs successfully.
- [Tooling](https://github.com/develmax/Erlang.Net/actions/runs/51540385042/job/159287710294) failed the source layout check.

Local Windows SDK 10.0.404, isolated staging copy:

```text
dotnet run --project tools/Build/Erlang.Style -- --write .
Source layout: 5 files updated
dotnet run --no-build --project tools/Build/Erlang.Style -- --check .
Source layout: 0 files need formatting
dotnet run --project tools/Build/Erlang.Delivery -- test
PASS release versions, restoration, dependency order, selection, integrity and VSIX
```
