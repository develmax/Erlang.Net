namespace Erlang.Tests;

internal static class ProcLibHibernateNames
{
    internal const string Test = "runtime/proc-lib-hibernate-owned-guest-under-managed-root";
    internal const string Failure = "A sleeping guest lost its hibernation arguments.";
    internal const string Guest = "proc_lib_guest_sleep";
    internal const string GuestFile = "proc_lib_guest_sleep.erl";
    internal const string MakeFun = "make_fun";
    internal const string MakeRef = "make_ref";
    internal const string SpawnMonitor = "spawn_monitor";
    internal const string Status = "status";
    internal const string Current = "current_function";
    internal const string Sleep = "sleep";
    internal const string Hold = "hold";
    internal const string Resume = "resume";
    internal const string Resumed = "resumed";
    internal const string Original = """
        -module(proc_lib_guest_sleep).
        -export([sleep/0,resume/1]).

        sleep() ->
            receive {hold,Value} ->
                proc_lib:hibernate(proc_lib_guest_sleep,resume,[Value])
            end.

        resume(Value) ->
            receive {resume,Parent} ->
                Parent ! {resumed,self(),Value}
            end.
        """;
}
