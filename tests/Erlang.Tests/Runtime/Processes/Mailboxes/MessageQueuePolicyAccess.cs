namespace Erlang.Tests;

internal static class MessageQueuePolicyAccess
{
    internal static string RemoteMode(Term options)
    {
        Type parser = typeof(ProcessRuntime).Assembly.GetType(MessageQueuePolicyNames.OptionsType)!;
        object remote = parser.GetMethod(MessageQueuePolicyNames.ParseRemote, MessageQueuePolicyNames.Members)!.Invoke(null, [options])!;

        return parser.GetProperty(MessageQueuePolicyNames.ModeProperty, MessageQueuePolicyNames.Members)!.GetValue(remote)!.ToString()!;
    }
}
