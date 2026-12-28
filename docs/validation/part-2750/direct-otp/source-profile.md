# OTP source profiles

## Snapshot before the fourth group

[The census](source-profile.json) records a planning snapshot for OTP 29.2.1, ERTS 17.1.4 on Windows. It uses the inventory after the first collection ports and the source manifest for the first 57 generated modules. Their SHA-256 values and selected names are part of the snapshot. To recompute against the current inventory and generated manifest, run at the repository root with the matching release.

```powershell
& "$OracleBin/escript.exe" tools/Validation/Erlang.DirectOtpCompatibility/profile_sources.escript docs/remaining-work/otp-runtime-inventory.json artifacts/otp-source-profile
```

The script verifies each original image digest and both MFA tables. It decodes the raw `Dbgi` chunk as data and never loads the inspected guest code or its debug backend. The output includes an updated `summary.json` and a detailed `modules.json` with the import gaps, features and counts of each module. The check covers all 1,321 release images and 43,369 non-metadata public entries represented in the inventory. All images supplied abstract forms. One image lacked a vendored Erlang source file. Source-only and platform-omitted modules remain in the broader inventory.

## Dependency scenarios

There were 1,162 source-backed, unregistered candidates covering 38,924 public entries after excluding generated modules, native signals, missing source and empty APIs. The comparison below also removes the collection and Core Erlang modules used as explicit assumptions from the candidate set. A candidate counts only if each static import apart from metadata and self calls has an exact selected target. This is a necessary static check. It cannot establish compiler admission, transitive startup, dynamic dispatch, error behavior or successful execution.

| Selected surface | Other modules with all static imports | Their public entries |
| --- | ---: | ---: |
| Selected inventory and 57 generated modules with the eight collection and three Core Erlang modules removed | 89 | 1,338 |
| Inventory with the first seven collections and the same generated modules | 93 | 1,409 |
| Also assume all SOFS exports | 94 | 1,445 |
| Also assume all three Core Erlang export sets | 99 | 1,451 |

The first seven collections enable `graph`, `ssl_server_session_cache_db`, `eunit_autoexport` and `eunit_striptests`. SOFS supplies the remaining imports of `beam_ssa`. The Core Erlang assumption enables `core_lib`, `dialyzer_clean_core`, `dialyzer_dep`, `sys_core_fold_lists` and `sys_core_prepare`.

Before assuming Core Erlang, `cerl` itself still imports three functions absent from this snapshot. The assumptions describe the potential downstream value of those ports. For example, dropping the assumed Core Erlang modules from the set of candidate callers changes the `io_lib` single-missing-owner count from 17 modules with 327 entries to 16 with 60.

## Syntax and source coverage

The census reports feature presence for each whole module. A module can occur in more than one category. The entry counts weight modules by their public API size. A category does not imply that every export contains or reaches the form. The broad syntax checks identify families needing a closer review against the first three generator profiles. They cannot detect every unsupported clause shape or option.

| Family needing review among the 99 modules | Modules | Public entries |
| --- | ---: | ---: |
| Arithmetic and unary or floating expressions | 44 | 1,189 |
| Blocks, if and maybe expressions | 30 | 1,106 |
| Exception expressions | 31 | 1,074 |
| Non-tail recursion | 30 | 1,035 |
| Binary, map, strict or zipped generators | 11 | 909 |
| Binary syntax | 12 | 850 |
| Short-circuit expressions | 31 | 350 |
| Record access or update | 24 | 309 |
| Dynamic or computed calls | 12 | 102 |

Three release-generated Megaco PER codecs account for 742 entries. All three combine the first six categories. Their static imports resolve to selected modules, but their binary pattern matching, generated-source provenance, dependencies on generated headers and recursive decoding need separate coverage. The next two largest related targets, `graph` and `beam_ssa`, share ten review categories and 99 public entries. Their dependency surfaces include the collection and SOFS ports.

The 25 modules without one of the broad categorical blockers still require operation-level review, including callbacks, native imports, generated declarations and source ownership. For the wider candidate population, 16 modules with 1,516 entries lack only `asn1rt_nif` as a static owner. A further 49 with 878 entries lack only `wxe_util`. Those two boundaries require real runtime services. No module here is classified as compatible or verified by its syntax or dependency counts.

## Updated census after the fifth group

The [74-module snapshot](source-profile-services.json) repeats the census with five generated plans. Its inventory already includes seven collection selections. SOFS and the three Core Erlang modules are still additional assumptions for this snapshot. The command above recomputes the profile from the files actually present during that run. A newer inventory can therefore give different counts. The fifth-group `modules.json` with the 1,321 individual rows has SHA-256 `AF3F57BB18B82DB4FAC34E1E786B583419AE6A125281BEF70115AE94D5178377`.

There are 1,145 remaining candidate modules with 38,824 public entries before excluding the assumed modules themselves. The following figures apply to the other 1,141 candidates with 38,455 public entries.

