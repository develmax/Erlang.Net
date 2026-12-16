# Part 2118 — Reuse short-lived operands and defer discarded callback fields

Parent `07b48341c739d7626e959b04a468634bff399001`. Direct C# compiler SHA-256 `EC0DFAE8780090518365EB0A8F01DCB57F1E8DD96509473C9032BCF9B3A96335`. SDK 10.0.400. Windows OTP 29.1.1 pinned to `ad05823719d77c8faee87348ea39513d4e2f99c5`.

| BeamCorpus, fresh compilation with one worker | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | --- | --- | --- | --- | --- |
| [Same twelve](sample/modules.txt) | 2 | 10 | 0 | 0 | 7.060161 |
| [Separate controls](controls/modules.txt) | 3 | 0 | 0 | 0 | 1.440368 |

[Whole-file comparison](sample/byte-check.json) and [controls](controls/byte-check.json) retain cprof, eunit and all controls. Zero gains and zero losses. [Only asn1ct_func changed](final-physical-delta.json), from 9,056 to 9,048 bytes against 9,060. AtU8, Attr, Code, ImpT, Line and Type differ.

The single-module [first iteration](instructions/receipt.json) and the subsequent sample produced the same file. [Direct](instructions/generators.actual), [prior](instructions/generators.parent) and [reference](instructions/generators.ref) listings show five gains in is_used/1, cast/1, init/1, do_generate/1 and its discarded row helper. A consumed projection expires at its unary guard only if the failure edge reaches func_info and only the tuple remains live at the heap test. Outgoing arguments and immediately nested constructors can avoid temporary copies. A checked effect precedes tuple extraction and the callback. The empty list alternative keeps its original failure target. [Normalized matches](instructions/entry-delta.json) rose from 189 to 194 of 266, including 17/21 for asn1ct_func. [72 mismatches and two extra entries](instructions/differences.tsv) remain. Unchanged images reuse their listings.

[Parent failure](parent-focused.log), [first focused pass](instructions/check.log), [34 selected tests](focused.log), [SDK layout](style-check.log), [source checks](source-admission.json) and [Resource529](source-resource.json) are recorded. The Windows [probe](native/asn.eval) runs the generator service, checks malformed inputs and generates output for repeated and distinct keys. [Candidate](native/candidate.log) and [reference](native/reference.log) agree including output bytes. [Readiness](readiness-result.json) retains the historical Part 2071 full report. Full regression and uncached release acceptance are pending.
