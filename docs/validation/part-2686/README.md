# Release archive checks

Windows SDK 10.0.404 built the isolated delivery tool and passed its test command. Parsed delivery.yml and checked that all five publishers depend on collect alone. Applied Erlang.Style to the changed C# files.

[PR checks](https://github.com/develmax/Erlang.Net/pull/166/checks) exercise Windows x64, Linux x64 and both macOS targets. Each runner extracts its self-contained compiler, checks for CoreCLR and runs compile-beam and compile on answer.erl. Collection verifies checksums and compares extracted package ZIPs with the source feed. Publishing is intentionally skipped on PRs. Verify registry permissions and visibility on first release.
