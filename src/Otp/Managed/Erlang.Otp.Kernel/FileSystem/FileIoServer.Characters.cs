// SPDX-License-Identifier: Apache-2.0
// OTP-29.2.1 file_io_server.erl character requests and byte-counted buffering.
using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using static Erlang.FileIoNames;

namespace Erlang;

internal sealed partial class FileIoServer
{
    private async ValueTask<Term> CharacterRequest(Term request)
    {
        if (request is not TupleTerm { Items: [Atom { Name: Requests }, Cons or Nil] })
            return await Character(request);
        var stack = new Stack<Term>();
        stack.Push(request);
        Term result = Ok;
        while (stack.TryPop(out var next))
        {
            if (next is TupleTerm { Items: [Atom { Name: Requests }, Cons or Nil] } batch)
            {
                foreach (var item in Cons.Items(batch.Items[1]).Reverse()) stack.Push(item);
                result = Ok;
                continue;
            }
            result = await Character(next);
            if (stop != null || result is TupleTerm { Items: [Atom { Name: FileProtocol.Error }, _] }) break;
        }

        return result;
    }

    private async ValueTask<Term> Character(Term request)
    {
        // The original untagged I/O protocol implies Latin-1.
        if (request is TupleTerm
            {
                Items: [Atom { Name: FileProtocol.PutChars }, _]
            or [Atom { Name: FileProtocol.PutChars }, _, _, _]
            or [Atom { Name: FileProtocol.GetLine }, _]
            or [Atom { Name: FileProtocol.GetChars }, _, _]
            } old)
            request = Term.Tuple([old.Items[0], Term.A(FileProtocol.Latin1), .. old.Items.Skip(1)]);
        if (request is TupleTerm { Items: [Atom { Name: FileProtocol.PutChars } put, var enc, var mod, var func, var args] })
        {
            if (mod is not Atom module || func is not Atom function || args is not Cons and not Nil)
                return Failed(func);
            Term data;
            try
            {
                data = await context.Runtime.Modules.Call(
                    context,
                    module.Name,
                    function.Name,
                    Cons.Items(args).ToArray()
                );
            }
            catch (ErlangException error) when (error.ExceptionClass == ErlangExceptionClasses.Throw)
            {
                data = error.Reason;
            }
            catch (ErlangException)
            {
                return Failed(func);
            }
            if (data is not (Cons or Nil or BitString { IsBinary: true })) return Failed(func);
            request = Term.Tuple(put, enc, data);
        }
        switch (request)
        {
            case TupleTerm { Items: [Atom { Name: FileProtocol.GetChars }, var output, _, var count] }:
                return await Get(count, output);
            case TupleTerm { Items: [Atom { Name: FileProtocol.GetLine }, var output, _] }:
                return await Get(null, output);
            case TupleTerm { Items: [Atom { Name: FileProtocol.PutChars }, var input, var chars] }:
                if (pending.Length > 0)
                {
                    var positioned = await Position(Term.A(FileProtocol.Cur));
                    if (positioned is TupleTerm { Items: [Atom { Name: FileProtocol.Error }, _] }) return StopOnError(positioned);
                }

                return await Put(chars, input);
            case Atom { Name: Options }:
                return Term.List(
                    Term.Tuple(Term.A(FileProtocol.Binary), Term.A(binary ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False)),
                    Term.Tuple(Term.A(FileIoNames.Encoding), encoding)
                );
            case TupleTerm { Items: [Atom { Name: SetOptions }, Cons or Nil] } options:
                return Set(options.Items[1]);
            default:
                return Failed(Term.Tuple(Term.A(Unknown), request));
        }
    }

    private Term Set(Term options)
    {
        Term? next = null;
        bool? mode = null;
        foreach (var value in Cons.Items(options))
        {
            switch (value)
            {
                case Atom { Name: FileProtocol.Latin1 or Unicode }:
                    next ??= value;
                    break;
                case TupleTerm { Items: [Atom { Name: FileIoNames.Encoding }, var target] }:
                    next ??= target;
                    break;
                case Atom { Name: FileProtocol.Binary or List } item:
                    mode ??= item.Name == FileProtocol.Binary;
                    break;
                case TupleTerm { Items: [Atom { Name: FileProtocol.Binary or List } item, Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } enabled] }:
                    mode ??= (item.Name == FileProtocol.Binary) == (enabled.Name == ErlangBooleanAtoms.True);
                    break;
                default:
                    return Failure(FileProtocol.Enotsup);
            }
        }
        if (next != null)
        {
            var valid = ValidEncoding(next);
            if (valid == null) return Failure(ErlangErrorReasons.BadArgument);
            encoding = valid;
        }
        binary = mode ?? binary;

