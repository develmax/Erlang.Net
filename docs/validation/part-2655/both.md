# Erlang publish report for app

## Publication size and alternatives

Published bytes: 8843246


Evaluate each alternative separately. Estimates count disappearing package files only. Rebuild to measure the net change. Removing alternatives can disable launch-time switching or dynamic loading.

### Keep startup selections

- Action: ErlangModuleOverride Include=&quot;fee&quot; Backend=&quot;Clr&quot;
- Action: ErlangModuleOverride Include=&quot;orders&quot; Backend=&quot;Clr&quot;
- Action: ErlangModuleOverride Include=&quot;price&quot; Backend=&quot;Clr&quot;
- Packages removed: Sample.mathlib.Beam, Sample.orders.Beam
- Estimated package bytes removed: 14848

### Remove Clr

- Action: ErlangBackend=Beam
- Action: ErlangLibraryBackend=Both
- Action: ErlangModuleOverride Include=&quot;app&quot; Backend=&quot;Beam&quot;
- Action: ErlangModuleOverride Include=&quot;fee&quot; Backend=&quot;Beam&quot;
- Action: ErlangModuleOverride Include=&quot;orders&quot; Backend=&quot;Beam&quot;
- Action: ErlangModuleOverride Include=&quot;price&quot; Backend=&quot;Beam&quot;
- Action: ErlangSource app.erl Backend=Beam
- Changed startup choices: app, fee, orders, price
- Packages removed: Erlang.Net.Runtime.Clr, Erlang.Otp.Behaviours, Sample.mathlib.Clr, Sample.orders.Clr
- Estimated package bytes removed: 448512

### Remove Beam

- Action: ErlangBackend=Clr
- Action: ErlangLibraryBackend=Both
- Action: ErlangModuleOverride Include=&quot;fee&quot; Backend=&quot;Clr&quot;
- Action: ErlangModuleOverride Include=&quot;orders&quot; Backend=&quot;Clr&quot;
- Action: ErlangModuleOverride Include=&quot;price&quot; Backend=&quot;Clr&quot;
- Action: ErlangSource app.erl Backend=Clr
- Packages removed: Erlang.Net.Runtime, Erlang.Net.Runtime.Beam, Sample.mathlib.Beam, Sample.orders.Beam
- Estimated package bytes removed: 165376

## Execution engines

### Clr (published)

- Erlang.Net.Runtime.Clr
- Sample.mathlib.Clr -&gt; Erlang.Net.Runtime.Clr
- Sample.orders.Clr -&gt; Erlang.Net.Runtime.Clr

### Beam (published)

- Erlang.Net.Runtime -&gt; Erlang.Net.Runtime.Beam
- Sample.mathlib.Beam -&gt; Erlang.Net.Runtime -&gt; Erlang.Net.Runtime.Beam
- Sample.orders.Beam -&gt; Erlang.Net.Runtime -&gt; Erlang.Net.Runtime.Beam

## Modules at startup

| Module | Kind | Backend | Reason | Providers | Dependencies |
| --- | --- | --- | --- | --- | --- |
| app | User | Clr | Default (launch option can change it) | app.dll (Both) |  |
| fee | User | Clr | Default (launch option can change it) | Sample.mathlib.Beam.dll (Beam), Sample.mathlib.Clr.dll (Clr) |  |
| orders | User | Clr | Default (launch option can change it) | Sample.orders.Beam.dll (Beam), Sample.orders.Clr.dll (Clr) |  |
| price | User | Clr | Default (launch option can change it) | Sample.mathlib.Beam.dll (Beam), Sample.mathlib.Clr.dll (Clr) |  |

## Restored packages and projects

| Dependency | Version | Kind | Required by | Reason | Published files |
| --- | --- | --- | --- | --- | --- |
| Erlang.Net.Beam.Format | 0.1.0 | package | Erlang.Net.Runtime.Core |  | 1 |
| Erlang.Net.Runtime | 0.1.0 | package | Sample.mathlib.Beam, Sample.orders.Beam | Application source backend | 1 |
| Erlang.Net.Runtime.Beam | 0.1.0 | package | Erlang.Net.Runtime |  | 1 |
| Erlang.Net.Runtime.Clr | 0.1.0 | package | Sample.mathlib.Clr, Sample.orders.Clr | Application source backend | 1 |
| Erlang.Net.Runtime.Core | 0.1.0 | package | Erlang.Net.Runtime, Erlang.Net.Runtime.Beam, Erlang.Otp.Behaviours, Erlang.Otp.Kernel.Managed, Erlang.Otp.Stdlib.Managed |  | 4 |
| Erlang.Net.Serialization | 0.1.0 | package | Erlang.Net.Beam.Format, Erlang.Net.Runtime.Core |  | 1 |
| Erlang.Net.Terms | 0.1.0 | package | Erlang.Net.Runtime.Core, Erlang.Net.Serialization |  | 1 |
| Erlang.Otp.Behaviours | 0.1.0 | package | Erlang.Net.Runtime.Clr |  | 1 |
| Erlang.Otp.Kernel.Managed | 0.1.0 | package | Erlang.Net.Runtime, Erlang.Otp.Behaviours |  | 1 |
| Erlang.Otp.Stdlib.Managed | 0.1.0 | package | Erlang.Net.Runtime, Erlang.Otp.Behaviours, Erlang.Otp.Kernel.Managed |  | 1 |
| Sample.mathlib | 1.2.3 | package | Sample.orders, Sample.orders.Beam, Sample.orders.Clr |  | 0 |
| Sample.mathlib.Beam | 1.2.3 | package |  | Split catalog Sample.mathlib, fee available / Beam, price available / Beam | 1 |
| Sample.mathlib.Clr | 1.2.3 | package |  | Split catalog Sample.mathlib, fee selected / Clr, price selected / Clr | 1 |
| Sample.orders | 1.2.3 | package |  | PackageReference | 0 |
| Sample.orders.Beam | 1.2.3 | package |  | Split catalog Sample.orders, orders available / Beam | 1 |
| Sample.orders.Clr | 1.2.3 | package |  | Split catalog Sample.orders, orders selected / Clr | 1 |
