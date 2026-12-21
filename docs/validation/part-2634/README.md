# Unix include_lib observations

[Run 50783619116](https://github.com/develmax/Erlang.Net/actions/runs/50783619116) tested revision `9728383bee641f54fe75a457bf8aa73c59f64f2d` with OTP 29.1.1 built from `ad05823719d77c8faee87348ea39513d4e2f99c5`. The [workflow](../../../.github/workflows/include-lib-unix.yml) packs the CLI and SDK locally, installs the tool and passes the feed to the [38-case driver](../../../tools/Validation/differential/includes.py). Run it manually with GitHub Actions once available on the default branch.

| Host | Generated C# | BEAM on ERTS | BEAM on .NET | Details |
|---|---|---|---|---|
| [Ubuntu x86-64](https://github.com/develmax/Erlang.Net/actions/runs/50783619116/job/156715991931) | 38/38 | 38/38 | 38/38 | [Environment](linux-environment.txt), [log](linux-run.txt) |
| [macOS ARM64](https://github.com/develmax/Erlang.Net/actions/runs/50783619116/job/156715991669) | 38/38 | 38/38 | 38/38 | [Environment](macos-environment.txt), [log](macos-run.txt) |

Each mode includes 30 returned terms and eight expected compile rejections without output. Both BEAM hosts share a build. The 30 images per system matched the native compiler byte for byte. Four additional hosted -pa and -pz builds per system also matched. Both Unix reports have identical [case data](includes.json), stored once with SHA-256 `8d04c7a3c51f758520b202c115d62e2898064f51c26c354606eceaf0a489a5ae`.

Compared case names, root order, header values, ETF results and rejections with the [Windows report](../part-2631/includes.json). All matched. This comparison covers the listed fixtures only. The first run failed before the fixtures because it used the wrong release metadata path. The successful run queried code:root_dir/0. No compiler changes were required.
