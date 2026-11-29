# Part 2068 — Measure reuse of large term roots

The isolated compiler runtime reused completed observations only for the root of a large immutable term graph. At least 1,024 visited terms were required. Graphs with identities, owned list or tuple storage, or unclassified nodes kept their ordinary traversal. A weak table kept no strong root ownership. After the isolated Release build the three changed source files were restored byte-for-byte. [Trial patch](trial/trial.patch) · [Build receipt](trial/build-receipt.json).

The two-file uncached scope had two Equal, zero Different, zero Unsupported and zero SourceRejected. Both persisted images match the installed Windows OTP 29.1.1 file digests and prepare and load with the reference exports. These checks measure bytes and admission. No new module behavior or opcode changes were measured. [Input identities](trial/scope.json) · [Comparison](trial/candidate.json) · [Native results](trial/native.jsonl).

| Image | Prior single-worker parent comparison | Trial comparison |
| --- | ---: | ---: |
| ex_gl.beam | 184.197 s | 169.172 s |
| eunit_serial.beam | 45.830 s | 43.289 s |

The isolated candidate completed in 228.571 wall seconds and 236.656 CPU seconds. The earlier parent used the same provider and GC configuration, with its own concurrent workload. The two timing scopes ran at different times and under different overall load. This small apparent difference does not support changing the compiler during acceptance. [Earlier parent timings](../part-2066-qlc-retake-and-observation-cost/trial/Parent.json.timings.json) · [Trial times](trial/candidate.json.timings.json) · [Process receipt](trial/receipt.json) · [Partial acceptance observation](stream-observation.json).
