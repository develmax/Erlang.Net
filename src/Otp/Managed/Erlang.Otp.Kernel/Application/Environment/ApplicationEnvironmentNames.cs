// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/application_controller.erl and application_master.hrl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using API = Erlang.ApplicationApi;
using P = Erlang.ApplicationProtocol;

namespace Erlang;

internal static class ApplicationEnvironmentNames
{
    internal const string Source = "application_controller.erl";
    internal const string StartWorker = "-start/1-fun-0-";
    internal const int StartIndex = 0;
    internal const int InvalidApplicationLine = 1513;
    internal const int TimeoutMilliseconds = 5000;
    internal const string Table = "ac_tab";
    internal const string Register = "register";
    internal const string Flag = "process_flag";
    internal const string Trap = "trap_exit";
    internal const string Put = "put";
    internal const string SpawnLink = "spawn_link";
    internal const string Ancestors = "$ancestors";
    internal const string InitialCall = "$initial_call";
    internal const string Ack = "ack";
    internal const string Control = "control_application";
    internal const string Link = "link";
    internal const string LoadRequest = "ac_load_application_req";
    internal const string LoadReply = "ac_load_application_reply";
    internal const string Unloaded = "ac_application_unloaded";
    internal const string Set = "set";
    internal const string Public = "public";
    internal const string NamedTable = "named_table";
    internal const string ReadConcurrency = "read_concurrency";
    internal const string Match = "match";
    internal const string MatchDelete = "match_delete";
    internal const string Any = "_";
    internal const string First = "$1";
    internal const string Second = "$2";
    internal const string Third = "$3";
    internal const string MakeRef = "make_ref";
    internal const string EnterLoop = "enter_loop";
    internal const string Local = "local";
    internal const string HandleCall = "handle_call";
    internal const string HandleInfo = "handle_info";
    internal const string CodeChange = "code_change";
    internal const string Terminate = "terminate";
    internal const string ShutdownFunction = "shutdown_func";
    internal const string ShutdownTimeout = "shutdown_timeout";
    internal const string Call = "call";
    internal const string Apply = "apply";
    internal const string Send = "send";
    internal const string Unlink = "unlink";
    internal const string Monitor = "monitor";
    internal const string Process = "process";
    internal const string Exit = "exit";
    internal const string Down = "DOWN";
    internal const string Kill = "kill";
    internal const string GenCall = "$gen_call";
    internal const string Terminating = "terminating";
    internal const string NoReply = "noreply";
    internal const string State = "state";
    internal const string Loaded = "loaded";
    internal const string Loading = "loading";
    internal const string Started = "started";
    internal const string Starting = "starting";
    internal const string StartFalse = "start_p_false";
    internal const string GetLoaded = "get_loaded";
    internal const string Appl = "appl";
    internal const string Data = "appl_data";
    internal const string Description = "description";
    internal const string Id = "id";
    internal const string Version = "vsn";
    internal const string Modules = "modules";
    internal const string MaxP = "maxP";
    internal const string MaxT = "maxT";
    internal const string Registered = "registered";
    internal const string Included = "included_applications";
    internal const string Phases = "start_phases";
    internal const string InvalidOptions = "invalid_options";
    internal const string InvalidName = "invalid_name";
    internal const string InvalidSpec = "badstartspec";
    internal const string BadRecord = "badrecord";
    internal const string UnsupportedDescriptor = "unsupported_application_source";
    internal const string UnsupportedConfig = "unsupported_application_configuration";
    internal const string LoadError = "load error";
    internal const string Config = "config";
    internal const string ConfigFd = "configfd";
    internal const string Distributed = "distributed";
    internal const string Persistent = "persistent";
    internal const string Diff = "do_config_diff";
    internal const string Format = "format";
    internal const string Pretty = "~tp";
    internal const string Compact = "~0p";
    internal const string AtomToList = "atom_to_list";
    internal const string InvalidConfig = "configuration must be a list ended by <dot><whitespace>";
    internal const string Duplicate = "duplicate application config: ";
    internal const string InvalidEntry = "invalid application config: ";
    internal const string AppPrefix = "application: ";
    internal const string BadName = "; application name must be an atom";
    internal const string BadParams = "; parameters must be a list";
    internal const string DuplicateParam = "; duplicate parameter: ";
    internal const string InvalidParamName = "; invalid parameter name: ";
    internal const string InvalidParam = "; invalid parameter: ";
    internal const string InvalidDistribution = "application: kernel; erroneous parameter: distributed";

    internal static readonly (string Function, int Arity, int Line)[] Calls =
    [
        (API.Start, 1, 198),
        (P.LoadApplication, 1, 219),
        (P.UnloadApplication, 1, 222),
        (P.IsRunning, 1, 260),
        (API.WhichApplications, 0, 294),
        (API.WhichApplications, 1, 296),
        (API.LoadedApplications, 0, 299),
        (API.Info, 0, 308),
        (Control, 1, 311),
        (P.GetPidEnv, 2, 347),
        (API.GetEnv, 2, 353),
        (API.GetEnv, 3, 360),
        (P.GetPidAllEnv, 1, 363),
        (API.GetAllEnv, 1, 369),
        (P.GetPidKey, 2, 373),
        (API.GetKey, 2, 379),
        (P.GetPidAllKey, 1, 420),
        (API.GetAllKey, 1, 426),
        (API.StartType, 1, 448),
        (P.GetMaster, 1, 461),
        (API.GetApplication, 1, 464),
        (P.GetApplicationModule, 1, 470),
        (API.SetEnv, 2, 489),
        (API.SetEnv, 3, 499),
        (API.SetEnv, 4, 501),
        (API.UnsetEnv, 2, 505),
        (API.UnsetEnv, 3, 507),
        (HandleCall, 3, 665),
        (HandleInfo, 2, 1080),
        (Terminate, 2, 1263),
        (CodeChange, 3, 1307),
        (GetLoaded, 1, 1335),
        (Diff, 2, 1855)
    ];
}
