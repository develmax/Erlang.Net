# Part 2442 — Share literal decisions with exact list tests and unchanged tail arguments

Base 5a33af6f70bee88885028c26d43a51e030a5ae95. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9f1790fb28738ebf1ad89d56eaaf0b35b1d0d3e95c27d458d9cca617e74ff805. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 16.714 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 17.303 |
| [Focused controls](controls/byte-check.json) | 4 | 0 | 0 | 0 | 5.91 |

4 of 28 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects short selects with an exact test and jump. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 383 to 385 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). get_connection/2 is_predefined/2 now match in the normalized comparison.

Intern common success blocks across columns. Restrict list keys to singleton exact tests and forward an ordinary non-Erlang call only when each input remains in its original register. Leave swapped arguments to the general emitter.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent repeated the leading test and duplicated the identical return instead of sharing the successor.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers matching, crossed and improper lists, fallback calls and swapped arguments. Both edoc_types images classify built-in and other types. Both httpd_response images exercise send_header/3 on loopback for both HTTP versions and connection flags. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
