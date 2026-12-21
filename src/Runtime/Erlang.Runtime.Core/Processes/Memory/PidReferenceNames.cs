namespace Erlang;

internal static class PidReferenceNames
{
    internal const int HeaderWords = 1;
    internal static int DataWords => IntPtr.Size == sizeof(uint) ? 4 : 3;
    internal static int AllocationWords => HeaderWords + DataWords;
    internal static nuint Header => ((nuint)DataWords << OrdinaryReferenceNames.HeaderArityShift) | OrdinaryReferenceNames.ReferenceSubtag;
    internal const string Provenance = "Owned PID reference requires this VM's genuine local alias identity.";
}
