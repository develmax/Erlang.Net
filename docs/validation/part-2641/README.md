# Part 2641 · Runtime and compiler differences on OTP-29.2.1

Local Windows x64 validation on 2026-12-22. The updater checkout starts at 1878b1d50 and keeps OTP-29.1.1 (ad05823719d77c8faee87348ea39513d4e2f99c5). The [part 2640 candidate](../part-2640/README.md) supplies the admitted OTP-29.2.1 installation (6c3c93a67d57d665c2fe204fcf587cb22eaf328f), generated compiler, headers and recipes. The changed runtime files were copied into that isolated candidate. No baseline or promotion change.

## Four runtime findings

* The empty init placeholder blocked code startup. Only the recorded bootstrap image and descriptor can be replaced in this case. The new image must export boot/1. A synthetic incomplete image was rejected.
* io failed at erl_parse. The selected dependency set now includes the scanner, annotations, preprocessing and formatting dependencies used by the samples.
* dets failed at dets_server. Its selection includes the server and supervision dependencies. Both selections opt into registry resolution on trusted original BEAM images. Strict Beam still rejects the parser without dependencies. Missing or undeclared selected calls are rejected at startup. A missing external call yielded undef. [Registry imports](managed.json) identify deferred lookups, without guaranteeing all are available.
* The authenticated erts_internal export table selects the built-in arity. The pin test checked /2 on 29.1.1 and /4 on 29.2.1 in both backends, including is_builtin and the callable exact /2 interface. The new comparator handles exact and equality-only flags, nested bitstring lengths and badarg for invalid flags.

The [audit](managed.json) compared 29 independently started Managed selections with 1,366 original images. It matched 1,597 exports excluding module_info, with no extra or missing entries. All 14 ETF sample groups matched, including code:objfile_extension, io:printable_range, dets:info on an unknown table, erl_parse:abstract and io_lib:format. ERTS supplied 31 × 31 × 4 comparisons for each of Managed and original BEAM with the .NET primitive. Both matched 3,844/3,844. This does not cover every term, file operation, server lifecycle or I/O protocol.

## Why the 165 files differ

All differing shipped images report compiler 10.0.4. The release installation contains compiler 10.0.10. We compared the C# target output with that compiler and isolated individual upstream changes in separate diagnostic VMs. The [per-image table](attribution.tsv) assigns every path once.

| Upstream change | Files | Changed Code |
| --- | ---: | ---: |
| [Disable destructive update](https://github.com/erlang/otp/commit/fd6dda7f95a5e09fe801067548047e6cba800956) alone | 154 | 150 |
| [Preserve signed zero in addition](https://github.com/erlang/otp/commit/17d507511192b5b6f0750727808c280d22935f40) | 2 | 2 |
| [Disambiguate function and callback docs](https://github.com/erlang/otp/commit/e83fda33a68aae3b014f6845bf9dd8ef12195bb9) alone | 8 | 0 |
| Both destructive update and docs in supervisor | 1 | 1 |

Recompiling the shipped abstract forms with the target compiler and recorded options (without rerunning parse transforms) matched the C# target in Code, AtU8, Line, LitT, ImpT, ExpT, LocT and structural fun entries for all 165 cases. Reversing just the beam_ssa_opt change recovered 151 shipped Code chunks. Reversing just the beam_ssa_type change recovered the remaining two in asn1ct_imm and megaco_binary_term_id_gen. Four identical Code chunks index a changed atom. The inplace hint became copy in cdv_wx and observer_wx, and reuse in test_server_sup and digraph. Code equality alone misses these changes.

The 151 changed Attr chunks differed only in the derived vsn. Each changed vsn and each fun old_uniq was checked against beam_lib:md5 following beam_asm. Of 134 changed FunT tables, 117 changed structural fields and 17 changed only old_uniq. Recompiling the actual sources with target and prior beam_doc reproduced the respective nine Docs terms after removing only source_path. The controls compare specified chunks and decoded terms. Reprocessing abstract forms changes metadata and cannot prove whole-file equality. The updater leaves both optimizer fixes enabled in their target configuration.

## Repeated image checks

| Compilation profile | Whole files | Code chunks |
| --- | ---: | ---: |
| [Target passes](target.json) | 1,201/1,366 | 1,213/1,366 |
| [Base passes on prebuilt and four target platform files](profiles.json) | 1,365/1,366 | 1,366/1,366 |
| [Same partition with fresh target schema generation](regenerated.json) | 1,366/1,366 | 1,366/1,366 |

The independent verifier rejected the first two profiles as expected and accepted the third. The base compiler 10.0.6 approximates the Windows prebuild. Its only mismatch among 1,362 files was ELDAPv3 (Attr and Dbgi). Target ASN.1 generation rebuilt this schema-only input. The four platform inputs are prim_eval, megaco_flex_scanner, megaco_flex_scanner_handler and gl. No result was selected by matching a reference hash. All three per-path reports match the preceding run byte for byte. Promotion remains disabled.

## Reproduction

Use the [corpus phases](../../../tools/Build/Erlang.OtpUpdate/README.md) and [diagnostics](../../../tools/Validation/Erlang.OtpUpdateAudit/README.md). This run used the individual builds and gates, including verify-managed.py, --load-managed, verify-loading.py, verify-release.py after, profiles, compare and test-pass-differences.ps1. The diagnostic controls read the previous target artifacts while the full repeat ran. The [repeat checks](repeat.json) bind the results to the repeated inputs and outputs.

The C# driver prepared, generated, compiled and initialized all 1,366 definitions. Rebuilding the driver with the final startup guard and reloading the same assemblies produced an identical initialization log. Direct queue:reverse/1, gb_trees:lookup/2, gb_sets:is_element/2 and ordsets:union/2 calls matched OTP twice. The audit does not run all exports or on_load handlers.

SDK 10.0.404 was available locally. The repository requests 10.0.400. The scope excludes the full solution suite, unrelated fixture and transfer gates, hosted CI, other platforms and publication.
