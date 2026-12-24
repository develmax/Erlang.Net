# Part 2708 — Native resources and writable binary pressure

Windows x64. OTP 29.2.1, SDK 10.0.405, runtime 10.0.11. [Native checks](native-pinned.json), [regression](regression-pinned.json), [paired results](report.json), [source verification](pins.json). The paired run reuses [Part 2706 inputs](../part-2706/README.md) and covers 381 of 1,683 signatures. The 434 distinct focused cases are a subset of 10,746.

## Native reference

Copy [heap_resource.c](heap_resource.c) and [heap_resource.erl](heap_resource.erl) to an empty scratch directory. Use an x64 Visual Studio developer prompt with OTP_ROOT set to the OTP 29.2.1 installation.

    cl /nologo /LD /MD /I"%OTP_ROOT%\usr\include" heap_resource.c
    "%OTP_ROOT%\bin\erlc.exe" heap_resource.erl
    "%OTP_ROOT%\bin\erl.exe" -noshell -s heap_resource run -s init stop

[OTP results](otp.txt) list the type, shared flag, limit and either an exit or combined young and old binary words before allocation, after allocation and after GC, followed by process_info(binary) backing sizes.

The 1 MiB native resource has 40 bytes of overhead and charges 131,077 words, even as a 100-byte view. Both the magic reference and view hit a 10,000-word shared limit. Only the view appears in the binary list. Six corresponding managed cases use native resource roots in the owned heap and verify exits, words and visible rows. They do not load the reference DLL into the managed runtime.

The writable reference grows to 258 visible bytes and charges 32 words before GC. Its 516-byte backing gives 64 retained words after collection. The managed source test checks incremental pressure across appends, capacity, aliases, collection resets and shrinkage. Allocation pressure and retained storage are separate counters. Only committed headers contribute, once per header.

## Environment

Replay each ExactCases list with repeated --case arguments. The [first run](unadmitted-runtime.json) on .NET 10.0.16 rejected the ETS object extent measurement. Both runtime hashes matched project pins for the cached Microsoft.NETCore.App.Runtime.win-x64 10.0.11 package. An isolated host used its hostfxr, native and lib/net10.0 files. Both focused groups and the paired audit ran on that host.

The local OTP source checkout is a different revision. Measurements came from the pinned executable. GC scheduling, exact peaks, other magic providers, full NIF behavior and crash report parity remain open. Readiness uses the historical Part 2649 full input.
