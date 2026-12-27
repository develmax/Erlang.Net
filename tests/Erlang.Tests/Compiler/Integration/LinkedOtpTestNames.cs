namespace Erlang.Tests;

internal static class LinkedOtpTestNames
{
    internal const string Required = "runtime/linked-otp/supervisor-and-init-closure";
    internal const string StartAndStop = "runtime/linked-otp/registered-and-anonymous-supervisors";
    internal const string Locations = "runtime/linked-otp/relative-diameter-paths";
    internal const string Specifications = "runtime/linked-otp/tls-child-specifications";
    internal const string Failure = "Generated supervisor integration failed.";
    internal const string Supervisor = "supervisor";
    internal const string Start = "start_link";
    internal const string Stop = "stop";
    internal const string Init = "init";
    internal const string Children = "which_children";
    internal const string CheckChildren = "check_childspecs";
    internal const string Ok = "ok";
    internal const string Error = "error";
    internal const string AlreadyStarted = "already_started";
    internal const string Invalid = "invalid";
    internal const int Count = 25;
    internal const int Exports = 69;
    internal const int Dependencies = 27;
    internal static readonly (string Module, int Line, string File)[] Frames =
    [
        (DirectOtpModuleNames.Name_diameter_config_sup, 53, "base/diameter_config_sup.erl"),
        (DirectOtpModuleNames.Name_diameter_peer_fsm_sup, 58, "base/diameter_peer_fsm_sup.erl"),
        (DirectOtpModuleNames.Name_diameter_service_sup, 59, "base/diameter_service_sup.erl"),
        (DirectOtpModuleNames.Name_diameter_transport_sup, 69, "transport/diameter_transport_sup.erl"),
        (DirectOtpModuleNames.Name_diameter_watchdog_sup, 55, "base/diameter_watchdog_sup.erl")
    ];
}
