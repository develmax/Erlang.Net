# Part 2150 — Checked receivers, cursor guards and call results

Base ed95e2dcb6a20be303c8a2d155b0904390e68f81. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 DE26C38F63162465FF3D3D26273F28FD20C95A7A87A274281B0622D37BF6D440, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [84-path sample](package/byte-check.json) | 8 | 76 | 0 | 0 | 23.050 |
| [Earlier matches](controls/byte-check.json) | 147 | 0 | 0 | 0 | 20.064 |

New whole-file matches are http_chunk, gen_udp, ssh_tcpip_forward_acceptor, edlin_key, ex_treeCtrl, wxEvtHandler, wxe_util, xmerl_xpath_scan. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths and the 12 Part 2149 gains. prim_eval uses the assembly input. Total 155 equal and 76 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 949 to 1028 of 2309 on the 84 paths remaining after [Part 2149](../part-2149-prefix-guards/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

Windows ERTS ran [13 original/generated pairs](native/results.json) in separate processes, covering eleven touched modules and two independent fixtures. Checks include every split of a chunked HTTP input, mailbox selectivity, key classification over all 256 octets, map failures, invalid binary inputs, repeated binary segments, open and closed cursors, URI port parsing and identical tag output. GUI startup and complete module behavior remain outside this scope.

## Local validation and failures

The new [receiver check](initial/parent-focused.log) failed on the parent. [Intermediate snapshots](initial/) retain build errors, missing heap reservations and the seven initial matches. The [initial selection](initial/selected-tests.txt) passed 1,491/1,491. After removing a redundant reload on joined call paths the [affected selection](selected-tests.txt) passed 138/138. The result_edges fixture checks 28 moves and five slot initializations against pinned OTP. The earlier emitter used 29 moves. The complete resolve/2 [instruction stream](native/edges-normalized.log) matches after removing only the source filename in line metadata. The [raw comparison](native/edges-after.log) includes that absolute path on OTP and an empty path in the direct string fixture. All 231 paths were rebuilt after this change.

SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
