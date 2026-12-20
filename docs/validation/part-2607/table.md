# File compiler observations

Each value implies compilation and execution. Same includes an expected load refusal.
Reject means a matching compile diagnostic without an artifact. See [raw results](report.json).

| Module | OTP | C# on CLR | BEAM on ERTS | BEAM on .NET | BEAM bytes |
|---|---|---|---|---|---|
| absent | `unavailable` | same | same | **run failed** | equal |
| broken | reject | reject | reject | no image | n/a |
| brook | `[4,16]` | same | same | same | equal |
| bundle | `{[4,16],17,{error,einval}}` | **different** | same | **different** | equal |
| channel | `{error,einval}` | **different** | same | **different** | equal |
| conditional | `45` | same | same | same | equal |
| denied | on_load refused | same | same | same | equal |
| disabled | `off` | same | same | same | equal |
| fallback | `smaller` | same | same | same | equal |
| lantern | `{5,9}` | same | same | same | equal |
| library | `44` | same | same | same | equal |
| linked | `[4,16]` | same | same | same | equal |
| mismatch | reject | reject | **accepted, run failed** | **accepted, run failed** | n/a |
| missing | reject | reject | reject | no image | n/a |
| nested | `43` | same | same | same | equal |
| noheader | reject | reject | reject | no image | n/a |
| plain | `41` | same | same | same | equal |
| qualified | `{local,boolean,other}` | same | same | same | equal |
| quoted | `{atom,1,foo}` | same | same | same | equal |
| ready | `started` | same | same | same | equal |
| relative | `42` | same | same | same | equal |
| repeated | `same` | same | same | same | equal |
| river | `[4,16]` | same | same | same | equal |
| signal | `{5,9}` | same | same | same | equal |
| tinyapp | `{[4,16],17}` | **run failed** | same | **run failed** | equal |
| twice | `distinct` | same | same | same | equal |
| unbound | reject | reject | reject | no image | n/a |
| unknown | reject | reject | reject | no image | n/a |
| waiting | `expired` | same | same | same | equal |
| worker | `17` | same | same | same | equal |
