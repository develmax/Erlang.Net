# Release tooling · 2026-12-24

Windows, SDK 10.0.404 via the Interop patch roll-forward. Built both projects in Debug, ran Erlang.Delivery.dll test and rendered the six handbook pages from an isolated staging directory. Checked both YAML files with a YAML parser. Release tests include invalid versions, byte restoration, dependency order and cycles, unknown selection, checksum tampering and invalid VSIX metadata.

CI uses SDK 10.0.400. See [PR checks](https://github.com/develmax/Erlang.Net/pull/166/checks) for the fresh build, consumer and sketch runs. Live authentication, listing ownership, interactive IDE installation and public uploads are outside the dry run.
