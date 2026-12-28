// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/raw_file_io_{compressed,deflate,inflate,delayed}.erl.
// Copyright Ericsson AB 2017-2025. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class RawFileStateNames
{
    internal const string Init = "init";
    internal const string CallbackMode = "callback_mode";
    internal const string Terminate = "terminate";
    internal const string StateFunctions = "state_functions";
    internal const string Opening = "opening";
    internal const string Opened = "opened";
    internal const string Secret = "secret";
    internal const string BufferKey = "buffer";
    internal const string OpenMessage = "$open";
    internal const string Postpone = "postpone";
    internal const string Info = "info";
    internal const string Reply = "reply";
    internal const string NextState = "next_state";
    internal const string KeepState = "keep_state";
    internal const string KeepData = "keep_state_and_data";
    internal const string Stop = "stop";
    internal const string StopReply = "stop_and_reply";
    internal const string Shutdown = "shutdown";
    internal const string ProtocolViolation = "protocol_violation";
    internal const string Normal = "normal";
    internal const string NoProc = "noproc";
    internal const string Kill = "kill";
    internal const string SendFile = "sendfile";
    internal const string BadGenerator = "bad_generator";
    internal const string BadRecord = "badrecord";
    internal const string InternalResource = "internal_get_nif_resource";
}
