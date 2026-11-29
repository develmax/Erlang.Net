# Part 2055 — Independent source-pass workers

The corpus host runs one managed source-pass compiler and runtime per active worker and shares the immutable provider definitions. Workers reuse their runtime as they take the next image in the explicitly selected queue. The direct compiler keeps its existing bounded parallel comparison. The corpus host continues to report completed files immediately and writes its final report in manifest order.

Eight managed stack samples from the original shared-runtime comparison show lock contention in node observation and process tracing. The independent runtimes follow the existing compiler ownership boundary. The implementation reuses .NET 10 `Parallel.ForAsync`, `Interlocked` and async disposal. It adds no dependency, license, opcode, runtime contract or registered MFA. [Stack summaries](shared/source-worker-stack-heads.txt) · [assembly hashes and baseline delta](identity.json).

## Uncached whole-file comparisons

| Scope | Equal | Different | Unsupported | SourceRejected | CompilerError | Comparison wall time |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Three Debug workers in the original shared runtime | 28 | 0 | 0 | 0 | 0 | 1,161.028 s |
| Four independent Debug processes, six images each | 24 | 0 | 0 | 0 | 0 | 953.339 s for the longest lane, including setup |
| Release build, original shared runtime | 2 | 0 | 0 | 0 | 0 | 251.928 s |
| Release build, two new source workers, three images | 3 | 0 | 0 | 0 | 0 | 236.040 s |
| New tool, two direct controls | 1 | 1 | 0 | 0 | 0 | Reported per file |

All 52 images in the first two rows are distinct and were Different in the frozen 1,366-file direct comparison. They are newly observed exact outputs of the pinned managed source passes. Those two rows have zero lost matches within their measured scope. The selected paths and both full-file hashes are saved. Whole-file equality includes the complete Code chunks. The direct retake keeps both prior generated digests, including the known xref_scanner difference. The earlier Debug pair and Release pair ran with overlapping workloads and do not establish a speed ratio. Worker initialization and disposal now count toward comparison time. [Shared run](shared/candidate.json) · [isolated lane manifests and receipts](isolated/) · [Release timings](release/release.json.timings.json) · [new scheduler](scheduler/candidate.json) · [direct hashes](scheduler/direct-digests.json) · [image digests](image-digests.json).

The Release corpus tool was built with `dotnet build tools/Validation/Erlang.BeamCorpus/Erlang.BeamCorpus.csproj -c Release -m:1 -p:UseSharedCompilation=false -p:RunAnalyzers=false`. The scheduler retake used an isolated output directory and passed the SDK layout check. Source runs use the staged pinned inputs and 100-definition managed provider, an explicit modules file, and the jobs count above. Each produced image was compared against the complete installed reference file. No comparative compilation cache or reference executable code enters those outputs.

## Windows ERTS evidence

Windows ERTS prepares all 52 images and confirms loaded exports for 50 on the first attempt. The two raw sticky-directory failures remain in the native logs. Isolated retries unstick the exact module before loading. The atomics candidate and release implement the same new, write, add, exchange and read sequence and yield 10. The erts_literal_area_collector retry confirms load and export equality. All three scheduler source images load. Its maps image also reproduces the seven previously recorded release outcomes. The remaining 50 modules were checked for load and exports. [Shared native load](shared/candidate.native.terms) · [atomics execution](shared/atomics-candidate.terms) · [isolated sticky retake](isolated/sticky-load.terms) · [scheduler native load](scheduler/native-load.terms) · [maps execution](scheduler/maps-native.terms).

## Repository validation

The frozen Part 2052 combined run remains failed at 10,715 of 10,717. The corrected fixtures passed in Part 2054. This part ran eight native comparison scripts, the 1,321-case native catalog and the Tooling and Packages partitions independently on that same frozen revision. These checks passed. Readiness uses the last complete passing Part 2039 snapshot archived in Part 2044. No new combined gate or uncached whole-release comparison was run. [Frozen failure](../part-2054-source-pass-literal-framing/repository-gate/receipt.json) · [independent native receipts](repository-gate/native-suffix.jsonl) · [catalog](repository-gate/catalog.json) · [independent partitions](repository-gate/independent-package.jsonl).
