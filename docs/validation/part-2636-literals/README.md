# Repository literal inventory and full runner

The baseline is cd73898f8 after sharing identical fixtures. [C# totals](csharp.tsv) cover all 9,190 tracked C# files outside documentation. Roslyn counted active number, character and string tokens, including templates. [Contexts](contexts.tsv) group 422,758 occurrences before and 422,590 after by syntax and location. [Other sources](other.tsv) cover 4,118 additional source, project, script and workflow files including upstream and fixture code. PowerShell uses the parser. Other lexers count tokens and the text fallback estimates numbers and quoted strings. Documentation, binary assets and data are outside this source inventory.

These are automated occurrence counts. They do not measure remaining defects or establish manual review of every literal. Domain review covered compiler passes and attributes, runtime conversion factors, protocol tags, operating system masks, diagnostic text and tool options. Preserve separate meanings for coincidentally equal values. Keep fixture data, generated tables, self-explanatory arithmetic and existing named values. No changes to original OTP, external contracts, dependencies or licensing.

## Local evidence, 2026-12-21

Windows, .NET SDK 10.0.400 and runtime 10.0.11, OTP baseline 29.1.1. Build tests/Erlang.Tests in Debug, run Erlang.NifNativeBackend managed checks, then execute the built runner with dotnet exec --fx-version 10.0.11 and two output paths. [Full results](full.json) passed 10,745/10,745 in one run. Names and order match the previous listing. All 744 MFA entries match by evidence. Retain the more specific existing limits on 11 entries. Erlang.Tool readiness from the full report agrees with current module readiness. Seven additional tool and benchmark builds and Erlang.Style --check passed.

Verified [5,412 raw bindings](mfa-final.json), [4,885 resource dependencies](resource-final.json) and [13 source plans](plans2.json). After journal renumbering a preliminary check caught two stale workflow hashes. Recomputing nested dependencies from the original inputs restored both pins. This local run does not cover the entire cross-platform CI matrix or promote compatibility.
