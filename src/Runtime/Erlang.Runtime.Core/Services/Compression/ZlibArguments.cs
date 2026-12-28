// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
using static Erlang.ZlibFormat;
using static Erlang.ZlibNames;

namespace Erlang;

internal static class ZlibArguments
{
    internal static int Level(Term term) => term switch
    {
        Atom { Name: DefaultLevel } => DefaultCompression,
        Atom { Name: NoCompression } => Store,
        Atom { Name: Fast } => Fastest,
        Atom { Name: Best } => BestCompression,
        Integer number when number.Value >= Store && number.Value <= BestCompression => (int)number.Value,
        _ => throw new ErlangException(InvalidLevel)
    };

    internal static int Window(Term term) => term is Integer width && (width.Value >= RawWindow && width.Value <= -MinimumWindow
        || width.Value >= MinimumWindow && width.Value <= MaximumWindow) ? (int)width.Value : throw new ErlangException(InvalidWindow);

    internal static int Memory(Term term) => term is Integer level && level.Value >= MinimumMemory && level.Value <= MaximumMemory
        ? (int)level.Value : throw new ErlangException(InvalidMemory);

    internal static ZlibStrategy Strategy(Term term) => term switch
    {
        Atom { Name: DefaultStrategy } => ZlibStrategy.Default,
        Atom { Name: Filtered } => ZlibStrategy.Filtered,
        Atom { Name: Huffman } => ZlibStrategy.HuffmanOnly,
        Atom { Name: RunLength } => ZlibStrategy.RunLengthEncoding,
        _ => throw new ErlangException(InvalidStrategy)
    };

    internal static string EndBehavior(Term term) => term is Atom { Name: Cut or Error or Reset } value
        ? value.Name : throw new ErlangException(InvalidEos);

    internal static string Flush(Term term) => term is Atom { Name: NoFlush or SyncFlush or FullFlush or Finish } value
        ? value.Name : throw new ErlangException(InvalidFlush);

    internal static bool NeedException(Term options)
    {
        while (options is Cons pair)
        {
            if (pair.Head is TupleTerm { Items.Count: 2 } tuple && tuple.Items[0] is Atom { Name: ExceptionOnNeedDict })
            {
                return tuple.Items[1] switch
                {
                    Atom { Name: True } => true,
                    Atom { Name: False } => false,
                    _ => throw new ErlangException(Term.Tuple(Term.A(BadOption), tuple.Items[1]))
                };
            }
            options = pair.Tail;
        }
        if (options is not Nil) throw new ErlangException(MalformedOptions);

        return true;
    }

    internal static byte[][] Vectors(Term term)
    {
        if (term is BitString { IsBinary: true } data) return [data.ToArray()];
        var vectors = ErlangIoData.Iovec(term);

        return Cons.Items(vectors).Cast<BitString>().Select(item => item.ToArray()).ToArray();
    }

    internal static byte[] Payload(Term term)
    {
        if (term is BitString { IsBinary: true } data) return data.ToArray();

        return ErlangIoData.Flatten(term, false, false).ToArray();
    }
}
