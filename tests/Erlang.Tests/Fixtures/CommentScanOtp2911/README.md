# OTP 29.1.1 comment scanner contract probe

The Erlang script records terms from installed, unmodified OTP 29.1.1's four
public scanner functions. The ETF and input bytes are preserved companion data.
The fixture-only .NET program compares return values, exception classes and
reasons with the selected managed scanner.

    dotnet run --project ../../../../tools/Validation/Erlang.CommentScanOracleProbe/Erlang.CommentScanOracleProbe.csproj -- .
    dotnet run --project ../../../../tools/Validation/Erlang.CommentScanOracleProbe/Erlang.CommentScanOracleProbe.csproj -- . file

Run from this directory; use a normal checkout toolchain. The first run covers
88 in-memory cases. The second covers 32 file cases. The file probe supplies
an OS-backed reader at the file:read_file/1 export and a no-op sink at the
error_logger:error_msg/2 export; it does not prove the standard file server
or error logger are started by minimal library selection. Production selection
does not install either test callback.

The independent native oracle can be regenerated with `escript oracle.escript .`
from this directory using OTP 29.1.1. The managed runtime selection explicitly
supplies string:trim/2 and its own list and Unicode dependencies. This exercises
the production character and grapheme handling, not a test-side trim routine.

The separate opt-in standard boot integration uses the actual pinned OTP file
and logging services. Set ERLANG_TEST_COMMENT_SCAN_STANDARD_BOOT=1 and run
Erlang.Tests.dll --standard79-412-child <absolute-output> <absolute-admission>.
The admission receipt is the same Windows OTP admission used by the existing
standard boot test. The output's comment-scan-passed.txt denotes success.
