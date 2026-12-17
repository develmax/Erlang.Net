# Part 2593 • Compile Erlang source through the OTP 29.1.1 passes

The Windows release comparison matched **1,366 of 1,366 complete files** totaling **52,525,792 bytes**. Each candidate was compiled afresh. The [independent comparison](corpus/verify.py) checked the exact set of paths, reference digests and entire byte sequences, including metadata, compressed chunks and padding. It rejects hard links to the reference file.

The branch starts at `137bf47d72e34a2ac76e11bd81a67e02fb7f6636` with the historical evidence for [PR 150](https://github.com/develmax/Erlang.Net/pull/150) above merge `023f3a16cf611affc8fb781b6edcb2f1882ca17f`. The measured source changes were in the working tree. The [input inventory](corpus/inputs.json) and [built tools](corpus/tools.json) identify that tree independently of its parent commit. The OTP source pin is `ad05823719d77c8faee87348ea39513d4e2f99c5`, tag `OTP-29.1.1`. The reference checkout was read through Git.

## What was measured

| Selection | Prior equal | Equal now | Different | Unsupported | SourceRejected | CompilerError | New | Lost |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| [Full Windows release](corpus/all.txt) vs the [stored census](../part-2509-guard-chains/census/) | 854 | 1,366 | 0 | 0 | 0 | 0 | 512 | 0 |
| Same release vs the pre-integration local diagnostic | 1,366 | 1,366 | 0 | 0 | 0 | 0 | 0 | 0 |
| [PR 150 comparison](corpus/pr150.txt) vs [Part 2592](../part-2592-pr150-validation/README.md) | 50 | 78 | 0 | 0 | 0 | 0 | 28 | 0 |
| [Original controls](corpus/original12.txt) vs the stored census | 12 | 12 | 0 | 0 | 0 | 0 | 0 | 0 |

These selections overlap. [Per-file digests](corpus/independent-images.json), [grouped results](corpus/comparisons.json), [new matches](corpus/gained.txt) and the [historical worklist](corpus/worklist.json) use the same pinned paths. The [audit](audit/README.md) explains why a first instruction difference does not establish an independent file gain.

The final run took **1,572.353 seconds** with three workers and isolated scratch and output paths. The SDK was 10.0.400 and the runtime was 10.0.11. The [receipt](corpus/receipt.json) records the executable hashes and elapsed wall time. The [report](corpus/report.json) records 1,364 Erlang sources, one assembly source with a companion Erlang file (`prim_eval`), and one source generated from the BER schema (`ELDAPv3`). The latter was written outside the input tree. One generated path was relativized and its source digest added to the saved report. [Original and published identities](corpus/identity.json) distinguish them.

| Identity | SHA-256 |
| --- | --- |
| Input inventory | `3093d598a8dea84fcc8725232f076c8e86445f4f9028ad900d35a36c7cd655b4` |
| Erlang compiler | `054603d63bc4d8039504ddf0bbf944e7bdd674993a90bd40e31dda57935d44cd` |
| Corpus tool | `8b49ede16cb89897f3ec978fd56bf9ff3cf9af0a70ee64cf6153275169dcdf86` |
| Runtime | `da2ce517791f9e7fa8453e58fb71a482fad0fec0abbad32d7d3686cfe6344079` |
| `merl_transform.beam`, 17,592 bytes | `fb0f7a99ff86675ce3ed0e55bece960308b53fe61a1020e52d4f1de4c36a9994` |

[Reproduction commands and prerequisites](../../../tools/Validation/Erlang.BeamCorpus/README.md) include the module list, output retention, progress and independent comparison. The inventory records 4,314 implementation and tool inputs, 2,423 installed source inputs, 265 supplementary files and 89 public_key input files. There is no compilation result cache. The reference output is read only after the compiler returns its candidate. [The seven new modules](novel/README.md) were compiled before their reference directory existed. Separately, the [CLI](novel/cli/receipt.json) compiled the repository arithmetic example and [checked](novel/cli/check.eval) all 700 bytes, multiplication and signed zero in ERTS.

## From source to instructions

[Entry points and pass order](../../../src/Compiler/Erlang.Compiler/Compilation/README.md) describe ordinary source, profiles, hosted forms and assembly. The [translator](../../../tools/Compiler/Erlang.CompilerPasses/README.md) generated 7,191 functions across 85 Erlang modules. The [source inventory](translation/origins.json) covers 98 pinned Git inputs and six Windows distribution inputs. No compiler BEAM image was used for generation.

The final [generation](translation/generator.json) and [formatting](translation/receipt.json) produced 136 raw files identical to the earlier generation and 136 formatted files identical to the checked-in code. [File identities](translation/checked.json) preserve each stage. A [Git whitespace check](translation/initial-index.log) found one final CR each in the standalone translator project and its bootstrap definitions. Normalizing the final line endings left XML content and the sequence of definition lines intact. These two development files changed after the release tool was built. The release tool does not load either of them. [Verification](translation/verification.json) records both identities and the post-normalization rebuild and regeneration. Early scratch receipts 53 through 57 recorded a compiler path from a different staging tree. They are excluded from generation provenance. The two recorded reproductions used the actual compiler beside the generator.

## Independent output checks

- **Instructions.** All 1,366 `Code` sections matched. The [disassembler](native/instructions.eval) produced matching records for 103,748 functions containing 2,941,335 instructions. Each record includes function identity, arity, entry, instruction count and the digest of the deterministic instruction term. The [per-module table](native/modules.tsv) and [run identities](native/runs.json) separate this observation from whole-file comparison. The unchanged reference disassembly was reused by its digest, and the candidate was decoded afresh.
- **Native ERTS.** The [inventory](native/inventory.tsv) and [execution summary](native/summary.json) cover all 1,366 outputs. The harness loaded the modules and executed `module_info(module)`, including the six with an on-load function. It used separate VMs for incompatible groups. This checks identity and successful loading.
- **Selected behavior.** The [paired runs](behavior/paired.json) compare 17 candidate and reference outputs. Twelve exercises cover library functions. Five replace a compiler component in an isolated OTP process, compile [the same input](behavior/pattern_matrix.erl) and verify four values and the output digest. The [first comparison](behavior/initial.json) saw five different historical compiler digests even though the values passed. [Same-input checks](behavior/same-source.json) matched. An independent [path control](behavior/path-identity.json) demonstrates how a file attribute can change that digest. It cannot reconstruct an unrecorded historical path.
- **Managed runtime.** A [fresh pass](managed/initial.jsonl) prepared 1,363 and executed 1,357 modules without added services. [Explicit providers and isolated on-load attempts](managed/retries.json) raised the counts to [1,365 prepared, 1,359 executed](managed/summary.json). ETS storage and regular expressions succeeded. Seven `erl_ddll` primitives still block that module. Three on-load handlers require `code:priv_dir/1`, `crypto` requires `code:get_mode/0`, `pubkey_os_cacerts` requires `os:type/0` and the zstd NIF failed to load in the isolated host. Those results do not classify every export or every production configuration.



## Retained failures and focused checks

The [iteration ledger](iterations/releases.json) includes receipts, compiler and harness identities, elapsed times and comparisons on the intersections of the measured selections. The linked TSV files hold the exact paths and generated hashes. These are intermediate measurements.

| Measurement | Result | What the next check established |
| --- | --- | --- |
| Prior 78 paths | 78 equal, 78 loaded and executed | 28 new and zero lost compared with Part 2592. |
| First split scope | 5 complete before [disk exhaustion](iterations/disk-full.log), then the other 1,361 | Across the disjoint sets 1,336 matched. Only `Dbgi` differed in 30. The unfinished image contributes no result. |
| public_key and controls | 42/42 equal and executed | The build records the generated `../src/` identity. This recovered all 30 files. |
| Cross-pass selection | 109/110 equal, all 110 executed | The incorrect relocated documentation lookup changed `Docs` and `Dbgi` in `ms_transform`, with identical `Code`. |
| Documentation fix and expanded controls | 17/17, then 122/122 equal and executed | The 122 include the same 110. One file was regained and none lost. |
| Unmapped BER source identity | [Failure](iterations/rt57c.log) in one of 22 cases, then 17/17 selected cases passed | [ELDAPv3](iterations/checks.json) matched the full 99,008-byte image. |
| Complete pre-formatting comparison | [1,366/1,366](iterations/before-layout/corpus/identity.json) | The new complete release comparison independently confirmed the same output set. |

The earlier [source-level run](regression/targeted.json) had 223 failures among 983 checks that exercised the change. The [iteration summary](regression/targeted-summary.json) preserves the separate 263-case migration group. The selections overlap. Former tests of internal rewriting helpers now exercise Erlang programs, whole OTP images and execution. [The 265 source probes](regression/source-probes.json) and [1,716 independently verified input identities](regression/oracle-index.json) are test-only. The [oracle manifest](../../../tests/Erlang.Tests/Resources/Compiler/otp-29.1.1-compiler.tsv) contains source and BEAM digests. It is read by the tests after compilation.

[Migration receipts](regression/migration/receipts.json) preserve the missing helper types, omitted fixture resources and unresolved test dependencies. Two images matched bytes while the VM test lacked explicit imports. The selected cases passed after attaching those dependencies. Thirteen raw checks regained their original embedded resource. Subsequent checks corrected an annotation evaluation session and added the missing reference digest for the two-payload trim control. The cases for malformed active and skipped conditionals follow the recorded [OTP outcomes](regression/conditional-branches.log).

## Project regression

The [catalog](regression/catalog.json) retains all 10,718 prior test names and adds sixteen. [Full test report](regression/full-managed.json) and [coverage](regression/coverage.json) give the actual results. The local listing partitions contain 1,695 terms cases, 1,178 tooling cases and 7,861 platform cases. These counts do not represent GitHub Actions results.

```powershell
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
pwsh -NoProfile -File tools/validate.ps1 -Part All -TestRuntimeVersion 10.0.11
```

The initial build hit [MSB3027 and MSB3021](regression/file-lock/stdout.log) when a regeneration task held the style checker DLL open. No tests ran during the failed build. The [unlocked retry](regression/layout/resume.json) passed the build, library checks and backend examples. It [reported eight layout differences](regression/layout/stderr.log). The repository formatter corrected those files. The full Roslyn syntax trees [matched before and after](regression/bindings/syntax.json), including all method bodies. The 25 raw Erlang strings also matched. The [continuation](regression/continued/resume.json) kept those completed library checks and ran source-plan preflight, rebuild, formatting and the remaining validation steps. The earlier and later steps form one package gate. The original script is unchanged.

The [source plan preflight](regression/bindings/initial.json) initially identified three old map-observer bindings. The [corrected plans](regression/bindings/plans.json) passed all thirteen checks. The [stale dependent native binding](regression/bindings/before-native-link.json) was refreshed. [All 5,401 raw source and evidence bindings](regression/bindings/bindings.json) and [4,838 resource dependencies](regression/bindings/resource.json) passed. The four workflow files changed only in six source-plan digest values. The [gate input inventory](regression/gate-inputs.json) distinguishes changes to source from subsequent documentation. Snapshots of diagnostics replace private filesystem roots with labels. The receipt indexes keep the original log hashes.

[Source commit](audit/committed.json) `d919def3c4ff1b295eebe825c5db5e16e9b79760` differs from the earlier [input tree](audit/source-tree.json) only by the test manifest. The [first full run](regression/initial-managed.json) passed 10,722 and failed 12. Ten failures came from missing independent digests for inputs with `-compile(no_ssa_opt).` The initial capture missed variants behind disabled-optimization branches. Compiling the actual variants with pinned OTP added twelve pairs ([final inventory](regression/oracle-final.json), [native log](regression/native-disabled.log)). No earlier assertion was removed. The [isolated rerun](regression/ten-tests.json) passed all ten. Its first build used an intermediate directory shared across references and failed with CS0006. Scoping the path to the test project and providing the matching runtime and dependency manifests resolved the build and host errors.

[Full coverage](regression/full-managed.json) combines the original passes and the 24 successful retries, preferring rerun results for all overlapping names by exact name. [Selection](regression/selection.json) and [coverage](regression/coverage.json) identify the inputs, 10,734 unique tests, 16 additions and zero losses. This is a combined report. The remaining two failures showed that standalone preparation admitted external fun literals without an explicit factory. Commit `d80bded7508b45bb4de0ba6f7efa82f1665750b3` restored the strict decoder. `PrepareWithDeferredExports` explicitly selects late resolution. [Focused checks](regression/loader/result.json) include both negative policies and successful invocation. No compiler pass changed after the complete comparison. [The only assembly input](regression/loader/assembly.json) was recompiled and compared after this loader change. The full-release measurement remains tied to the recorded binaries.

A stale raw hash for `BeamModule.cs` blocked readiness. Two stale inputs in the async validation plan blocked the catalog continuation after 1,321 catalog and nine native cases passed. Refreshed only the affected source bindings and plan pin. The [initial diagnostics](regression/catalog-stop/) and [updated bindings](regression/loader/bindings.json) preserve both outcomes. The [remaining validation steps](regression/tail/) used it as the readiness input. The [initial incremental check](regression/incremental-stop/) encountered stale generated files after rebuilding the loader. With dependencies aligned, the unchanged incremental check, disabled preprocessing failure, clean rebuild, catalog, local library packages and CLI readiness passed. [Initial GitHub failures](regression/ci-initial.json) included two Windows ETS timeouts. [Seven focused ETS checks](regression/ets.json) passed locally with original timeouts. Remote validation is separate.

[Registered MFAs by module](registered.json) and [readiness delta](readiness-result.json) use [the immutable Part 2592 test snapshot](../part-2592-pr150-validation/regression/full-managed.json). Registration and compatibility classifications did not change.
