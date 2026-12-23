# Domain naming and BEAM reader checks

Local Windows x64, .NET SDK 10.0.400, OTP 29.2.1.

* [35 focused runtime checks](focused.txt) exercise register ownership, source locations, debugger profiles, receive and memory handling.
* [Monitor test](monitor.txt) passed on retry with DOTNET_PROCESSOR_COUNT=2. A cold run exceeded the default 15-second harness budget while initializing the reference installation. The separate direct run completed in 98 seconds. No timeout was changed. Compiled the renamed monitor_original.erl with OTP and compared all ten raw ETF outcomes with the managed run. All ten matched.
* [Source locations](locations.txt) and [register capacity](capacity.txt) passed in the native GC test host. Used the four BEAM images and reference ETF from the Linux CI capacity fixture.
* [BEAM import reader](imports.txt) was called for 13 images from the Linux dynamic apply and atomics artifacts. The local replay proceeded past reflection to the host-specific Linux executable check. The full Linux comparison remains a CI check.

The audit covers the branch diff, including moved BEAM declarations and their reflection consumers. Existing references to outside runtime members, protocol keys and historical test IDs may still contain legacy numbering.
