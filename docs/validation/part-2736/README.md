# Part 2736 - Fragmented process heaps and peak memory

Run from the checkout root with the Release test directory and .NET 10 host on Windows x64.

```powershell
py -3 docs/validation/part-2736/run.py $release $dotnet
```

[Peak.cs](Peak.cs) creates 6,000 tuples of 32 integer fields and clears alternate roots. Each mode runs in a separate process. The first full collection has one word less than twice the arena capacity. It must preserve all 3,000 survivor addresses. This produces internal holes on 857 of the 858 slabs. The probe then stages the exact live identities under the heap gate, measures allocated destination buffers and abandons the plan. A real full collection at twice the capacity must pack movable destinations, dispose their sources, retain published addresses and preserve every field. The first mixed-mode probe tried to publish an address outside the gate. The runtime rejected it and the probe now holds the gate during publication.

[Three runs](measurements.txt) on runtime 736f50f2f produced the following values in bytes. Each source arena held 1,599,312 bytes. Native totals count source and destination cell buffers simultaneously. They exclude tag arrays, bitmaps, CLR handles and allocator overhead.

| Mode | Pinned slabs | Destination bytes | Simultaneous native bytes | Median process peak bytes |
|---|---:|---:|---:|---:|
| Free | 0 | 1,599,312 | 3,198,624 | 70,430,720 |
| Mixed | 214 | 1,200,416 | 2,799,728 | 70,852,608 |
| Pinned | 858 | 0 | 1,599,312 | 68,956,160 |

WorkingSet64 is sampled after creating holes. PeakWorkingSet64 covers the entire process up to the second collection, including startup, probe bookkeeping and the discarded plan. Subtracting these two readings would not isolate GC cost. A pinned heap avoids destination buffers but retains holes. The staging guard remains conservative even when many slabs cannot move. These checks exercise the internal arena budget. See [Part 2735](../part-2735/README.md) for public policy comparisons with OTP.

## Full catalog

[Results](results.json) record the first error line per failed test and separate follow-ups. Run Erlang.Tests.dll with --list --report catalog.json, then --block BLOCK --report BLOCK.json for each block listed in the report. Compare exact names against the catalog per block. The staged Release assembly used the Part 2735 runtime and SDK 10.0.405 locally. Three lanes ran terms, compiler, otp, processes and tooling. Native and ports-distribution ran exclusively afterwards.

All 10,746 names ran once in the initial selection. 10,596 passed. The three timeout failures passed individually with unchanged deadlines. Two additional isolated checks (halt and system profile) still failed. The Windows NIF control passed after rebuilding the validation backend with corrected expectations. These follow-ups leave 146 outstanding failures involving port scenarios, including 140 einval results. A standalone .NET Process.Start with both standard streams redirected failed to create a Windows named pipe with Access denied even for dotnet --version. This is a local reproduction of the environment limitation. Attribution of every failure needs a rerun on a host with working redirected child processes.

## Windows filename control

Compile nul_probe.erl with erlc and run erl -noshell -s nul_probe run -s init stop from the output directory. Windows OTP 29.2.1 rejected three NUL-containing binaries with badarg and returned load_failed for an ordinary missing library. The inherited validation expected prefix truncation. The updated Windows check requires badarg and retains the separate Unix expectation. Runtime loading behavior is unchanged. Other platforms were not tested.
