# Part 2047 — Full uncached Windows OTP 29.1.1 direct diagnostic

The frozen direct compiler at 0cdb6baecc7ef89bf5b27c21109ca8a70ccdfa10 compiles all 1,366 release inputs, using the pinned ad05823719d77c8faee87348ea39513d4e2f99c5 source and release profile. One worker runs without a compilation result cache. Wall time is 3,506.690 seconds. The comparison command returns 1 for unequal whole files.

| Complete scope | Equal | Different | Unsupported | SourceRejected | Other |
| --- | ---: | ---: | ---: | ---: | ---: |
| Archived Part 1902 | 412 | 954 | 0 | 0 | 0 |
| Frozen Part 2041 | 541 | 825 | 0 | 0 | 0 |

All 129 changed classifications gain exact equality. Every previously equal file stays equal. Code differs in all 825 remaining files. Dbgi differs only in merl_transform, and StrT differs in 25 images. The complete raw chunk inventory names each affected image. Windows ERTS prepares all 825 generated differing images. This preparation probe does not execute module functions. The independent Part 2039 project regression and the source-pass controls keep their original scopes. Opcode normalization and function ranking continue from the saved differing images. [Scope](modules.txt) · [run identity](start.json) · [whole-file comparison](corpus.json) · [timings](corpus.json.timings.json) · [receipt](receipt.json) · [gains and losses](historical-delta.json) · [raw chunks](raw-chunks.json) · [Windows preparation](prepare.terms) · [preparation receipt](prepare-receipt.json).
