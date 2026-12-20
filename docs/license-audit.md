# License audit

## Current licensing decision

The owner selected [Apache-2.0](../LICENSE) for original Erlang.Net code on 2026-12-20. Third-party terms remain in force. See the [notice index](../licenses/README.md) and [OTP port register](OTP-PORTS.md). This decision supersedes earlier references to a pending choice.

## Historical audit notes

Retained license texts and third-party notices are now collected in [licenses/](../licenses/README.md). Package license names are unchanged; the owner-local draft remains excluded from Git and packaging.

Reference baseline OTP-29.1.1 is Apache-2.0 (`LICENSE.txt` in pinned archive). `OTP-LICENSE.txt` preserves that license verbatim. Module inventory metadata is derived from the source snapshot. Reference implementation files consulted include the language expressions manual, lists BIF source, gen_server/supervisor sources and bif.tab. Runtime/compiler code in this repository is an original implementation of those contracts, not copied source blocks. Future direct ports must retain file copyrights/SPDX notices, identify modifications and preserve applicable NOTICE material.

The build tool package redistributes the pinned SDK's Microsoft.CodeAnalysis assemblies. Their local product version is `5.9.0-1.26379.115+14fbf8d5271c98133561eb55185fdb05b286f578`. `ROSLYN-LICENSE.txt` preserves the MIT notice from the [official upstream license](https://github.com/dotnet/roslyn/blob/main/License.txt); the exact product-commit URL was unavailable during this audit. `DOTNET-LICENSE.txt` is the installed Microsoft .NET Library license, not an MIT notice, and `DOTNET-ThirdPartyNotices.txt` is copied verbatim from the installed distribution. Keep all these artifacts in local packages. The selected public license for the repository's original code is still pending owner choice; no public release is performed.

Akka.NET was inspected and not copied. saleyn/otp.net and takayuki/Erlang.NET remain unaccepted candidates: license/source audits are incomplete, so no code may be imported on the basis of the present registry alone. The similarly named TOTP/HOTP Otp.NET package is unrelated to Erlang and must not be used by mistake.

This is an engineering provenance checkpoint. A complete per-file license inventory of all future OTP ports, native dependencies and generated reference assets remains incomplete.

Part 048 changes the original-code-only description above: ExpressionBindings.cs is an identified C# adaptation of pinned Apache-2.0 erl_eval/erl_lint algorithms. It preserves Ericsson copyright/SPDX/license notices and records modifications, source blobs/lines and limits in OTP-PORTS.md. The pinned tree has no root NOTICE/NOTICE.txt; original file notices are preserved. Both local packages include the port register alongside the full upstream license. Other existing files are not retrospectively described as source ports; the original-code public license remains undecided.

Part050 adds CompiledExpressionBindings.cs, an identified subset adapter using the ported erl_eval helper and consulted v3_core known-variable/match lowering, with Ericsson1996–2026/1999–2026 Apache notices and modification/full-IR limitation labels. Updated OTP-PORTS.md is verified in both local package archives. No complete compiler-source port or original-code public license choice is implied.

## Part052/053 — Source-derived map scopes and C# storage optimization

MapExpressionBindings.cs retains Ericsson AB1996-2026 copyright, SPDX Apache-2.0, full source header and explicit C# modification label for pinned erl_eval map/eval_map_fields/merge control flow. Static map checks reuse the licensed expression binding helper following erl_lint; compiled scope behavior remains the explicitly limited v3_core-guided adapter. Exact path/blob/routine provenance: validation/part-052/reference-audit.json. MapTerm's privately owned Dictionary index and the before/after C# benchmark are original project storage/test work, not a copy of OTP's map implementation.

Part052 full local package validation and package-notice-audit.json confirm both local archives contain the updated map port register and full Apache license. Part053 preserves same-head CI/package integration and verified543-case reference metadata; no new executable/copied source is added in that evidence checkpoint. Original-code public license remains owner-unselected; no public NuGet publication. Performance evidence is a scoped C# microbenchmark, not BEAM superiority.

## Part054 — Binary evaluation adaptation

BitExpressionBindings.cs preserves the exact pinned eval_bits Ericsson AB1999-2025 copyright, SPDX Apache-2.0, full source license header and C# modification labels. Existing v3_core-guided compiled binding adapter remains a subset; no full compiler/JIT port is claimed. Source path/blob/routine audit: validation/part-054/reference-audit.json. Both local package archives include the updated binary port register and the full license text, confirmed by package-notice-audit.json. Original-code public license remains owner-unselected; no public NuGet publication or additional dependency. BitConstruction remains the independently implemented CLR storage encoder with explicitly documented phase/resource differences.

Part062: Parser.cs/Semantics.cs now identify scoped erl_parse/erl_lint try adaptations with full Ericsson AB1996-2026 Apache notices; TryExpressionExecution.cs preserves erl_eval notice and CLR modification label. OTP-PORTS.md records exact pinned provenance and limitations. Local packages must include that register and OTP-LICENSE.txt. Original-code public license remains unselected; no public NuGet publication.
