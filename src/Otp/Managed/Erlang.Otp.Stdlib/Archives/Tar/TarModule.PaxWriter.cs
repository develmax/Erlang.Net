// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_tar.erl and erl_tar.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Globalization;
using System.Text;
using F = Erlang.LocalFileNames;
using N = Erlang.TarNames;
using Z = Erlang.ZlibNames;
using static Erlang.TarLayout;

namespace Erlang;

internal sealed partial class TarModule
{
    private async ValueTask<Term> PaxEntry(Header header, SortedDictionary<string, Term> attributes)
    {
        var filename = await Filename(N.Basename, header.Name);
        var directory = await Filename(N.Dirname, header.Name);
        var full = await Filename(N.Join, Term.List(directory, Term.String(N.PaxDirectory), filename));
        var ascii = Cons.From(Cons.Items(full).Where(code => code.CompareTo(Term.I(128)) < 0));
        var encoded = await Characters(ascii);
        if (encoded.ByteLength > NameLength) encoded = new BitString(encoded.ByteSpan[..(NameLength - 1)]);
        var file = await PaxFile(attributes);
        var extra = new Header
        {
            Name = await Call(UnicodeNativeNames.Module, N.Decode, encoded),
            Type = ExtendedType,
            Size = file.ByteLength,
            Modified = header.Modified,
            Accessed = header.Accessed,
            Created = header.Created
        };
        var data = await BuildHeader(extra);

        return Term.List(data, file, new BitString(new byte[Padding(file.ByteLength)]));
    }

    private async ValueTask<BitString> PaxFile(SortedDictionary<string, Term> attributes)
    {
        using var output = new MemoryStream();
        foreach (var (key, value) in attributes)
        {
            var name = Encoding.ASCII.GetBytes(key);
            var contents = value is Integer
                ? (BitString)await Bif(N.IntegerBinary, value)
                : await Characters(value);
            int basis = name.Length + contents.ByteLength + 3;
            int size = basis;
            byte[] digits;
            while (true)
            {
                digits = Encoding.ASCII.GetBytes(size.ToString(CultureInfo.InvariantCulture));
                if (basis + digits.Length == size) break;
                size = basis + digits.Length;
            }

            if (size > MaxMemory - output.Length) throw new ErlangException(N.SystemLimit);
            output.Write(digits);
            output.WriteByte((byte)' ');
            output.Write(name);
            output.WriteByte((byte)'=');
            output.Write(contents.ByteSpan);
            output.WriteByte((byte)'\n');
        }

        return new BitString(output.GetBuffer().AsSpan(0, (int)output.Length));
    }
}
