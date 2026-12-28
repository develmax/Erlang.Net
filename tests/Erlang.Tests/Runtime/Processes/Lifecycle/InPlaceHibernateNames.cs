namespace Erlang.Tests;

internal static class InPlaceHibernateNames
{
    internal const string Test = "runtime/hibernate-in-place-managed-stack-dictionary-gc-wake-and-kill";
    internal const string QueuedTest = "runtime/hibernate-in-place-admitted-message-preserves-arena";
    internal const string Failure = "Invalid in-place hibernation state.";
    internal const string Worker = "hibernate_no_entry";
    internal const string EnterManaged = "EnterManagedFrame";
    internal const string Instruction = "WaitingForHibernateInstruction";
    internal const string Waiting = "WaitingForMessage";
    internal const string Ok = "ok";
    internal const string Get = "get";
}