| Selected surface | Candidates with all static imports | Their public entries |
| --- | ---: | ---: |
| Inventory and generated entries without the eight collections and three Core Erlang modules | 74 | 1,247 |
| Inventory and the 74 generated modules | 77 | 1,312 |
| Also assume SOFS | 78 | 1,348 |
| Also assume the three Core Erlang modules | 83 | 1,354 |

Among the 83 candidates, 43 with 1,175 entries use arithmetic, 30 with 1,035 entries use non-tail recursion and 12 with 850 entries use binary syntax. The classes overlap. Some arithmetic forms are now lowered by the generator. The feature counts remain a planning aid. Admission requires the exact clause forms, supplied dependencies and resulting calls to be reviewed. A generated module is removed from this candidate list independently of whether its execution has been checked.

## Updated census after the sixth group

[The snapshot with 86 generated modules](source-profile-servers.json) uses the same inventory as the fifth group. The inventory includes seven collection selections. SOFS and the three Core Erlang implementations are still explicit assumptions here. Rerunning the command against an updated inventory uses its actual selected entries and the six plans found in the source manifest. The sixth-group `modules.json` contains 1,321 rows and has SHA-256 `DC59837A32689B64B575316475AEAD578AAD7E9B56487A551C4E680D9687485C`.

The remaining 1,133 candidates contain 38,767 public entries. Excluding the four assumed modules leaves 1,129 candidates with 38,398 public entries.

| Selected surface | Candidates with all static imports | Their public entries |
| --- | ---: | ---: |
| Inventory and generated entries without the eight collections and three Core Erlang modules | 65 | 1,196 |
| Inventory and the 86 generated modules | 68 | 1,261 |
| Also assume SOFS | 69 | 1,297 |
| Also assume the three Core Erlang modules | 74 | 1,303 |

All twelve additional modules came from the previous list of 83 candidates. Their exports supply the remaining imports of `mnesia_checkpoint_sup`, `ssl_dist_admin_sup` and `tftp_app`. Among the new list of 74, arithmetic occurs in 41 modules with 1,168 public entries, non-tail recursion in 30 with 1,035 entries and binary syntax in 12 with 850 entries. These are overlapping static feature counts. The dedicated node-monitor check exercises only `net_kernel:monitor_nodes/1`. The profile uses the inventory's actual selected entries for this partial module.

## Updated census after the seventh group

[The snapshot with 100 generated modules](source-profile-managers.json) uses the same inventory as the preceding two groups. The source profiler reads every group of module entries present in the manifest and rejects duplicates or incomplete entries. The 1,321-row detail file has SHA-256 `FCC2A7C752FC693C5143DA509567FFE30FBA31F3D8DEFF6803206844727B1D91`. Run the command above with that inventory to reproduce this historical scope, or with the current inventory to account for new selectable entries.

This leaves 1,119 candidates with 38,720 public entries. Excluding the four assumed modules leaves 1,115 candidates with 38,351 public entries.

| Selected surface | Candidates with all static imports | Their public entries |
| --- | ---: | ---: |
| Inventory and generated entries without the eight collections and three Core Erlang modules | 51 | 1,149 |
| Inventory and the 100 generated modules | 54 | 1,214 |
| Also assume SOFS | 55 | 1,250 |
| Also assume the three Core Erlang modules | 60 | 1,256 |

All fourteen new modules were in the previous list of 74. Among the 60 remaining candidates, arithmetic or boolean expressions occur in 37 with 1,131 public entries, non-tail recursion in 29 with 1,026 entries and binary syntax in 12 with 850 entries. These counts overlap. The three generated Megaco PER media gateway control versions alone account for 742 entries and require all three features. Static reachability does not establish that dynamic callbacks, native services or target-specific errors are available.

## Library group

[The snapshot with 111 generated modules](source-profile-libraries.json) uses the same inventory as the preceding group. All eleven additions were on the earlier list of 60 candidates. The SHA-256 of the 1,321-row detail file is `5C47671C9CF458C3F004C501228D2EE7150FF9840BF3E382D83A7A72C2A2B421`. Repeat the command above with the recorded inventory to reproduce this scope. Use the current inventory to reflect the actual selected surface after integration.

The remaining source corpus has 1,108 candidates with 38,682 public entries. Excluding the four assumptions leaves 1,104 candidates with 38,313 public entries.

| Selected surface | Candidates with all static imports | Their public entries |
| --- | ---: | ---: |
| Inventory and generated entries without the eight collections and three Core Erlang modules | 45 | 1,118 |
| Inventory and the 111 generated modules | 46 | 1,181 |
| Also assume SOFS | 47 | 1,217 |
| Also assume the three Core Erlang modules | 50 | 1,220 |

The new `inets_sup` registration satisfies the remaining static dependency of `inets_app`. Among the remaining 50 candidates, arithmetic or boolean expressions occur in 33 with 1,107 public entries, non-tail recursion in 27 with 1,023 public entries and binary syntax in 12 with 850 public entries. The groups overlap. Reachability covers static imports only. It makes no claim about callback targets, process services or functional compatibility.
