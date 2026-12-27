// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 erts/preloaded/src/prim_buffer.erl, Ericsson AB 2017-2025.
using static Erlang.LocalFileNames;

namespace Erlang;

internal static class ManagedPrimBuffer
{
    internal static void Register(ModuleRegistry registry)
    {
        registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (name, arity) in PrimBufferBuiltinNames.Signatures)
            {
                if (name is PrimBufferBuiltinNames.Read or PrimBufferBuiltinNames.Peek) continue;
                target.RegisterReviewedManagedLibrary789(
                    LocalFileNames.Buffer,
                    name,
                    arity,
                    (context, args) => ValueTask.FromResult(PrimBufferOperations.Invoke(context, name, args))
                );
            }
            target.RegisterReviewedManagedLibrary789(
                LocalFileNames.Buffer,
                Wipe,
                1,
                (context, args) => ValueTask.FromResult(PrimBufferOperations.Invoke(context, PrimBufferBuiltinNames.Skip,
                    [args[0], PrimBufferOperations.Invoke(context, PrimBufferBuiltinNames.Size, args)]))
            );
            target.RegisterReviewedManagedLibrary789(
                LocalFileNames.Buffer,
                Read,
                2,
                (context, args) => ValueTask.FromResult(ReadBytes(
                    context,
                    args[0],
                    args[1],
                    false
                ))
            );
            target.RegisterReviewedManagedLibrary789(
                LocalFileNames.Buffer,
                ReadVector,
                2,
                (context, args) => ValueTask.FromResult(ReadBytes(
                    context,
                    args[0],
                    args[1],
                    true
                ))
            );
        }));
    }

    private static Term ReadBytes(
        ProcessContext context,
        Term reference,
        Term count,
        bool vector
    )
    {
        if (count is not Integer size || size.Value < 0 || size.Value > long.MaxValue)
            throw new ErlangException(Bad);
        long left = (long)size.Value;
        var segments = new List<Term>();
        while (true)
        {
            if (left <= HeapBinary)
            {
                segments.Add(PrimBufferOperations.Invoke(context, PrimBufferBuiltinNames.Read, [reference, Term.I(left)]));
                break;
            }
            var head = (BitString)PrimBufferOperations.Invoke(context, PrimBufferBuiltinNames.Peek, [reference]);
            int bytes = head.BitLength / BitStringLayout.BitsPerByte;
            if (bytes - left > CopyLimit && left <= CopyLimit)
            {
                segments.Add(PrimBufferOperations.Invoke(context, PrimBufferBuiltinNames.Read, [reference, Term.I(left)]));
                break;
            }
            int consumed = (int)Math.Min(bytes, left);
            PrimBufferOperations.Invoke(context, PrimBufferBuiltinNames.Skip, [reference, Term.I(consumed)]);
            segments.Add(consumed == bytes ? head : head.SliceBits(0, consumed * BitStringLayout.BitsPerByte));
            left -= consumed;
            if (left == 0) break;
        }
        if (!vector && segments.Count == 1) return segments[0];
        var result = Cons.From(segments);

        return vector ? result : ErlangIoData.Flatten(result, false, true);
    }
}
