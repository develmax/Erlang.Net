using System.Reflection;
using Erlang;

var type = typeof(ProcessRuntime).Assembly.GetType("Erlang.PrimFilePosixOperations", true)!;
var read = type.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)!;
foreach (long offset in new long[] { 0, 1, 8 })
{
    // This branch returns before any OS call. No file handle is used.
    var result = (Term)read.Invoke(null, new object[] { -1, 0, true, offset })!;
    Console.WriteLine($"{offset} => {result}");
    if (!result.Equals(Term.Tuple(Term.A("ok"), new BitString(Array.Empty<byte>()))))
        throw new InvalidOperationException("Original fast path not reached");
}
