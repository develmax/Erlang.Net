# Erlang publish report for App

## Publication size and alternatives

Published bytes: 8218852

Measured bytes saved against baseline: 23244764 (before: 31463616)


Evaluate each alternative separately. Estimates count disappearing package files only. Rebuild to measure the net change. Removing alternatives can disable launch-time switching or dynamic loading.

## Execution engines

### Clr (absent)


### Beam (absent)


## Modules at startup

| Module | Kind | Backend | Reason | Providers | Dependencies |
| --- | --- | --- | --- | --- | --- |
| lists | OTP | Managed | project | Erlang.Otp.Stdlib.Managed |  |

## Restored packages and projects

| Dependency | Version | Kind | Required by | Reason | Published files |
| --- | --- | --- | --- | --- | --- |
| Erlang.Net.Beam.Format | 0.1.0 | package | Erlang.Net.Runtime.Core |  | 1 |
| Erlang.Net.Runtime.Core | 0.1.0 | package | Erlang.Otp.Kernel.Managed, Erlang.Otp.Stdlib.Managed |  | 4 |
| Erlang.Net.Serialization | 0.1.0 | package | Erlang.Net.Beam.Format, Erlang.Net.Runtime.Core |  | 1 |
| Erlang.Net.Terms | 0.1.0 | package | Erlang.Net.Runtime.Core, Erlang.Net.Serialization |  | 1 |
| Erlang.Otp.Kernel.Managed | 0.1.0 | package |  | Managed OTP bootstrap | 1 |
| Erlang.Otp.Stdlib.Managed | 0.1.0 | package | Erlang.Otp.Kernel.Managed | OTP lists requested by project | 1 |
