using System.Runtime.InteropServices;
using System.Text;

namespace Erlang;

internal static class DdllErrorWindows
{
    [DllImport(DdllErrorNames.Library, EntryPoint = DdllErrorNames.FormatMessage, ExactSpelling = true)]
    private static extern uint FormatMessage(
        uint flags,
        nint source,
        uint message,
        uint language,
        [Out] byte[] buffer,
        uint size,
        nint arguments
    );

    internal static Term Format(Term input)
    {
        if (input is Atom atom)
        {
            string? description = DdllErrorDescriptions.Atom(atom.Name);
            if (description is null) throw new ErlangException(ErlangErrorReasons.BadArgument);

            return Ascii(description);
        }
        if (input is not TupleTerm { Items.Count: 2 } tuple
            || tuple.Items[0] is not Atom { Name: DdllErrorNames.OpenError }
            || tuple.Items[1] is not Integer integer
            || integer.Value < DdllErrorParameters.SmallMinimum
            || integer.Value > DdllErrorParameters.SmallMaximum)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        // Native errdesc_to_code narrows signed_val(Small) to its C int out parameter.
        int code = unchecked((int)(long)integer.Value);
        string? text = DdllErrorDescriptions.Code(code);
        if (text is not null) return Ascii(text);
        if (code > DdllErrorParameters.DynamicErrorOffset) return Ascii(DdllErrorNames.Unspecified);

        uint message = unchecked((uint)-(code - DdllErrorParameters.DynamicErrorOffset));

        return Bytes(SystemMessage(message));
    }

    // Both erl_ddll and load_nif use erts_sys_ddll_error on Windows.
    internal static ReadOnlySpan<byte> SystemMessage(uint message)
    {
        byte[] bytes = new byte[DdllErrorParameters.BufferBytes];
        uint length = FormatMessage(
            DdllErrorParameters.FromSystem,
            0,
            message,
            DdllErrorParameters.NeutralDefaultLanguage,
            bytes,
            (uint)bytes.Length,
            0
        );
        if (length == 0)
            return Encoding.ASCII.GetBytes(DdllErrorNames.Unspecified);

        int count = 0;
        while (count < bytes.Length && bytes[count] != 0)
            count++;
        while (count > 0 && bytes[count - 1] is DdllErrorParameters.CarriageReturn or DdllErrorParameters.LineFeed)
            count--;

        return bytes.AsSpan(0, count);
    }

    private static Term Ascii(string value)
    {
        Term result = Nil.Value;
        for (int index = value.Length - 1; index >= 0; index--)
            result = new Cons(Term.I(value[index]), result);

        return result;
    }

    private static Term Bytes(ReadOnlySpan<byte> value)
    {
        Term result = Nil.Value;
        for (int index = value.Length - 1; index >= 0; index--)
            result = new Cons(Term.I(value[index]), result);

        return result;
    }
}