        return Ok;
    }

    private ValueTask<Term> ConvertBytes(Term value, Term from, Term to)
        => context.Runtime.Modules.Call(
            context,
            Unicode,
            ConvertBinary,
            value,
            from,
            to
        );

    private Term TranslationError(Term from, Term to, bool write)
    {
        Term reason = Term.Tuple(Term.A(NoTranslation), from, to);
        stop = write ? Term.A(NoTranslation) : reason;

        return Failed(reason);
    }

    private async ValueTask<Term> Put(Term data, Term input)
    {
        pending = default;
        if (input is not Atom { Name: FileProtocol.Latin1 } || encoding is not Atom { Name: FileProtocol.Latin1 })
        {
            data = await ConvertBytes(data, input, encoding);
            if (data is not BitString) return TranslationError(input, encoding, true);
        }

        return StopOnError(await Call(FileFunctionNames.Write, data));
    }

    private async ValueTask<Term> Cast(byte[] bytes, Term output)
    {
        Term data = BitString.FromOwnedBytes(bytes);
        if (encoding is Atom { Name: FileProtocol.Latin1 } && (!binary || output is Atom { Name: FileProtocol.Latin1 }))
            return binary ? data : ErlangIoData.ToList(data, false);
        var converted = await ConvertBytes(data, encoding, output);
        if (converted is not BitString) return TranslationError(encoding, output, false);
        if (binary) return converted;

        return await context.Runtime.Modules.Call(
            context,
            Unicode,
            ConvertList,
            converted,
            output
        );
    }

    // Return the number of source bytes in the next complete scalar. Keep
    // partial units for the following block and retain the byte cursor.
    private static int Next(ReadOnlySpan<byte> data, Term encoding, out int scalar)
    {
        scalar = -1;
        if (encoding is Atom { Name: FileProtocol.Latin1 })
        {
            scalar = data[0];

            return 1;
        }
        if (encoding is Atom)
        {
            var status = Rune.DecodeFromUtf8(data, out var rune, out int length);
            if (status != OperationStatus.Done) return status == OperationStatus.NeedMoreData ? 0 : -1;
            scalar = rune.Value;

            return length;
        }
        var kind = (TupleTerm)encoding;
        bool little = kind.Items[1] is Atom { Name: Little };
        if (kind.Items[0] is Atom { Name: Utf32 })
        {
            if (data.Length < sizeof(int)) return 0;
            scalar = little ? BinaryPrimitives.ReadInt32LittleEndian(data) : BinaryPrimitives.ReadInt32BigEndian(data);

            return Rune.IsValid(scalar) ? sizeof(int) : -1;
        }
        if (data.Length < sizeof(char)) return 0;
        char first = (char)(little ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data));
        if (!char.IsSurrogate(first))
        {
            scalar = first;

            return sizeof(char);
        }
        if (!char.IsHighSurrogate(first)) return -1;
        if (data.Length < 2 * sizeof(char)) return 0;
        char second = (char)(little ? BinaryPrimitives.ReadUInt16LittleEndian(data[sizeof(char)..])
            : BinaryPrimitives.ReadUInt16BigEndian(data[sizeof(char)..]));
        if (!char.IsLowSurrogate(second)) return -1;
        scalar = char.ConvertToUtf32(first, second);

        return 2 * sizeof(char);
    }

    private async ValueTask<Term> Get(Term? count, Term output)
    {
        bool line = count == null;
        if (count != null && (count is not Integer size || size.Value < 0))
            return Failure(FileProtocol.GetChars);
        if (count is Integer number && number.Value > int.MaxValue / BitStringLayout.BitsPerByte)
            return StopOnError(Failure(PrimFileWindowsNames.NoMemory));
        int remaining = line ? int.MaxValue : (int)((Integer)count!).Value;
        if (remaining == 0) return await Cast([], output);
        using var bytes = new MemoryStream();
        int previousCr = 0, processed = 0;
        while (true)
        {
            int index = 0;
            while (index < pending.Length)
            {
                int length = Next(pending.Span[index..], encoding, out int scalar);
                if (length == 0) break;
                if (length < 0)
                    return line ? TranslationError(encoding, output, false) : StopOnError(Failure(InvalidUnicode));
                if (line && scalar == '\n' && previousCr != 0)
                    bytes.SetLength(bytes.Length - previousCr);
                bytes.Write(pending.Span.Slice(index, length));
                if (++processed % CharacterSlice == 0) await context.BumpReductionsAsync(CharacterSlice);
                index += length;
                previousCr = scalar == '\r' ? length : 0;
                if (line ? scalar == '\n' : --remaining == 0)
                {
                    pending = pending[index..];

                    return await Cast(bytes.ToArray(), output);
                }
            }
            pending = pending[index..];
            int block = line ? binary ? BinaryBlock : ListBlock : Math.Max(BinaryBlock,
                encoding is Atom { Name: FileProtocol.Latin1 } ? remaining : remaining * sizeof(int));
            var result = await Call(FileFunctionNames.Read, Term.I(block));
            if (result is TupleTerm { Items: [Atom { Name: FileProtocol.Ok }, BitString payload] })
            {
                byte[] chunk = payload.ToArray();
                if (pending.Length != 0) chunk = [.. pending.Span, .. chunk];
                pending = chunk;
                continue;
            }
            if (result is not Atom { Name: FileProtocol.Eof }) return StopOnError(result);
            if (pending.Length > 0) return TranslationError(encoding, output, false);

            return bytes.Length == 0 ? result : await Cast(bytes.ToArray(), output);
        }
    }
}
