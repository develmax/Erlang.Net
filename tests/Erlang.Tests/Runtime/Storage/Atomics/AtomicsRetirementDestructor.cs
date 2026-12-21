using System.Runtime.InteropServices;

namespace Erlang.Tests;

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate int AtomicsRetirementDestructor(nint binary);
