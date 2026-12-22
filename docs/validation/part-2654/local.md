# Erlang publish report for app

## Execution engines

### Clr (published)

- Erlang.Net.Runtime.Clr
- Erlang.Otp.Stdlib.Clr -&gt; Erlang.Net.Runtime.Clr
- Switch.Middle -&gt; Erlang.Net.Runtime.Clr

### Beam (published)

- Erlang.Otp.Stdlib.Beam -&gt; Erlang.Net.Runtime -&gt; Erlang.Net.Runtime.Beam
- Switch.Middle -&gt; Switch.Leaf -&gt; Erlang.Net.Runtime -&gt; Erlang.Net.Runtime.Beam

## Modules at startup

| Module | Kind | Backend | Reason | Providers | Dependencies |
| --- | --- | --- | --- | --- | --- |
| lists | OTP | Clr | project | Erlang.Otp.Stdlib.Clr |  |
| queue | OTP | Beam | Switch.Leaf/1.0.0 | Erlang.Otp.Stdlib.Beam | lists |
| app | User | Clr | Only implementation | app.dll (Clr) |  |
| leaf | User | Beam | ErlangModuleOverride | leaf.dll (Both) |  |
| middle | User | Clr | Only implementation | middle.dll (Clr) |  |

## Restored packages and projects

| Dependency | Version | Kind | Required by | Reason | Published files |
| --- | --- | --- | --- | --- | --- |
| Erlang.Net.Beam.Format | 0.1.0 | package | Erlang.Net.Runtime.Core |  | 1 |
| Erlang.Net.Runtime | 0.1.0 | package | Erlang.Otp.Stdlib.Beam, Switch.Leaf |  | 1 |
| Erlang.Net.Runtime.Beam | 0.1.0 | package | Erlang.Net.Runtime |  | 1 |
| Erlang.Net.Runtime.Clr | 0.1.0 | package | Erlang.Otp.Stdlib.Clr, Switch.Leaf, Switch.Middle | Application source backend | 1 |
| Erlang.Net.Runtime.Core | 0.1.0 | package | Erlang.Net.Runtime, Erlang.Net.Runtime.Beam, Erlang.Otp.Behaviours, Erlang.Otp.Kernel.Managed, Erlang.Otp.Stdlib.Managed |  | 4 |
| Erlang.Net.Serialization | 0.1.0 | package | Erlang.Net.Beam.Format, Erlang.Net.Runtime.Core |  | 1 |
| Erlang.Net.Terms | 0.1.0 | package | Erlang.Net.Runtime.Core, Erlang.Net.Serialization |  | 1 |
| Erlang.Otp.Behaviours | 0.1.0 | package | Erlang.Net.Runtime.Clr |  | 1 |
| Erlang.Otp.Kernel.Managed | 0.1.0 | package | Erlang.Net.Runtime, Erlang.Otp.Behaviours |  | 1 |
| Erlang.Otp.Stdlib.Beam | 0.1.0 | package |  | OTP queue requested by Switch.Leaf/1.0.0 | 1 |
| Erlang.Otp.Stdlib.Clr | 0.1.0 | package |  | OTP lists requested by project | 98 |
| Erlang.Otp.Stdlib.Managed | 0.1.0 | package | Erlang.Net.Runtime, Erlang.Otp.Behaviours, Erlang.Otp.Kernel.Managed |  | 1 |
| Switch.Leaf | 1.0.0 | project | Switch.Middle |  | 2 |
| Switch.Middle | 1.0.0 | project |  | ProjectReference | 1 |
