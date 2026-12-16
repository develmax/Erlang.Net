# Part 2109 — Shrink owned heap frames and outgoing send slots

Source parent `2d58b36bff77bbb5ecfdc3bdd7c9ef5b6ce0357f`. Windows OTP 29.1.1 pin `ad05823719d77c8faee87348ea39513d4e2f99c5`. SDK 10.0.400. Compiler SHA-256 `2384E3B274C83E202A83B53D0799291F1E320FA1F31D70DCDE1DFD3A7D4A8E0D`.

The direct C# emitter compacts dead spill slots across owned `allocate_heap` epochs while preserving the heap request and live X count. It accepts the empty epoch after a complete trim and repeats the liveness analysis after the late frame rewrites. A BEAM `send` has two fixed outgoing X operands and can consume a transient outgoing value directly if the Y slot has no subsequent readers. The existing owner and liveness analysis, physical slot remapping, and call-argument proof implement these changes. The reference is pinned Apache-2.0 OTP `beam_trim.erl` and the BEAM send contract. No dependency was added.

| Fresh direct C# comparisons | Equal | Different | Unsupported | SourceRejected | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Same twelve release paths](sample/report.json) | 1 | 11 | 0 | 0 | 6.009706 s |
| [Separate controls](controls/report.json) | 3 | 0 | 0 | 0 | 0.9183283 s |

The same twelve paths were recompiled into a fresh output with one worker. EUnit remains the only matching release file in that selection. No matches were gained or lost. `asn1ct_func` and `diameter_etcp` are the only changed images by SHA-256. Their generated lengths are 9,072 and 9,852 bytes versus 9,060 and 9,700 for the release. [Whole-file digests](final-physical-delta.json) · [Sample invocation](sample/receipt.json) · [Control invocation](controls/receipt.json).

The normalized `asn1ct_func:call/3` instructions now match, including the three-slot allocation and its trim schedule. `diameter_etcp:acceptor/3` now starts with three Y slots and retains the message in X across the send setup. Its register order and later trims still differ. The remaining first allocation excesses affect eight functions in six modules with `allocate` and one function in ASN.1 with `allocate_heap`. The rank includes all twelve generated files for diagnostics. [Reference call](instructions/reference.call.asm) · [Candidate call](instructions/final.call.asm) · [Reference acceptor](instructions/reference.acceptor.asm) · [Candidate acceptor](instructions/final.acceptor.asm) · [Per-function rank](final-rank.terms).

The build and four selected managed cases pass. Both strengthened cases fail against the parent compiler. The managed controls cover a shared frame join, complete trim, and a Y value with a reader after send. The scope excludes the full project regression and full release corpus. [Build](final-build.log) · [Managed cases](final-focused.json) · [Parent trim failure](parent-focused.log) · [Parent send failure](parent-send.log).

Windows ERTS loaded and ran both changed images. ASN.1 returned identical source text across two calls and raised the expected badarg. Diameter passed the public accept handshake, forwarded a probe to the accept caller, and sent the close notification. Early Diameter probes failed on the private entry, supervisor argument, message recipient, and an additional worker DOWN assertion. The retained passing probe establishes the handshake, payload, and close notification. Worker DOWN remains unverified by it. [ASN.1 reference](native/reference-native.log) · [ASN.1 candidate](native/native-final-asn1.log) · [Diameter reference](native/reference-diameter-public-traffic.log) · [Diameter candidate](native/final-diameter-public-traffic.log) · [Earlier assertions](native/reference-diameter-public-observe.log).

Style, 13 source admission checks, and 5,779 Resource529 source rows passed. The readiness CLI uses the explicit immutable Part 2071 baseline with 10,718 passed tests and 733 registered MFAs. Every module has zero registration delta. The pinned OTP checkout stayed clean. [Admission](final-source-admission.json) · [Resource admission](final-source-resource.json) · [Readiness](readiness-result.json).

Next use the ranked functions to extend frame placement and trim synthesis, and inspect the remaining ASN.1 operands and Type metadata. Whole-file acceptance for the twelve release paths remains open.
