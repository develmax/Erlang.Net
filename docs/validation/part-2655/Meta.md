# Erlang publish report for App

## Publication size and alternatives

Published bytes: 31463616


Evaluate each alternative separately. Estimates count disappearing package files only. Rebuild to measure the net change. Removing alternatives can disable launch-time switching or dynamic loading.

### Use planned OTP packages

- Action: Remove PackageReference to Erlang.Otp.Stdlib after checking dynamic usage. Keep ErlangOtp requirements.
- Packages removed: Erlang.Net.Runtime, Erlang.Net.Runtime.Beam, Erlang.Net.Runtime.Clr, Erlang.Otp.Behaviours, Erlang.Otp.Stdlib, Erlang.Otp.Stdlib.Beam, Erlang.Otp.Stdlib.Clr
- Estimated package bytes removed: 23218688

### Remove Clr

- Action: Remove PackageReference to Erlang.Otp.Stdlib after checking dynamic usage. Keep ErlangOtp requirements.
- Packages removed: Erlang.Net.Runtime, Erlang.Net.Runtime.Beam, Erlang.Net.Runtime.Clr, Erlang.Otp.Behaviours, Erlang.Otp.Stdlib, Erlang.Otp.Stdlib.Beam, Erlang.Otp.Stdlib.Clr
- Estimated package bytes removed: 23218688

### Remove Beam

- Action: Remove PackageReference to Erlang.Otp.Stdlib after checking dynamic usage. Keep ErlangOtp requirements.
- Packages removed: Erlang.Net.Runtime, Erlang.Net.Runtime.Beam, Erlang.Net.Runtime.Clr, Erlang.Otp.Behaviours, Erlang.Otp.Stdlib, Erlang.Otp.Stdlib.Beam, Erlang.Otp.Stdlib.Clr
- Estimated package bytes removed: 23218688

## Execution engines

### Clr (published)

- Erlang.Otp.Stdlib -&gt; Erlang.Otp.Stdlib.Clr -&gt; Erlang.Net.Runtime.Clr

### Beam (published)

- Erlang.Otp.Stdlib -&gt; Erlang.Otp.Stdlib.Beam -&gt; Erlang.Net.Runtime -&gt; Erlang.Net.Runtime.Beam

## Modules at startup

| Module | Kind | Backend | Reason | Providers | Dependencies |
| --- | --- | --- | --- | --- | --- |
| lists | OTP | Managed | project | Erlang.Otp.Stdlib.Managed |  |

## Restored packages and projects

| Dependency | Version | Kind | Required by | Reason | Published files |
| --- | --- | --- | --- | --- | --- |
| Erlang.Net.Beam.Format | 0.1.0 | package | Erlang.Net.Runtime.Core |  | 1 |
| Erlang.Net.Runtime | 0.1.0 | package | Erlang.Otp.Stdlib.Beam |  | 1 |
| Erlang.Net.Runtime.Beam | 0.1.0 | package | Erlang.Net.Runtime |  | 1 |
| Erlang.Net.Runtime.Clr | 0.1.0 | package | Erlang.Otp.Stdlib.Clr |  | 1 |
| Erlang.Net.Runtime.Core | 0.1.0 | package | Erlang.Net.Runtime, Erlang.Net.Runtime.Beam, Erlang.Otp.Behaviours, Erlang.Otp.Kernel.Managed, Erlang.Otp.Stdlib.Managed |  | 4 |
| Erlang.Net.Serialization | 0.1.0 | package | Erlang.Net.Beam.Format, Erlang.Net.Runtime.Core |  | 1 |
| Erlang.Net.Terms | 0.1.0 | package | Erlang.Net.Runtime.Core, Erlang.Net.Serialization |  | 1 |
| Erlang.Otp.Behaviours | 0.1.0 | package | Erlang.Net.Runtime.Clr |  | 1 |
| Erlang.Otp.Kernel.Managed | 0.1.0 | package | Erlang.Net.Runtime, Erlang.Otp.Behaviours | Managed OTP bootstrap | 1 |
| Erlang.Otp.Stdlib | 0.1.0 | package |  | PackageReference | 0 |
| Erlang.Otp.Stdlib.Beam | 0.1.0 | package | Erlang.Otp.Stdlib |  | 1 |
| Erlang.Otp.Stdlib.Clr | 0.1.0 | package | Erlang.Otp.Stdlib |  | 98 |
| Erlang.Otp.Stdlib.Managed | 0.1.0 | package | Erlang.Net.Runtime, Erlang.Otp.Behaviours, Erlang.Otp.Kernel.Managed, Erlang.Otp.Stdlib | OTP lists requested by project | 1 |
