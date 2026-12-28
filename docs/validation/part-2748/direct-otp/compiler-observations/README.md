# Graph and formatter comparisons

The [report index](index.json) records each target manifest digest, oracle ETF digest, raw replay JSON digest and the exact counts. A complete call matches its value, or its exception class, reason and guest stack. A result match permits a differing stack. The reports retain all observed differences. Each JSON file uses LF line endings for source control. The [archive check](../Verify-Observations.ps1) verifies both its stored digest and the digest of the original Windows bytes reconstructed with CRLF. Their process allocation and working set fields describe those individual runs.

| Input and harness | Selected implementation | Complete calls | Results | Exception stacks |
| --- | --- | --- | --- | --- |
| Formatter before distinct recursive sites | [Managed](formatter-Managed.json) | 1,618 / 1,642 | 1,642 | 446 / 470 |
| Formatter before distinct recursive sites | [BEAM](formatter-Beam.json) | 1,642 / 1,642 | 1,642 | 470 / 470 |
| Both utilities before the map and caller fixes, ambient atom order | [Managed](ambient-before-Managed.json) | 3,224 / 3,297 | 3,247 | 608 / 631 |
| Both utilities before the map and caller fixes, ambient atom order | [BEAM](ambient-before-Beam.json) | 3,251 / 3,297 | 3,252 | 630 / 631 |
| Target atoms registered after decoding the graph inputs | [Managed](late-scoping-Managed.json) | 3,297 / 3,297 | 3,297 | 631 / 631 |
| Target atoms registered after decoding the graph inputs | [BEAM](late-scoping-Beam.json) | 3,252 / 3,297 | 3,252 | 631 / 631 |

The formatter-only C# replay had 24 differences in `foldr1/2` recursive continuations. The next C# replay retained those distinct return addresses and matched all formatter calls. The combined replay then exposed 22 missing caller frames in `graph:vertex/2`, one argument-list and source-location difference in `maps:fold/3` and 50 graph result differences. The BEAM utility replay selected the same C# maps dependency, with one fold difference and 45 graph result differences. Those two stack corrections removed all stack differences in the third pair of reports.

The graph fixtures include flat maps whose atom keys have different initial ordinals on independently started VMs. A typical OTP input yielded the vertex list `[c,b,a,d,e]`. With ambient ordinals the C# graph returned `[e,d,c,b,a]` and a process-owned BEAM input used `[a,b,c,d,e]`. Registering graph atoms after decoding the fixture affected the C# path. The owned copy of the input retained its construction-time physical order.

The final harness initializes those five tested atoms before decoding the immutable capture in the selected runtime and compares both decoded terms for equality. The same executable supports `--compiler-ambient` as a second observation without that step. The uninitialized comparison still reports unequal terms individually and exits with status 1 if any differ. The [replay instructions](../README.md) keep these reports separate from the controlled acceptance totals. No result is reordered.

## Final same-binary comparisons

The initialized and ambient processes shared the exact same release DLLs within each mode. Their captures are byte-identical. Every comparison exercised 3,297 calls and matched 631 exception stacks.

| Mode | Initialized exact calls | Ambient exact calls | Ambient differences |
| --- | --- | --- | --- |
| Managed | [3,297](target-runtime-Managed.json) | [3,247](target-runtime-Ambient-Managed.json) | 50 |
| Original BEAM utilities | [3,297](target-runtime-Beam.json) | [3,252](target-runtime-Ambient-Beam.json) | 45 |
| Isolated managed | [3,297](target-runtime-Isolated.json) | [3,247](target-runtime-Ambient-Isolated.json) | 50 |

The three ambient observations exited with status 1 and retained every differing graph term. Those observations remain open evidence for cross-VM atom-order behavior. None of them are included in the initialized totals.
