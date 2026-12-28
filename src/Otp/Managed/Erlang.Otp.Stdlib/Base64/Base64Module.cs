// Managed implementation of OTP 29.2.1 lib/stdlib/src/base64.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt and the retained source.
using static Erlang.Base64Names;

namespace Erlang;

internal static class Base64Module
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            foreach (string name in new[] { Encode, EncodeToString, Decode, DecodeToString, MimeDecode, MimeDecodeToString, FormatError })
                for (int arity = name == FormatError ? 2 : 1; arity <= 2; arity++)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        name,
                        arity,
                        (context, arguments) => Invoke(context, name, arguments)
                    );
        });

    private static ErlangException Clause() => new(ErlangErrorReasons.FunctionClause);

    private static bool Option(MapTerm? options, string key, string value)
        => options is not null && options.TryGet(Term.A(key), out var item) && item is Atom atom && atom.Name == value;

    private static async ValueTask<Term> Invoke(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        if (name == FormatError)
        {
            var fields = new Dictionary<Term, Term>();
            if (args[0] is Atom { Name: MissingPadding })
                fields.Add(Term.A(General), Term.String(Message));

            return new MapTerm(fields);
        }

        var options = args.Count == 1 ? null : args[1] as MapTerm ?? throw Clause();
        bool padding = !Option(options, Padding, Disabled);
        string alphabet = Option(options, Mode, Urlsafe) ? UrlAlphabet : StandardAlphabet;
        bool asList = name is EncodeToString or DecodeToString or MimeDecodeToString;
        bool mime = name is MimeDecode or MimeDecodeToString;
        bool encode = name is Encode or EncodeToString;
        var output = new List<byte>();
        var decoder = new Decoder(
            output,
            alphabet,
            padding,
            mime,
            asList
        );
        int bits = 0;
        int pending = 0;

        void Accept(byte value)
        {
            if (!encode)
            {
                decoder.Accept(value);

                return;
            }

            bits = (bits << 8) | value;
            pending += 8;
            while (pending >= 6)
            {
                pending -= 6;
                output.Add((byte)alphabet[(bits >> pending) & 63]);
            }
            bits &= (1 << pending) - 1;
        }

        if (args[0] is BitString { IsBinary: true } binary)
        {
            foreach (byte value in binary.ToArray())
            {
                await context.ReduceAsync();
                Accept(value);
            }
        }
        else
        {
            Term rest = args[0];
            while (rest is Cons cell)
            {
                await context.ReduceAsync();
                if (cell.Head is not Integer integer)
                    throw new ErlangException(Badarith);
                if (integer.Value < 0 || integer.Value > byte.MaxValue)
                    throw new ErlangException(Badarg);
                Accept((byte)integer.Value);
                rest = cell.Tail;
            }
            if (rest is not Nil)
                throw Clause();
        }

        if (!encode)
            decoder.Finish();
        else if (pending != 0)
        {
            output.Add((byte)alphabet[bits << (6 - pending)]);
            while (padding && output.Count % 4 != 0)
                output.Add((byte)'=');
        }

        return asList ? Cons.From(output.Select(value => (Term)Term.I(value))) : new BitString(output.ToArray());
    }

    private sealed class Decoder(
        List<byte> output,
        string alphabet,
        bool padding,
        bool mime,
        bool asList
    )
    {
        private const int Equal = -2;
        private readonly int[] digits = new int[4];
        private int count;
        private bool ended;

        internal void Accept(byte value)
        {
            if (value is 9 or 10 or 13 or 32)
                return;
            int digit = value == '=' ? Equal : alphabet.IndexOf((char)value);
            if (mime)
            {
                // MIME treats padding followed by further valid data as noise.
                if (digit < 0)
                {
                    if (digit == Equal && count >= 2)
                        ended = true;

                    return;
                }
                ended = false;
            }
            else if (ended)
            {
                Term reason = digit >= 0 ? Term.I(digit) : Term.A(digit == Equal ? PaddingMarker : Invalid);
                throw new ErlangException(Term.Tuple(Term.A(CaseClause), reason));
            }

            digits[count++] = digit;
            if (count != 4)
                return;
            ended = digit == Equal;
            Emit(ended ? digits[2] == Equal ? 2 : 3 : 4);
            count = 0;
        }

        internal void Finish()
        {
            if (count == 0)
                return;
            if (count == 1)
                throw Clause();
            if (padding && !ended)
                throw new ErlangException(MissingPadding);
            Emit(count == 3 && digits[2] == Equal ? 2 : count);
        }

        private void Emit(int length)
        {
            // The string path uses arithmetic for complete groups. Partial groups
            // share OTP's bit syntax and shift the final digit before packing.
            if (length < 4 && digits[length - 1] < 0)
                throw new ErlangException(Badarith);
            for (int i = 0; i < length; i++)
                if (digits[i] < 0)
                    throw new ErlangException(length == 4 && asList ? Badarith : Badarg);
            output.Add((byte)((digits[0] << 2) | (digits[1] >> 4)));
            if (length >= 3)
                output.Add((byte)(((digits[1] & 15) << 4) | (digits[2] >> 2)));
            if (length == 4)
                output.Add((byte)(((digits[2] & 3) << 6) | digits[3]));
        }
    }
}
