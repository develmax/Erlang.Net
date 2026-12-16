# Part 2112 — Remove temporary frames around checked tail projections

Parent `fb1fde66c02456c0a03daf4f5b1c834f210c108a`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. Direct C# compiler SHA-256 `D063B63D3F7683F11AAD58764E3E3455BAAC660260205763C06E7312A31549F9`. SDK 10.0.400.

The compiler follows copies through a fresh frame until a direct tail call. Every tuple read must be covered by a dominating arity check on the original register. The last projection can overwrite the tuple when the resulting arguments are a permutation of the other live inputs and all projected fields. The existing cycle writer then emits swaps in OTP order. The pass rejects duplicate inputs, missing checks and heap barriers.

| Fresh BeamCorpus output, one worker | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Same twelve](sample/report.json) | 1 | 11 | 0 | 0 | 6.7992035 s |
| [Separate controls](controls/report.json) | 3 | 0 | 0 | 0 | 1.3265483 s |

Zero matches gained or lost. Only EUnit matches in the sample. The only changed file, httpd_script_env, shrank from 11,552 to 11,536 bytes. OTP is 11,240 bytes. [Whole files](final-physical-delta.json) · [Sample](sample/receipt.json) · [Controls](controls/receipt.json).

The normalized create_script_elements/3 anonymous function now has two projections, three swaps and a frameless tail call. [Parent](instructions/script-elements.parent) · [Candidate](instructions/script-elements.actual) · [OTP](instructions/script-elements.ref). The [ranking](final-rank.terms) reuses reference disassembly. The projection versus allocation group fell from six to five functions. The remaining cases include guards, alternate clauses and exception handling.

Two single-scheduler Windows ERTS processes loaded the reference and candidate separately. The [probe](native/httpd_script_env.eval) uses a loopback socket and an ETS configuration. It compares CGI and ESI query strings and content lengths, an empty list, a malformed member and a malformed body. [Candidate](native/candidate.log) and [reference](native/reference.log) logs agree.

The new [regression fails on the parent](parent-focused.log). [All 16 selected cases](focused.log) passed on the rebuilt compiler. [Compiler](build.log) · [Harness](test-build.log) · [SDK layout](style-check.log) · [13 source checks](source-admission.json) · [5,779 Resource529 rows](source-resource.json). [Readiness](readiness-result.json) still uses Part 2071 for full managed counts. The complete regression and 1,366-image acceptance remain open.
