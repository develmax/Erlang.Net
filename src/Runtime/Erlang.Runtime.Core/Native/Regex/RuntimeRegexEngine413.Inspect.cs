using System.Runtime.InteropServices;

namespace Erlang;

public sealed partial class RuntimeRegexEngine411
{
    internal ProcessRuntime Owner413 => runtime;

    private uint PatternInfo413(ReCode code, uint item)
    {
        using var value = new ReBuffer(new byte[sizeof(uint)]);
        if (api.Info(code.Pointer, item, value.Pointer) != 0)
            throw new InvalidOperationException(ReExtendedNames.NativeMetadataFailure);

        return unchecked((uint)Marshal.ReadInt32(value.Pointer));
    }

    private Term Inspect413(ProcessContext context, Term expression, Term item)
    {
        Enter(context);
        ReCode? code = null;
        try
        {
            code = Authenticate(context, expression, canonicalMetadata: false);
            if (!item.Equals(Term.A(ReExtendedNames.NameList)))
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            uint options = PatternInfo413(code, ReExtendedNames.AllOptions);
            uint count = PatternInfo413(code, ReExtendedNames.NameCount);
            var result = new List<Term>();
            if (count != 0)
            {
                int size = checked((int)PatternInfo413(code, ReExtendedNames.NameEntrySize));
                using var pointer = new ReBuffer(new byte[IntPtr.Size]);
                if (size <= ReExtendedNames.NameNumberBytes || api.Info(code.Pointer, ReExtendedNames.NameTable, pointer.Pointer) != 0)
                    throw new InvalidOperationException(ReExtendedNames.NativeMetadataFailure);
                IntPtr table = Marshal.ReadIntPtr(pointer.Pointer);
                if (table == IntPtr.Zero)
                    throw new InvalidOperationException(ReExtendedNames.NativeMetadataFailure);
                byte[]? previous = null;
                for (int index = 0; index < count; index++)
                {
                    Check(context);
                    var entry = new byte[size - ReExtendedNames.NameNumberBytes];
                    Marshal.Copy(
                        IntPtr.Add(table, checked(index * size + ReExtendedNames.NameNumberBytes)),
                        entry,
                        0,
                        entry.Length
                    );
                    int end = Array.IndexOf(entry, (byte)0);
                    if (end < 0)
                        throw new InvalidOperationException(ReExtendedNames.NativeMetadataFailure);
                    var name = entry.AsSpan(0, end).ToArray();
                    if (previous is null || (options & ReExtendedNames.DuplicateNames) == 0 || !name.AsSpan().SequenceEqual(previous))
                        result.Add(new BitString(name));
                    previous = name;
                }
            }

            return Term.Tuple(Term.A(ReExtendedNames.NameList), Term.List(result.ToArray()));
        }
        finally
        {
            if (code is not null) EndRead(code);
            Exit(context);
        }
    }

    private async ValueTask<Term> InternalRun413Async(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        Enter(context);
        try
        {
            bool first = arguments[3] switch
            {
                Atom { Name: ErlangBooleanAtoms.True } => true,
                Atom { Name: ErlangBooleanAtoms.False } => false,
                _ => throw new ErlangException(ErlangErrorReasons.BadArgument)
            };

            return await RunCore413Async(
                context,
                arguments[0],
                arguments[1],
                arguments[2],
                first,
                ownAdmission: false
            ).ConfigureAwait(false);
        }
        finally
        {
            Exit(context);
        }
    }
}
