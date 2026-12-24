# Component catalog

## Follow a call

A .erlproj resolves the SDK at restore. Build tasks pass Erlang source and headers to the compiler. The generated CLR path registers definitions from an assembly. The BEAM path prepares bytecode and publishes images to the module registry. The active process supplies the calling context in both paths. The shared runtime owns mailboxes and terms.

For each module choose the library implementation separately from the application backend. An original image may depend on managed primitives. A managed module may call another module with an original backend. Record module ownership at startup and keep it stable for the runtime session. See [selection rules](https://github.com/develmax/Erlang.Net/tree/main/docs/RUNTIME_LIBRARY_SELECTION.md).

## Solution projects

The project name and the NuGet ID can differ. Select the **NuGet ID** for an individual upload. Internal tools have no standalone release in PackErlang.proj.

| Source project | NuGet ID or delivery | Responsibility and diagnostic entry point |
| --- | --- | --- |
| [Erlang.Analysis](https://github.com/develmax/Erlang.Net/tree/main/src/Compiler/Erlang.Analysis/Erlang.Analysis.csproj) | `Erlang.Analysis` | Infer types across modules and cache analysis in persistent lookup tables. Start here for stale analysis results. |
| [Erlang.Compiler](https://github.com/develmax/Erlang.Net/tree/main/src/Compiler/Erlang.Compiler/Erlang.Compiler.csproj) | `Erlang.Net.Compiler` | Parse and bind Erlang source and emit BEAM or C#. Reproduce a diagnostic with the original include paths. |
| [Erlang.Net.Templates](https://github.com/develmax/Erlang.Net/tree/main/src/Integration/Erlang.Net.Templates/Erlang.Net.Templates.csproj) | `Erlang.Net.Templates` | Install console, library and test scaffolding. Generated projects pin the SDK used to build the templates. |
| [Erlang.Net](https://github.com/develmax/Erlang.Net/tree/main/src/Integration/Erlang.Net/Erlang.Net.csproj) | `Erlang.Net.Hybrid` | Bring the C# integration into a mixed project through a package reference. |
| [Erlang.Net.Sdk](https://github.com/develmax/Erlang.Net/tree/main/src/Integration/Erlang.Net.Sdk/Erlang.Net.Sdk.csproj) | `Erlang.Net.Sdk` | Resolve .erlproj inputs, select backends, call the compiler and orchestrate publish and test. |
| [Erlang.LanguageServer](https://github.com/develmax/Erlang.Net/tree/main/src/Integration/Erlang.LanguageServer/Erlang.LanguageServer.csproj) | Bundled or internal | Provide navigation and diagnostics over stdio. Shipped inside the editor extensions and SDK tooling. |
| [Erlang.TestAdapter](https://github.com/develmax/Erlang.Net/tree/main/src/Integration/Erlang.TestAdapter/Erlang.TestAdapter.csproj) | Bundled or internal | Connect Erlang tests to VSTest. Check adapter discovery separately from test execution. |
| [Erlang.CSharp.MSBuild](https://github.com/develmax/Erlang.Net/tree/main/src/Integration/Erlang.CSharp.MSBuild/Erlang.CSharp.MSBuild.csproj) | `Erlang.Net.CSharp` | Build Erlang sources in a C# project and supply the compiler and MSBuild targets. |
| [Erlang.Otp.Behaviours](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Managed/Erlang.Otp.Behaviours/Erlang.Otp.Behaviours.csproj) | `Erlang.Otp.Behaviours` | Support OTP behaviours in the managed runtime. Check the specific callback contract before adopting it. |
| [Erlang.Otp.Kernel](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Managed/Erlang.Otp.Kernel/Erlang.Otp.Kernel.csproj) | `Erlang.Otp.Kernel.Managed` | Provide managed kernel modules. Inspect registration and startup when a process service is missing. |
| [Erlang.Otp.Stdlib](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Managed/Erlang.Otp.Stdlib/Erlang.Otp.Stdlib.csproj) | `Erlang.Otp.Stdlib.Managed` | Provide managed standard library modules. Compare a disputed function with its original backend. |
| [Erlang.DriverHost](https://github.com/develmax/Erlang.Net/tree/main/src/Runtime/Erlang.DriverHost/Erlang.DriverHost.csproj) | Bundled or internal | Host driver interactions out of process. Inspect exit status and protocol framing before debugging a caller. |
| [Erlang.Beam.Format](https://github.com/develmax/Erlang.Net/tree/main/src/Runtime/Erlang.Beam.Format/Erlang.Beam.Format.csproj) | `Erlang.Net.Beam.Format` | Decode BEAM structure and chunks. Format acceptance precedes execution. |
| [Erlang.Runtime.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Runtime/Erlang.Runtime.Beam/Erlang.Runtime.Beam.csproj) | `Erlang.Net.Runtime.Beam` | Execute supported bytecode on the shared runtime. Capture module and instruction for a failing image. |
| [Erlang.Runtime.Clr](https://github.com/develmax/Erlang.Net/tree/main/src/Runtime/Erlang.Runtime.Clr/Erlang.Runtime.Clr.csproj) | `Erlang.Net.Runtime.Clr` | Execute generated definitions with managed OTP dependencies. Check generated registration before calling a module. |
| [Erlang.Runtime.Core](https://github.com/develmax/Erlang.Net/tree/main/src/Runtime/Erlang.Runtime.Core/Erlang.Runtime.Core.csproj) | `Erlang.Net.Runtime.Core` | Own process lifecycle, scheduling, mailboxes and shared primitives. Await process completion independently of replies. |
| [Erlang.Runtime](https://github.com/develmax/Erlang.Net/tree/main/src/Runtime/Erlang.Runtime/Erlang.Runtime.csproj) | `Erlang.Net.Runtime` | Compose the runtime with the BEAM engine and managed kernel and standard library. Use for an embedded BEAM host. |
| [Erlang.Serialization](https://github.com/develmax/Erlang.Net/tree/main/src/Runtime/Erlang.Serialization/Erlang.Serialization.csproj) | `Erlang.Net.Serialization` | Encode and decode external terms. Test round trips including integer width and binary boundaries. |
| [Erlang.Terms](https://github.com/develmax/Erlang.Net/tree/main/src/Runtime/Erlang.Terms/Erlang.Terms.csproj) | `Erlang.Net.Terms` | Represent atoms, numbers, lists, tuples, maps and bitstrings. Use explicit conversions at the C# boundary. |
| [Erlang.BeamBuild](https://github.com/develmax/Erlang.Net/tree/main/tools/Build/Erlang.BeamBuild/Erlang.BeamBuild.csproj) | Bundled or internal | Build BEAM resources for MSBuild consumers. Inspect generated paths and embedding when an image is absent. |
| [Erlang.OtpUpdate](https://github.com/develmax/Erlang.Net/tree/main/tools/Build/Erlang.OtpUpdate/Erlang.OtpUpdate.csproj) | Bundled or internal | Maintain the pinned upstream baseline. Keep updates separate from ordinary package builds. |
| [Erlang.Build.Tasks](https://github.com/develmax/Erlang.Net/tree/main/tools/Build/Erlang.Build.Tasks/Erlang.Build.Tasks.csproj) | `Erlang.Build.Tasks` | Execute build tasks from MSBuild. Inspect a binary log for task inputs and tool failures. |
| [Erlang.Otp.Sdk](https://github.com/develmax/Erlang.Net/tree/main/tools/Build/Erlang.Otp.Sdk/Erlang.Otp.Sdk.csproj) | Bundled or internal | Resolve OTP package inputs for build tooling. Inspect application catalogs and dependency versions. |
| [Erlang.Style](https://github.com/develmax/Erlang.Net/tree/main/tools/Build/Erlang.Style/Erlang.Style.csproj) | Bundled or internal | Run repository style checks during development. Keep this tool out of application publish folders. |
| [Erlang.Tool](https://github.com/develmax/Erlang.Net/tree/main/tools/Build/Erlang.Tool/Erlang.Tool.csproj) | `Erlang.Net.Tool` | Expose compiler and preprocessor commands. Use compile-beam for images and compile for C# generation. |

The [VS Code extension](https://github.com/develmax/Erlang.Net/tree/main/src/Integration/Erlang.Net.VSCode) packages JavaScript commands, its manifest and the language server. The [Visual Studio extension](https://github.com/develmax/Erlang.Net/tree/main/src/Integration/Erlang.Net.VisualStudio) compiles against the installed editor and packages project templates, MEF components and a server. See [editor setup](Editors.md).

## Original OTP application packages

Each project below embeds pinned OTP resources. The name is the package ID. Use [OTP package selection](https://github.com/develmax/Erlang.Net/tree/main/docs/OTP_PACKAGES.md) to resolve dependencies. Availability in a package does not guarantee native support or semantic parity. In particular, check platform and native prerequisites before using GUI, network or security services.

| Group | Project and package | Scope |
| --- | --- | --- |
| Data | [Erlang.Otp.Asn1.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Data/Erlang.Otp.Asn1.Beam/Erlang.Otp.Asn1.Beam.csproj) | ASN.1 codecs |
| Data | [Erlang.Otp.Mnesia.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Data/Erlang.Otp.Mnesia.Beam/Erlang.Otp.Mnesia.Beam.csproj) | Distributed database |
| Data | [Erlang.Otp.Xmerl.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Data/Erlang.Otp.Xmerl.Beam/Erlang.Otp.Xmerl.Beam.csproj) | XML processing |
| Development | [Erlang.Otp.CommonTest.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Development/Erlang.Otp.CommonTest.Beam/Erlang.Otp.CommonTest.Beam.csproj) | Test suites |
| Development | [Erlang.Otp.Compiler.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Development/Erlang.Otp.Compiler.Beam/Erlang.Otp.Compiler.Beam.csproj) | Upstream compiler |
| Development | [Erlang.Otp.Dialyzer.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Development/Erlang.Otp.Dialyzer.Beam/Erlang.Otp.Dialyzer.Beam.csproj) | Static analysis |
| Development | [Erlang.Otp.Eunit.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Development/Erlang.Otp.Eunit.Beam/Erlang.Otp.Eunit.Beam.csproj) | EUnit tests |
| Development | [Erlang.Otp.Parsetools.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Development/Erlang.Otp.Parsetools.Beam/Erlang.Otp.Parsetools.Beam.csproj) | Lexer and parser tools |
| Development | [Erlang.Otp.RuntimeTools.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Development/Erlang.Otp.RuntimeTools.Beam/Erlang.Otp.RuntimeTools.Beam.csproj) | Runtime diagnostics |
| Development | [Erlang.Otp.SyntaxTools.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Development/Erlang.Otp.SyntaxTools.Beam/Erlang.Otp.SyntaxTools.Beam.csproj) | Syntax trees |
| Development | [Erlang.Otp.Tools.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Development/Erlang.Otp.Tools.Beam/Erlang.Otp.Tools.Beam.csproj) | Development utilities |
| Documentation | [Erlang.Otp.Edoc.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Documentation/Erlang.Otp.Edoc.Beam/Erlang.Otp.Edoc.Beam.csproj) | Source documentation |
| Foundation | [Erlang.Otp.Erts.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Foundation/Erlang.Otp.Erts.Beam/Erlang.Otp.Erts.Beam.csproj) | Runtime support modules |
| Foundation | [Erlang.Otp.Kernel.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Foundation/Erlang.Otp.Kernel.Beam/Erlang.Otp.Kernel.Beam.csproj) | Core system services |
| Foundation | [Erlang.Otp.Sasl.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Foundation/Erlang.Otp.Sasl.Beam/Erlang.Otp.Sasl.Beam.csproj) | Release handling |
| Foundation | [Erlang.Otp.Stdlib.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Erlang.Otp.Stdlib.Beam.csproj) | Standard functions |
| Gui | [Erlang.Otp.Debugger.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Gui/Erlang.Otp.Debugger.Beam/Erlang.Otp.Debugger.Beam.csproj) | Debugging tools |
| Gui | [Erlang.Otp.Et.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Gui/Erlang.Otp.Et.Beam/Erlang.Otp.Et.Beam.csproj) | Event tracing |
| Gui | [Erlang.Otp.Observer.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Gui/Erlang.Otp.Observer.Beam/Erlang.Otp.Observer.Beam.csproj) | System inspection |
| Gui | [Erlang.Otp.Reltool.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Gui/Erlang.Otp.Reltool.Beam/Erlang.Otp.Reltool.Beam.csproj) | Release assembly |
| Gui | [Erlang.Otp.Wx.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Gui/Erlang.Otp.Wx.Beam/Erlang.Otp.Wx.Beam.csproj) | GUI bindings |
| Networking | [Erlang.Otp.Diameter.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Networking/Erlang.Otp.Diameter.Beam/Erlang.Otp.Diameter.Beam.csproj) | Diameter protocol |
| Networking | [Erlang.Otp.Eldap.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Networking/Erlang.Otp.Eldap.Beam/Erlang.Otp.Eldap.Beam.csproj) | LDAP client |
| Networking | [Erlang.Otp.Ftp.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Networking/Erlang.Otp.Ftp.Beam/Erlang.Otp.Ftp.Beam.csproj) | FTP transfers |
| Networking | [Erlang.Otp.Inets.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Networking/Erlang.Otp.Inets.Beam/Erlang.Otp.Inets.Beam.csproj) | Internet services |
| Networking | [Erlang.Otp.Megaco.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Networking/Erlang.Otp.Megaco.Beam/Erlang.Otp.Megaco.Beam.csproj) | Media gateway control |
| Networking | [Erlang.Otp.Snmp.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Networking/Erlang.Otp.Snmp.Beam/Erlang.Otp.Snmp.Beam.csproj) | Network management |
| Networking | [Erlang.Otp.Tftp.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Networking/Erlang.Otp.Tftp.Beam/Erlang.Otp.Tftp.Beam.csproj) | TFTP transfers |
| Platform | [Erlang.Otp.Odbc.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Platform/Erlang.Otp.Odbc.Beam/Erlang.Otp.Odbc.Beam.csproj) | Database connectivity |
| Platform | [Erlang.Otp.OsMon.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Platform/Erlang.Otp.OsMon.Beam/Erlang.Otp.OsMon.Beam.csproj) | OS monitoring |
| Security | [Erlang.Otp.Crypto.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Security/Erlang.Otp.Crypto.Beam/Erlang.Otp.Crypto.Beam.csproj) | Cryptographic interfaces |
| Security | [Erlang.Otp.PublicKey.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Security/Erlang.Otp.PublicKey.Beam/Erlang.Otp.PublicKey.Beam.csproj) | Certificate and key handling |
| Security | [Erlang.Otp.Ssh.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Security/Erlang.Otp.Ssh.Beam/Erlang.Otp.Ssh.Beam.csproj) | Secure shell |
| Security | [Erlang.Otp.Ssl.Beam](https://github.com/develmax/Erlang.Net/tree/main/src/Otp/Original/Security/Erlang.Otp.Ssl.Beam/Erlang.Otp.Ssl.Beam.csproj) | TLS services |

## Validation and maintenance

- [Tests](https://github.com/develmax/Erlang.Net/tree/main/tests) include the core suite, per-library tests and process probes. Run the owning suite before broad comparisons. Preserve the exact backend, input and exit reason.
- [Validation tools](https://github.com/develmax/Erlang.Net/tree/main/tools/Validation) and [benchmarks](https://github.com/develmax/Erlang.Net/tree/main/benchmarks) serve different purposes. Compare semantic results first, then measure representative workloads in Release mode.
- [Build targets](https://github.com/develmax/Erlang.Net/tree/main/build) connect source and images to consumers. Check the evaluated project when a file exists but is missing from the output.
- [License inventory](https://github.com/develmax/Erlang.Net/tree/main/licenses) and [OTP port notes](https://github.com/develmax/Erlang.Net/tree/main/docs/OTP-PORTS.md) track provenance. Keep notices with redistributed resources.
