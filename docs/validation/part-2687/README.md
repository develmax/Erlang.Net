# Part 2687 — Native Apple Silicon scheduling

In [delivery validation](https://github.com/develmax/Erlang.Net/actions/runs/51453087608) Windows, Linux and Intel macOS passed, as did build and examples. The macos-15 job was cancelled twice before any step ran. Collection was skipped. Switch the osx-arm64 job to macos-latest and retain native validation. No publication performed.

The separate [CLR run](https://github.com/develmax/Erlang.Net/actions/runs/51453087617) reported a timeout for runtime/string/original-jaro-indexed-resource-contract. This runner change does not modify runtime code or test limits.
