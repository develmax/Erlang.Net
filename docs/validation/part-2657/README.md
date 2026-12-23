# OTP application validation, part 2657

Windows, .NET SDK 10.0.400, installed Erlang/OTP 29.2.1. The feed reused the previous local implementation packages. The current compiler, Build.Tasks, Erlang.Net.Sdk, templates and OTP SDK were built locally. Applications were tested with isolated package caches. The existing regression suites overlapped the final resource-path correction. The application suite used the corrected SDK.

* [Applications](applications.txt) runs [the permanent script](../../../tools/validate-erlang-applications.ps1). ERTS loads two applications via the exported code paths and sys.config, verifies metadata, configuration, private file contents and result. The .NET checks use CLR and BEAM independently and together. The suite compares project and package artifacts, checks a transitive three-application chain, rejects invalid input and loads a prebuilt image on ERTS.
* The [example](../../../examples/SdkApplications) was copied into an isolated feed workspace. Its dotnet run, published CLR, published BEAM on .NET and installed ERTS executions each returned 42. Inspect [pricing.app](pricing.app.txt), [shop.app](shop.app.txt), [the merged settings](sys.config.txt) and [the application graph](applications.json).
* Existing checks cover [layouts](layouts.txt), [variants](variants.txt), [OTP packages](matrix.txt), [switching references](switch.txt), [transitive dependencies](graph.txt) and [language SDK](base.txt). Each transcript contains the PASS lines from one run.
* [Solution](build.txt), [source-plan hashes](plans.json) and [raw source bindings](bindings.json) are independent checks. Readiness reused the existing runtime test report. The compiler change adds a data-only parser entry, with no runtime export change.

No new full runtime suite, cross-platform run, controller lifecycle test, native observation collection, full OTP corpus generation or hosted CI result is claimed.
