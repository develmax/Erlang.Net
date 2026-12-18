# Part 2595 • Compiler inputs beyond the Windows release

The implementation commit is `20b108a124cc24f92475816ae6135068bb7a2111` on top of `eff4a24a27729b40cc59279d0a45af465eb1751f`. Commit `2d236c7423124389e2e88811333cbbe4daba0bf0` refreshes one MFA source hash. The test oracle is Windows OTP 29.1.1 with source tag `ad05823719d77c8faee87348ea39513d4e2f99c5`. The SDK was 10.0.400 with runtime 10.0.11.

## Build-time transforms

The [subject](transforms/path_subject.erl) uses two independent providers in order. The first calls an imported helper. The last maps 41 to 42. The [file hashes](transforms/files.json) compare deterministic compilation with the same providers. The [old CLI](failures/forms/before.log) rejected the path. The [focused tests](focused/tests6.json) exercise path precedence, missing providers, generated providers and the source pipeline. Use trusted paths only. This host resolves static imports and does not implement OTP code server autoloading for computed names or pending on-load handlers.

## ASN.1

The previous schema writer covered two of the six independent inputs. The OTP translation produced [matching source, header and whole BEAM](asn1/variants.json) for all six. Compile each input in a private directory with `asn1ct:compile(File,[ber,legacy_erlang_types,noobj,{outdir,"."}])` and then `compile:file(Source,[binary,deterministic])`. The .NET side uses `--generate-asn1` followed by `compile-beam`. Each candidate encoded and decoded the corresponding Packet value on ERTS. The log for each schema records its encoded octets. The generated code includes automatic and explicit tags, bounded integers, DEFAULT, optional fields and SET.

[Import comparison](asn1/import.json) exercises an independent type imported from another schema. The regression also checks the deterministic Consumer BEAM and rejection without Base. [Early failures](failures/asn/) cover primitive dispatch, import freshness and missing imports. The virtual database stores private ETS snapshots. Disk database interchange, all encoding rules and arbitrary schema coverage remain outside this measurement.

[Pass identities](generation.json) cover 137 main compiler files and 35 ASN.1 files. Regeneration uses [the documented staging process](../../../tools/Compiler/Erlang.CompilerPasses/README.md). The old EPP translation overflowed while regenerating itself. A temporary change to one generated arm bootstrapped the new generator. The checked-in source is the generator output.

## Target options

The [recipe inputs](../../../tools/Validation/Erlang.BeamCorpus/Inputs/recipes/) preserve upstream notices and contents. The adapter reads the ten explicit target recipes in kernel, compiler, dialyzer and asn1. Directory-wide flags, installation roots, versions and generator bootstrapping still need the Windows distribution profile. This reader covers the selected variable assignments, -D, -I and subst syntax. It does not run shell code or implement general GNU Make.

The [first check](focused/target1/report.json) matched 15 of 16. Only CInf differed in erl_epmd. The compiler driver prepends definitions in erl_compile:parse_generic_option/3. [The repeat](focused/target2/report.json) matched both erl_epmd and kernel. A renamed synthetic rule proves ordering, include insertion and removal of inline without matching an OTP module name.

## Independent libraries

The [input inventory](libraries/inputs.json) pins each checkout and every included source and header. Copy src/*.erl, src/*.hrl and include/*.hrl into an isolated input directory, rejecting duplicate basenames. Compile each source with binary and deterministic options in OTP and with Erlang.Tool compile-beam on .NET. No project build hooks run. Compare complete byte arrays. The [first run](libraries/third1.json) and [second run](libraries/third2.json) share their input and oracle hashes.

| Library | Initial equal | Final equal | New | Lost |
| --- | ---: | ---: | ---: | ---: |
| [JSX v3.1.0](https://github.com/talentdeficit/jsx/tree/bb9b3e570a7efe331eed0900c3a5188043a850d7) | 9 | 9 | 0 | 0 |
| [Ranch 2.2.0](https://github.com/ninenines/ranch/tree/9c8520ab8e9c6f3890ac3251d04fbe0b9514940f) | 17 | 17 | 0 | 0 |
| [Cowlib 2.14.0](https://github.com/ninenines/cowlib/tree/d0ab49ed797e5bb48209825428d26947d74aabd5) | 23 | 25 | 2 | 0 |

The two initial process crashes in [HPACK](failures/cow_hpack.log) and [QPACK](failures/cow_qpack.log) occurred while recursively building a token list in epp. The [targeted repeat](libraries/retry1.json) includes an independent function with a 26,000-element tuple. The final library report includes both recovered files plus fresh compilation of the other 49. All 51 final files were loaded and module_info(module) checked in ERTS. The separate behavior probes exercised [JSON](libraries/jsx/otp.test.eval), [transport option normalization](libraries/ranch/otp.test.eval) and [Base64URL, HPACK and QPACK](libraries/cowlib/otp.test.eval). They establish no full application or managed-runtime equivalence.

## Validation history

[Six focused cases](focused/tests6.json) passed. The prior [mismatched-schema case](focused/tests2.json) attempted to include an unavailable header before reporting an incorrect ASN.1 module name. The adapter now checks the generated declaration before preprocessing. All [13 source admission checks](admission/pass1.json), [six workflow binding tests](admission/bindings.log) and [4,877 resource dependencies](admission/resource.json) passed. The [stale MFA hash](admission/mfa.json) was updated and the [5,401 evidence rows](admission/mfa2.json) passed. No native execution follows from those checks.

The incomplete [initial run](failures/headers/report.json.progress.jsonl) omitted [ten source inputs](failures/headers/missing.json). Its erlang.beam differed in Dbgi and Docs. The run was stopped and its incomplete comparison retained. All [2,777 build inputs](corpus/inputs-verified.json) were checked against the [previous inventory](../part-2593-compiler-passes/corpus/inputs.json). The corrected run uses a new output tree and no compiler result cache.

## Release acceptance

[The uncached release build](corpus/receipt.json) used three workers for 1,332.147 seconds. [The complete selection](corpus/all.txt) has the same paths as Part 2593. Only input order changed. The [compiler report](corpus/report.json) and [independent byte comparison](corpus/verify.log) matched all 1,366 images and all 52,525,792 bytes. Equal 1,366, Different 0, Unsupported 0, SourceRejected 0, compiler errors 0. No previous matches lost or new matches gained on this set.

The [native summary](native/summary.json) records fresh preparation, disassembly and [module_info execution](native/executed.json) in Windows ERTS. The function instruction digest for 103,748 functions and 2,941,335 instructions matches [the previous reference digest](../part-2593-compiler-passes/native/summary.json). The 17 [paired behavior probes](native/paired.json) compared outputs and exit status on the same inputs. Reuse the [native scripts and scopes](../part-2593-compiler-passes/native/) in their original order when recomputing the digest. Managed loader coverage is separate.
