# Part 2598 - Windows release build inputs, 2026-12-18

Source commit 6f6aaf2fd9e05fb84b80a090e5be4559e7af4607, parent a87c40c840d00731a91125c6ce3a6871008940c5. Reference OTP-29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. Measurements were made on the working tree before committing. The receipts record the parent and the actual executable hashes.

## Input comparison

Checked each of the 96 [recipe inputs](../../../tools/Validation/Erlang.BeamCorpus/Inputs/recipes/README.md) against git show at the pin. The external job supplies both build roots, the prebuild compiler version, target, configured wx driver availability and warning policy. Source rules determine the platform compiler version, application versions, search paths, macros and ordered options. The reader implements the expressions needed here without running arbitrary make commands. Source staging and generator selection remain separate.

Build Erlang.CompilerPasses, Erlang.BeamCorpus and Erlang.Tests with the .NET 10.0.400 SDK using dotnet build -m:1 --no-restore --no-dependencies against prepared dependencies. The [diagnostic probe](profile-probe.cs.txt) takes the corpus assembly, inventory report, installed tree and output path. It serializes public profile properties before binding physical headers, preserving term values as ETF. Only paths from the inventory select inputs. All 1,366 profiles across 34 applications and 56 working directories match the parent. The [summary](summary.json) records hashes and input deltas.

## Focused results

- Run Erlang.Tests using the ExactCases in [focused.json](focused.json). All 13 selected tests passed. Source admission passed [13/13](admission.json) after refreshing hash pins. Checked changed C# layout separately.
- Use BeamCorpus with --modules-file [modules.txt](modules.txt), three workers and no result cache. All 91 complete files matched in 51.68 seconds. After unifying target lookup rerun the overlapping [11 targets](targets.txt), all equal in 17.27 seconds. The combined comparison reread the 80 earlier files and 11 refreshed files against the installation. Equal 91, Different 0, Unsupported 0, SourceRejected 0. No gains or losses against the prior accepted cohort. This is a staged sample covering all working directories.
- Pinned ERTS loaded and ran module_info on [91 modules](executed.json). Disassembly rows agreed for 5,549 functions and 131,657 instructions. One paired [asn1ct_func execution](behavior.json) agreed on generated codec and output. Module loading alone does not verify exported APIs.
- Full regression, readiness regeneration and a fresh uncached 1,366-file build are pending the connected gate. The profile comparison does not establish whole-file acceptance.

## Initial failures

[Satellite resources](failures/culture.txt) hid included make fragments. Disable culture inference. [Expansion](failures/expand.txt) required interpreting the EBIN working directory without spawning a shell. The [first profile differences](failures/delta.json) exposed lost wx source subdirectories and redundant Megaco attribute ordering with bare definitions. Preserve the source relative to the actual build directory and account for ordered definitions. The [test compilation](failures/test-build.txt) used a constant expression with a computed application version. Keep the expected value in the fixture. [Initial admission](failures/admission.json) records obsolete source seals.
