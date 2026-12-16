# Part 2116 — Keep tuple arity and captured integer facts in list helpers

Parent `b51fc9bacdcf4d5e2157a9c621b150fd3cb8ee9e`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`. Direct C# compiler SHA-256 `62C9E9D26FF605842C8E7500FBFBC54ADAC98F1DAFEC5628221B8ED1537220B0`. SDK 10.0.400.

A dominating list comprehension that constructs tuples proves their arity. Unary reverse and sort preserve the element set, following the pinned beam_call_types rules. A variable-only matching tuple pattern can retain its original tuple across recursion and project fields on return. A different arity keeps the skip path. In a filtered cons alias helper a captured argument retains its integer type when a parent guard establishes it on every successful alternative. The recursive call forwards this argument unchanged.

| Fresh BeamCorpus output, one worker | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Same twelve](sample/report.json) | 1 | 11 | 0 | 0 | 5.0109994 s |
| [Separate controls](controls/report.json) | 3 | 0 | 0 | 0 | 0.9275375 s |

EUnit remains Equal. Zero matches gained or lost. Only cprof changed, from 10,344 to 10,332 bytes against 10,320. LocT now agrees and Code fell to 1,799 bytes against 1,783. AtU8, Code, ExpT, FunT, Attr and Type still differ. [Hashes](final-physical-delta.json) · [Sample](sample/receipt.json) · [Controls](controls/receipt.json).

The final permutation helper in analyse/1 and the limit filter in analyse/2 now agree with OTP. [Parent](instructions/generators.parent) · [Candidate](instructions/generators.actual) · [Reference](instructions/generators.ref). [Opcode ranking](final-rank.terms) and [operand-sensitive differences](instructions/differences.tsv) measure different things. The latter has 81 differing reference functions and two extra local functions. There are no missing functions. The [cumulative comparison](instructions/entry-delta.json) rebases labels and ignores lambda digests. It uses unchanged listings for unchanged files. Relative to Part 2109 the normalized count rose from 177 to 185 of 266, with eight gains and zero losses. Of 34 cprof functions, four still differ. The first two analyse/1 generators and first analyse/2 generator have different list projections. The parent analyse/2 also differs in argument moves and trim position.

The [Windows ERTS probe](native/cprof.eval) checks empty reports, active call counts and three thresholds. [Candidate](native/candidate.log) matches the [unchanged reference](native/reference.log) from Part 2114. The extended [fixture fails on the parent](parent-focused.log). Negative controls cover incompatible tuple arity and the absence of an integer guard. [All 29 selected cases](focused.log) passed. [Compiler](build.log) · [Harness](test-build.log) · [SDK layout](style-check.log) · [13 source checks](source-admission.json) · [5,779 Resource529 rows](source-resource.json). [Readiness](readiness-result.json) retains Part 2071 as the historical full managed report. The complete regression and 1,366-image acceptance remain open.
