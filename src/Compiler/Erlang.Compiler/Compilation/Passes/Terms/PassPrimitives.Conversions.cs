using System.Text;

namespace Erlang.Compiler.Passes;

internal static partial class PassPrimitives
{
    private const int BitsPerByte = 8;
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

    private static object ParseNumber(string function, object[] arguments)
    {
        var input = ToTerm(arguments[0]);
        IEnumerable<int> characters = function is "binary_to_float" or "binary_to_integer"
            ? ErlangIoData.Binary(input).Select(value => (int)value)
            : ErlangIntegerText.ListCharacters(input);
        if (function is "list_to_float" or "binary_to_float")
        {
            return ToValue(ErlangFloatText.Parse(characters));
        }

        int radix = ErlangIntegerText.Base(arguments.Select(ToTerm).ToArray());

        return ToValue(ErlangIntegerText.Parse(characters, radix));
    }

    private static object FormatNumber(string function, object[] arguments)
    {
        Term[] terms = arguments.Select(ToTerm).ToArray();
        string formatted = function is "float_to_list" or "float_to_binary"
            ? ErlangFloatOutput.Format(terms)
            : ErlangIntegerText.Format(terms[0], ErlangIntegerText.Base(terms));

        return function is "float_to_binary" or "integer_to_binary"
            ? new BitString(Encoding.ASCII.GetBytes(formatted))
            : Text(formatted);
    }

    private static object EncodeAtom(object value, object encoding)
    {
        if (value is not string atom || (encoding != Empty && encoding is not ("utf8" or "unicode" or "latin1")))
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }

        if (encoding is "latin1" && atom.Any(ch => ch > byte.MaxValue))
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }

        return new BitString((encoding is "latin1" ? Encoding.Latin1 : StrictUtf8).GetBytes(atom));
    }

    private static string AtomName(string name, bool existing)
    {
        if (existing && !PassExports.ContainsAtom(name) && !AtomNameRegistry.Exists(name))
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }

        return Term.A(name).Name;
    }

    private static object DecodeAtom(object value, object encoding, bool existing)
    {
        if (value is not BitString { IsBinary: true } binary || (encoding != Empty && encoding is not ("utf8" or "unicode" or "latin1")))
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }

        try
        {
            string name = (encoding is "latin1" ? Encoding.Latin1 : StrictUtf8).GetString(binary.ToArray());

            return AtomName(name, existing);
        }
        catch (DecoderFallbackException)
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }
    }

    // The compiler and emulator must agree on argument conversion order,
    // domain errors, and platform math (including the Windows log2 fallback).
    private static object FoldMath(string function, object[] arguments)
    {
        if (function == MathNativeNames.Pi && arguments.Length == 0)
        {
            return Math.PI;
        }

        if (!MathNative.TryCapture(
            MathNativeNames.Module,
            function,
            arguments.Length,
            out _
        ))
        {
            throw new MissingPrimitiveException(MathNativeNames.Module, function, arguments.Length);
        }

        var first = ToTerm(arguments[0]);
        var result = arguments.Length == 1
            ? MathNative.Unary(function, first)
            : MathNative.Binary(function, first, ToTerm(arguments[1]));

        return ToValue(result);
    }
}
