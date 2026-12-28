// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/kernel.erl.
// Copyright Ericsson AB 1996-2025. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class KernelSafeNames
{
    internal const string Source = "kernel.erl";
    internal const int InitLine = 91;
    internal const string Init = "init";
    internal const string Safe = "safe";
    internal const string OnLoad = "on_load";
    internal const string Unsupported = "unsupported_kernel_init";
    internal const string Strategy = "strategy";
    internal const string OneForOne = "one_for_one";
    internal const string Intensity = "intensity";
    internal const string Period = "period";
    internal const int MaxRestarts = 4;
    internal const int WindowSeconds = 3600;
    internal const string StartBoot = "start_boot_server";
    internal const string BootSlaves = "boot_server_slaves";
    internal const string Boot = "boot_server";
    internal const string BootModule = "erl_boot_server";
    internal const string StartDisk = "start_disk_log";
    internal const string StartPg = "start_pg";
    internal const string Pg = "pg";
    internal const string Id = "id";
    internal const string StartLink = "start_link";
    internal const string Permanent = "permanent";
    internal const string Restart = "restart";
    internal const string Worker = "worker";
    internal const string Supervisor = "supervisor";
    internal const string Modules = "modules";
    internal const int ShutdownMilliseconds = 1000;
    internal const int RegistryShutdownMilliseconds = 2000;
}
