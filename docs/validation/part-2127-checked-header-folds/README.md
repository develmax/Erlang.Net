# Part 2127 — Fold guarded list branches and checked record projections

Parent 71b8e1ec1a1bea49147326231c88fd2997fae04b. Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA256 21B612FF39ED02FB7802F59128A3566E04C40F0781F1CEAE648AC9320F686018.

## Files

Fresh Erlang.BeamCorpus compilation at 10:09 MSK. [Twelve images](sample/byte-check.json) in 4.009 s with 11 Equal and 1 Different (exit 1). [Three controls](controls/byte-check.json) in 0.896 s, all Equal. Zero Unsupported and zero SourceRejected in both scopes. [Only httpd_script_env changed](final-physical-delta.json). Gained one with no losses, 11,240 equal bytes and SHA256 6ce610706ef4e1633acce5e2fde583b6bd2a2b17bea257de7e5d4fe907e2e2a6.

## Evidence

- [Parent failure](parent-focused.log) and [first candidate](single/report.json). The permanent regression preserves the empty input branch of exported reductions. [Focused tests](focused.log) passed 70/70.
- [Instructions](instructions/entry-delta.json) advanced from 241 to 250 of 266, reaching 22/22 in httpd_script_env. The [remaining list](instructions/differences.tsv) contains 16 reference functions and one extra in sys_messages.
- [Pinned VM probe](native/httpd_script_env.eval) with isolated ETS configuration and loopback socket loaded both images. [Reference](native/reference.log) and [candidate](native/candidate.log) agree on CGI and ESI, multi-value headers, skipped and unknown fields, body length and guard failure.
- Source admission and SDK style passed. Readiness retains the historical Part 2071 baseline. No fresh full regression or release-wide acceptance.
