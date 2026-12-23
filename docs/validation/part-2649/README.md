# Part 2649 verification on Windows x64

Base 0f865c21f, .NET SDK 10.0.400, test runtime 10.0.11 and OTP 29.2.1. No native collection or public NuGet upload is implied by the local package checks.

## Delivery

* [Release build](solution.txt) from `dotnet build Erlang.Net.slnx --no-restore -c Release -m:1 -lowPriority -v:q` after restoring the solution. The managed self-test of Erlang.NifNativeBackend passed. Debug builds of Erlang.HaltProbe and Erlang.PortProbe supplied the paths used by the test harness.
* [SDK matrix](matrix.txt) from `pwsh -File tools/validate-erlang-sdk.ps1 -NoBuild -Oracle $Oracle` with the path to OTP 29.2.1 erl.exe. The output omits the temporary directory line. The standalone reader checked orders:main/1, pricing:total/2 and rejection of a truncated file. Its output contained Erlang.Beam.Format, Erlang.Terms, Erlang.Serialization and the consumer. No runtime or compiler assembly was present.
* [Package catalog](catalog.json) from `dotnet msbuild tools/Build/PackErlang.proj -m:1 -lowPriority "-p:PackageOutputPath=$PWD/artifacts/feed2649"`. All 50 archives passed CRC checks. Checked internal dependency closure, no compiler leak into ordinary library assets, CLR and BEAM package separation and the absence of a VM dependency in Core.
* Extracted the local archive with SHA-256 `569333DFEBEE67B7BAD5F67C008520A69B63DAA723847DB22AC9242F92BD56FD`. Clr, Beam and Both each returned 42. The format consumer inspected the exported module successfully. The archive and caches stay outside Git.
* [Source inputs](checkplans.json) list nine manifests. Verified 21,167 entries including shared paths across manifests. Recomputed SHA-256 in each declared mode and checked Bytes where present. [Resource529](resource.json) also passed its dedicated passive verifier. Source verification does not assert a new original native observation.

## Regression protocol

[Initial results](initial.json) retain the four failures with repository-relative paths. The first run overlapped local builds. Two binary tests still addressed validation classes after register operations moved. Corrected the target names without changing the inputs or expected exceptions. [Targeted confirmation](opaque.txt) passed. Two string tests timed out. A separate two-case run passed the standard string test and timed out on Jaro while the other lanes were active. Disabling quick JIT for loops also failed to resolve Jaro. All final lanes use ordinary JIT settings and unchanged time limits.

The local Release runner follows the repository's runtime-shards.py block partition. Workspaces have separate test output, temporary files, artifacts and provider directories. Each provider was prepared with tools/prepare-regex-provider.ps1 using the pinned archive (6,427 verified files). Source and tool directories are shared. The host command is `dotnet exec --fx-version 10.0.11 tests/Erlang.Tests/bin/Release/net10.0/Erlang.Tests.dll`. First list with `--list --report catalog.json`. Then use `--report partial.json` and one --block argument per selected block.

| Lane | Blocks |
| --- | --- |
| terms | terms |
| tooling | tooling |
| platform | compiler, native, otp, ports-distribution, processes |

All three groups were rebuilt or restaged from the same final Release output. Terms and tooling used separate workspaces. Platform ran after both finished. No case was substituted from an earlier run. The local join checked all 28 output DLL hashes, identical full catalogs with 10,746 names, exact block sets and ordered selections, empty ExactCases, zero failed cases, each row's status, disjoint names and complete coverage before constructing the ordered [full report](full.json). See [assembly and input digests](coverage.json). The report bytes match the ReportSha256 there.

| Final group | Passed | Failed |
| --- | ---: | ---: |
| terms | 1,696 | 0 |
| tooling | 1,189 | 0 |
| platform | 7,861 | 0 |
| Total | 10,746 | 0 |

## Readiness

The first CLI attempt detected obsolete source bindings after extraction. Updated current paths and hashes in the MFA and native ledgers and added the split implementations to the MFA source bindings. No classifications or reference observations changed. [Early verification](bindings.json) passed. Ran the Release Erlang.Tool.dll with `readiness docs artifacts/tests.json artifacts/readiness2649`, then refreshed MODULE_READINESS.md and module-readiness.json. The immutable [part 2636 snapshot](../part-2636-literals/full.json) had 744 registered MFAs. The extra registration in the comparison already existed in the starting branch. Both the starting and final module reports have 745 MFAs in 22 modules, 180 verified, 526 needing verification and 39 known differences. These results concern the local catalog, not the complete OTP distribution or the remote workflow matrix.

The only C# change following full execution was a blank line inserted before a local function in BeamFile.Read by Erlang.Style. The token sequence is unchanged. The scoped layout check passed, the format project was rebuilt and the isolated Inspect application passed with that DLL. Full report and demonstration archive digests identify the tested pre-formatting binaries. Source manifests were checked again after formatting.
