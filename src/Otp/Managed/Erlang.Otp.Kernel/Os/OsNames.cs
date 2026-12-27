// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2026. All Rights Reserved.
// C# port of OTP-29.2.1 lib/kernel/src/os.erl. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class OsNames
{
    internal const string Source = "os.erl";
    internal const string Version = "version";
    internal const string InitializeShell = "internal_init_cmd_shell";
    internal const string Find = "find_executable";
    internal const string Search = "find_executable1";
    internal const string Verify = "verify_executable";
    internal const string Split = "split_path";
    internal const string Extensions = "extensions";
    internal const string CanBeFull = "can_be_full_name";
    internal const string PathType = "pathtype";
    internal const string Join = "join";
    internal const string Relative = "relative";
    internal const string Regular = "regular";
    internal const string PathVariable = "PATH";
    internal const string Flatten = "flatten";
    internal const string Reverse = "reverse";
    internal const string Lowercase = "lowercase";
    internal const string Suffix = "suffix";
    internal const string Trim = "trim";
    internal const string Trailing = "trailing";
    internal const string Win32 = "win32";
    internal const string LegacyWindows = "windows";
    internal const string Unix = "unix";
    internal const string PathDot = ".";
    internal static readonly string[] WindowsSuffixes = [".exe", ".com", ".cmd", ".bat"];
    internal static readonly string[] UnixShells = ["/bin/sh", "/system/bin/sh"];
    internal const int ExecuteBits = 0x49; // 8#111
    internal const string Cmd = "cmd";
    internal const string DoCmd = "do_cmd";
    internal const string MakeCmd = "mk_cmd";
    internal const string CmdFailed = "command_failed";
    internal const string ShellVariable = "COMSPEC";
    internal const string Kernel = "kernel";
    internal const string ShellOption = "os_cmd_shell";
    internal const string ShellKey = "kernel_os_cmd_shell";
    internal const string DefaultShell = "cmd";
    internal const string LegacyShell = "command.com";
    internal const string WindowsArguments = " /c";
    internal const string UnixArguments = " -s unix:cmd";
    internal const string UnixStart = "(";
    internal const string UnixSeparator = "\n) </dev/null; echo \"\u0004";
    internal const string UnixStatus = "$?\u0004";
    internal const string UnixEnd = "\"\n";
    internal const string MaxSize = "max_size";
    internal const string ExceptionOnFailure = "exception_on_failure";
    internal const string Get = "get";
    internal const string Put = "put";
    internal const string Concat = "concat";
    internal const string Exit = "EXIT";
    internal const string PortKind = "port";
    internal const string GetData = "get_data";
    internal const string EndOfTransmission = "eot";
    internal const string Part = "part";
    internal const string Match = "match";
    internal const int EndMarker = 4;
    internal const int KilledStatus = 128 + 9;
}
