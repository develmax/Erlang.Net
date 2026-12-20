# application: commands — 1

Generated from the baseline-bound compatibility ledger. Edit the ledger, then regenerate. Rendering this snapshot does not revalidate current implementation bindings, refresh runtime registration counts or grant compatibility credit.

[Module index](index.md) · [All modules](../../API_COMPATIBILITY.md)

| Command | Compatibility | Audited scope | Evidence | Unresolved limits |
| --- | --- | --- | --- | --- |
| `application:get_env/2` | Needs verification for 100% compatibility | Complete command contract against the pinned OTP baseline has not yet been independently audited. | Pending audit | Single direct contract case plus feature regressions; complete error/options and OTP differential verification pending |
| `application:get_env/3` | Needs verification for 100% compatibility | Complete command contract against the pinned OTP baseline has not yet been independently audited. | Pending audit | Single direct contract case plus feature regressions; complete error/options and OTP differential verification pending |
| `application:set_env/3` | Needs verification for 100% compatibility | Complete command contract against the pinned OTP baseline has not yet been independently audited. | Pending audit | Single direct contract case plus feature regressions; complete error/options and OTP differential verification pending |
| `application:unset_env/2` | Needs verification for 100% compatibility | Complete command contract against the pinned OTP baseline has not yet been independently audited. | Pending audit | Single direct contract case plus feature regressions; complete error/options and OTP differential verification pending |
| `application:ensure_started/1` | Needs verification for 100% compatibility | Ensure a local temporary application is started. | [Full evidence](../evidence/bc16b012efccc5e5a4e217caddfe082c241303a09feb802965f57cd8aa4c3b28-001.md) | Local in-memory specifications and temporary starts only. Distributed control, release configuration and full OTP error behavior remain unverified. |
| `application:load/1` | Needs verification for 100% compatibility | Load a local application specification. | [Full evidence](../evidence/1d719b91e3247ece538642b9afe36755cb9e427213a0556d331625754a764682-001.md) | Local in-memory specifications and temporary starts only. Distributed control, release configuration and full OTP error behavior remain unverified. |
| `application:start/1` | Needs verification for 100% compatibility | Start a local temporary application. | [Full evidence](../evidence/fba5640826c8641b30891341677805ee9ffa3c923504a42ad791f343f2b14442-001.md) | Local in-memory specifications and temporary starts only. Distributed control, release configuration and full OTP error behavior remain unverified. |
| `application:stop/1` | Needs verification for 100% compatibility | Stop a local application. | [Full evidence](../evidence/501f319a88a061d865ff898480c6ddd3ef6745cf799ff857f8121a1ed14cb41d-001.md) | Local in-memory specifications and temporary starts only. Distributed control, release configuration and full OTP error behavior remain unverified. |
| `application:unload/1` | Needs verification for 100% compatibility | Unload a stopped local application. | [Full evidence](../evidence/3a6dd5ccaef22a3ba942608613414996563fa08816efc4525a0a43175ea793e4-001.md) | Local in-memory specifications and temporary starts only. Distributed control, release configuration and full OTP error behavior remain unverified. |


