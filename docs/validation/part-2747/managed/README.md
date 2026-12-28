# Managed-only execution

The default runtime still accepts mixed code. Opt in when proving the execution
path of a managed module. The choice lasts for the lifetime of that VM.

```csharp
await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
    new RuntimeLibrarySelection([
        RuntimeModuleSelection.Managed("lists"),
        RuntimeModuleSelection.Managed("queue")
    ]),
    new RuntimeLibraryStartupOptions { ManagedOnly = true },
    CancellationToken.None
);
// Run the guest workload, join its workers and check their outcomes.
vm.AssertManagedOnly();
```

For a standalone VM use `new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true })`.
For manifests pass `RuntimeLibraryManifest.LoadManagedOnly(path)` to
`ProcessRuntime.CreateAsync`. The reader rejects a BEAM selection before opening
its image and the returned selection carries the restriction into startup.

The guard rejects BEAM selection, image preparation and publication, on-load
staging, interpreter entry, external port processes and the driver host.
It rejects *all* child process commands through those runtime paths, including
shell indirection. In-process IO still works. A rejected operation raises
`ManagedOnlyViolationException` with its operation and any available module,
function and arity. `FirstManagedOnlyViolation` records the first attempt even
if a guest or host callback catches the error. `AssertManagedOnly()` fails for
a mixed VM or any earlier rejection. Check guest outcomes separately. Missing
dependencies remain visible as ordinary guest errors.

The guard covers runtime dispatch. It trusts managed host code, including
explicit CLR selections. It does not sandbox plugins, native libraries,
external VMs or arbitrary .NET calls. The regular mixed-capable assembly still
embeds helper images. Strict execution uses the managed native catalog and the
same C# scheduler reply reducers without consulting those images.

## Isolated comparison

Run this command from the repository root, substituting the path to this folder
and absolute paths to the pinned SDK host and OTP 29.2.1 escript.

```powershell
py -3 <folder>/run.py <sdk>/dotnet.exe <otp>/bin/escript.exe
```

The script uses OTP only for the oracle. It rebuilds in a unique artifacts
directory, strips the retained OTP resources from that build, verifies the
output has no BEAM files or interpreter assembly and launches .NET with an
empty PATH and cleared Erlang runtime variables. Both probes check complete
queue and sort values, invalid and empty inputs, comparisons, monotonic GC
counters, scheduler and microstate transitions, row shapes and mailbox
isolation. The default VM uses the public scheduler flag. The explicit
`erts_internal`, `lists`, `queue` VM uses the native switch and also verifies
that an omitted `kernel_refc` dependency surfaces as `undef` on the public
path. This probe does not certify unrelated modules, statistics magnitudes,
CPU timing or the full OTP boot sequence.
