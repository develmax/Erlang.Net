# Part 2167 — Event columns, protected calls and transferred records

Base 709483d37b2c744752fbb28e0b60bac91b3c36a2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 1D1A2FB1D01BD65A83BF1FCC3B78C13EC43B0F97165E3314B458F1102F8BCE96, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [34-path sample](package/byte-check.json) | 4 | 30 | 0 | 0 | 26.156 |
| [Earlier matches](controls/byte-check.json) | 763 | 0 | 0 | 0 | 211.642 |

New whole-file matches are dtls_client_connection, dtls_server_connection, tls_client_connection, tls_server_connection. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, the gains from Parts 2149 to 2166, and 535 additional paths from Part 2159. prim_eval uses the assembly input. Total 767 equal and 30 different on 797 distinct paths. These measurements exclude 569 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

A [complete diagnostic snapshot](../part-2161-guarded-scans/census/README.md) now covers the 1,366 paths on the earlier Part 2159 compiler. It is recorded separately from this measurement.

## Instructions and behavior

[Normalized functions](delta.json) increased from 368 to 418 of 1087 on a mixed baseline of 30 residuals from [Part 2166](../part-2166-ber-cursors/README.md) and four paths from Part 2159 diagnostic groups 1 and 2, with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 6 pairs. Release probes checked callback mode, rejected initialization, valid and malformed trace arguments and DTLS entry returns. No live network connection was used. Two independent fixtures exercised event alternatives, invalid map operands, improper lists, local and exported record checks, nested immutable updates, failed matches and record errors. All six pairs produced identical output. The independent [fixture diagnostics](initial/package/) still differ in instruction layout, including label numbering. The strict listings match 2 of 14 functions in beam_event_columns and 8 of 12 in transferred_products. No library-wide behavioral claim follows from these checks.

## Local validation and failures

The [parent compiler](initial/parent-focused.log) failed the transfer assertion. [Build b](initial/b-build.log) attempted to access a primary constructor parameter as a member. [Build e](initial/e-build.log) failed on a missing brace. [Build g](initial/g/report.json) matched the TLS server. [Build h](initial/h/report.json) matched the DTLS client. An [independent program](initial/fixture/) returned a short tuple because a planned local entry targeted a different function after layout. [The first correction](initial/probes/) fixed the transferred case and exposed the same defect on the ordinary framed path. [Build i](initial/i/report.json) closed the DTLS server with a sibling extraction still displaced in the TLS client. [Build j](initial/j/report.json) matched all four and [both local calls](initial/probe-j/) now return the expected values. The [explicit selection](selected-tests.txt) passed 1624/1624 on the final build including the new regression assertions. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
