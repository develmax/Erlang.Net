# Part 2027 — Reuse live X aliases in outgoing constructors

The common constructor setup can reuse an incoming X register despite saving the value to Y for the subsequent call and continuation. The new use of the existing register-transfer proof stops at the first call and respects collecting heap reservations, BIF writes and intervening slot redefinitions. It changes only constructor inputs. Their Y saves and all later reads remain available.

| Whole-file comparison | Images | Equal | Different | Unsupported | SourceRejected |
| --- | ---: | ---: | ---: | ---: | ---: |
| Combined baseline | 68 | 54 | 14 | 0 | 0 |
| Candidate | 68 | 54 | 14 | 0 | 0 |

The baseline uses the Part 2026 comparison, a fresh 52-file historical equality retake and four additional SNMP inputs. The final 68-file comparison used one worker, took 12.298 seconds and used no compilation-result cache. All five changed output hashes belong to SNMP images that remain Different. There are no gained or lost whole-file matches. [Scope](constructor-modules.txt) · [historical equality retake](baseline.json) · [Part 2026 baseline](part-2026-baseline.json) · [additional SNMP baseline](constructor-baseline-extra.json) · [result](constructor.json) · [timings](constructor.json.timings.json) · [byte delta](constructor-byte-delta.json) · [identities](identity.json).

- Twelve normalized instruction bodies change. The measured frame-width gaps remain stable. All five generated images load in pinned ERTS and report their exports. The three storage adapters also match native open, read, write, sync, reopen and deletion observations. [Normalized instructions](constructor-normalized.terms) · [loader](constructor-loader.terms) · [probe](storage-native.eval) · [installed](constructor-reference.terms) · [generated](constructor-candidate.terms).
- Four focused managed cases pass. The permanent constructor fixture retains a stack read after the call and rejects both a BIF overwrite and a heap test that drops the original X root. The SDK layout check passed after a whitespace-only edit. [Focused cases](constructor-focused.json) · [style](layout-final.log) · [source bindings](source-refresh.json).
- A separately scheduled ERTS diagnostic failed to allocate the process table while Windows commit usage was near its limit. The reduced scheduler and process limits succeeded on that diagnostic and the native checks. [Original failure](parallel-diagnostic-memory.log).

The compiler remains short of the 1,366-file acceptance and the connected Part 2023 project gate is tracked separately.
