# Part 2590 — scoped OTP parse-transform validation

Reference: Windows OTP 29.1.1, source commit ad05823719d77c8faee87348ea39513d4e2f99c5. The standalone patch is based on main e5de79a08 and excludes the register-allocation changes from PR #150. Publication is draft review only.

## Reproduction

- Focused builds: dotnet build PROJECT -m:1 -v:q --no-restore -p:BuildProjectReferences=false for the runtime core, compiler, scanner oracle probe and compact compiler regression host. Project references were reused to bound memory.
- From the scanner fixture directory run the OracleProbe project with the fixture directory argument, then repeat with the file flag; see [fixture commands](../../../tests/Erlang.Tests/Fixtures/CommentScanOtp2911/README.md).
- The standard boot child supports ERLANG_TEST_COMMENT_SCAN_STANDARD_BOOT=1 with its pinned original Windows OTP admission and an isolated output directory. It uses real file and logging services rather than the unit-only boundary adapters.
- Compiler harness case: compiler/beam/runs-generated-parse-transform-with-selected-dependencies. It covers fresh and prepared-provider emission, the consumed directive, rejection of an unpublished provider and rejection of unsupported form changes.

## Outcomes and limits

| Evidence | Result |
| --- | --- |
| Fresh-main focused checks | Four targeted builds passed with zero warnings/errors; scanner 88/88 pure and 32/32 file-adapter cases; tracked fresh/prepared transform regression passed. Subsequent layout normalization preserved every Roslyn syntax token text and kind across all twenty touched C# files. |
| Pinned native scanner oracle, development checkout | 88/88 in-memory and 32/32 file values and exception reasons. |
| Actual Windows OTP service host, development checkout | 32/32 file cases through original file and logging services. |
| Original erl_features in the authentic host | 15/15 native values/reasons; no feature configuration injected. |
| Prepared-host real quote/qquote | Direct image executed with 3/3 identical native results; distinct binaries. |
| Full source-built hosted merl_transform | 32/32 annotated forms matched after removing only the consumed directive; input matched the direct preprocessor. |
| Direct image versus Windows release | Managed 17,852 bytes, SHA-256 6297FC0BBFA56E9F7D8276AEA7B1A31F2A88959DD21825B0E55993D91A06C7C9. Original 17,592 bytes, SHA-256 FB0F7A99FF86675CE3ED0E55BECE960308B53FE61A1020E52D4F1DE4C36A9994. Not byte-identical. |

No original output bytes were used to build the candidate. This scope did not rerun the complete platform/package matrix or produce a new full test report. Existing generated readiness numbers remain historical. Complete stacks and platform coverage are not claimed. Required current-head CI and review remain gates.

No binaries, private paths, logs, dumps or raw transform scratch data are included here.

## Passive source admission

The first PR head was blocked before build by the live source-admission seals. At the final local checkpoint, the unchanged official readers passed Resource529 (6,894 dependencies), Focused source admission (all 13 plans), and MFA/native raw bindings (5,400 evidence/source rows). No native protocol or product VM was executed by those checks. The active manifests retain every previously reviewed input, update exact changed-source and dependency digests, and add the five reviewed source files where whole-source closure is required. Only existing checksum literals changed in the three affected workflows; no historical snapshot or verifier was changed.

The unchanged official Pending generator reproduced three stronger existing-file modes even on a clean snapshot of main: nif_bridge_layout.c, nif_bridge_platform.c and nif_process_host.c under tools/Native/Erlang.NifNativeBackend/native move from TextLF to BinaryExact. Git reports text unset for each path, and the Git blob and Windows checkout bytes and SHA-256 remain identical. The new source-only plan therefore retains the official modes without changing the native sources or broadening the runtime claim.
