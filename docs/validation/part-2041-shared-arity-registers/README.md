# Part 2041 — Schedule contiguous checked tuple projections

The pinned pre-codegen output assigns consecutive X registers in projection order in the checked arity branch. The C# sharing pass initially placed the tag after its payloads. Extend the existing register permutation to a contiguous run of projections with the same checked input. The proof requires an exclusive forward dispatch region and guards its failure continuations and implicit call operands. A collection prefix that crosses the run grows by one register. The rewrite declines a region that can clear the run before a collection requiring the expanded prefix.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Parent | 78 | 57 | 21 | 0 | 0 |
| Candidate | 78 | 57 | 21 | 0 | 0 |

The final uncached comparison takes 56.974 seconds with one worker. Only xref_scanner.beam changes bytes. The xref_scanner:lex/1 branch now agrees with OTP on projection registers X2 through X4 and the five-X allocation prefix. Frame slot order and later instructions still differ. The actual final image matches the earlier measured candidate image SHA-256 and Windows ERTS agrees on twelve scanner results, including cast and ordinary variables, paired arguments, declaration syntax and malformed input. [Scope](modules.txt) · [identity](identity.json) · [parent](../part-2040-call-frame-trim-cuts/combined.json) · [candidate](final.json) · [delta](delta.json) · [pinned SSA](xref-precodegen-excerpt.txt) · [instruction delta](xref.diff) · [ERTS probe](native-observe.eval) · [candidate observations](native-candidate.terms) · [reference observations](native-reference.terms).

Six managed cases pass. The previous compiler fails the new positive layout check. The first implementation also fails the new collection-boundary negative check. The corrected version preserves the pair control and rejects a fallback-use, wide-call or cleared-prefix case. The initial build failed on an unsigned compact operand type conversion. [Managed results](final-focused.json) · [parent failure](parent-test.log) · [collection boundary failure](early-gc-gap.log) · [build failure](compiler-build.log) · [layout](layout-verified.log).

Canonical readiness continues to use the complete Part 2023 regression. The scoped 78-file measurement establishes byte preservation for this sample. The full 1,366-file acceptance remains open.
