using Microsoft.Win32.SafeHandles;

namespace Erlang;

internal sealed class ErlDriverThreadWait : WaitHandle
{
    internal ErlDriverThreadWait(SafeWaitHandle handle) => SafeWaitHandle = handle;
}
