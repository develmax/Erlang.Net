// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/kernel/src/raw_file_io_delayed.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class DelayedFileNames
{
    internal const string Module = LocalFileNames.Delayed;
    internal const string TimerKey = "timer";
    internal const string None = "none";
    internal const string PidKey = "pid";
    internal const string Size = "delay_size";
    internal const string Time = "delay_time";
    internal const string DelayedWrite = "delayed_write";
    internal const string TimedOut = "$timed_out";
    internal const string Reset = "$reset_timeout";
    internal const string Synchronous = "$synchronous_flush";
    internal const string Wait = "$wait";
    internal const string Cast = "cast";
    internal const string SendAfter = "send_after";
    internal const string CancelTimer = "cancel_timer";
    internal const string Async = "async";
    internal const int DefaultSize = 64 << 10;
    internal const int DefaultTime = 2000;
}
