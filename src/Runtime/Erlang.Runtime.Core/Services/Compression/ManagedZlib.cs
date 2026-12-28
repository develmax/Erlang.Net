// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
using static Erlang.ZlibFormat;
using static Erlang.ZlibNames;

namespace Erlang;

internal static class ManagedZlib
{
    internal static void Register(ModuleRegistry registry)
    {
        registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (name, arity) in Signatures)
            {
                target.RegisterReviewedManagedLibrary789(
                    Module,
                    name,
                    arity,
                    (context, args) => ValueTask.FromResult(Invoke(context, name, args))
                );
            }
        }));
    }

    private static Term Invoke(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        context.Cancellation.ThrowIfCancellationRequested();
        context.Runtime.ThrowIfHalted();
        var resources = context.Runtime.ReferenceResources;
        if (name == Open) return resources.CreateZlib(new ZlibResource(context.Self.Id));
        if (name is Compress or Uncompress or Zip or Unzip or Gzip or Gunzip)
            return Single(name, ZlibArguments.Payload(args[0]), context.Cancellation);

        // zlib.erl converts option atoms before the stream primitive validates
        // the handle. deflate/3 instead checks its saved output before input.
        int level = DefaultCompression;
        int bits = DefaultWindow;
        int memory = DefaultMemory;
        var strategy = ZlibStrategy.Default;
        string behavior = Cut;
        byte[]? data = null;
        byte[][]? vectors = null;
        switch (name)
        {
            case DeflateInit:
                if (args.Count > 1) level = ZlibArguments.Level(args[1]);
                if (args.Count > 2)
                {
                    if (args[2] is not Atom { Name: Method }) throw new ErlangException(InvalidMethod);
                    bits = ZlibArguments.Window(args[3]);
                    memory = ZlibArguments.Memory(args[4]);
                    strategy = ZlibArguments.Strategy(args[5]);
                }
                break;
            case InflateInit:
                if (args.Count > 1) bits = ZlibArguments.Window(args[1]);
                if (args.Count > 2) behavior = ZlibArguments.EndBehavior(args[2]);
                break;
            case DeflateParams:
                level = ZlibArguments.Level(args[1]);
                strategy = ZlibArguments.Strategy(args[2]);
                break;
            case Inflate or SafeInflate:
                vectors = ZlibArguments.Vectors(args[1]);
                break;
            case InflateSetDictionary or DeflateSetDictionary:
                data = ZlibArguments.Payload(args[1]);
                break;
            case Transfer:
                if (args[1] is not Pid pid || pid.Node != context.Runtime.Node || pid.Creation != context.Self.Creation)
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
                break;
        }
        if (args[0] is not ReferenceTerm reference) throw new ErlangException(ErlangErrorReasons.BadArgument);
        using var lease = resources.AcquireZlib(reference);
        if (lease == null) throw new ErlangException(ErlangErrorReasons.BadArgument);
        var stream = lease.Value;
        lock (stream.Gate)
        {
            stream.RequireOwner(context.Self);
            switch (name)
            {
                case Close:
                    stream.CloseStream();
                    break;
                case Transfer:
                    stream.Transfer((Pid)args[1]);
                    break;
                case DeflateInit:
                    stream.BeginCompression(
                        level,
                        bits,
                        memory,
                        strategy
                    );
                    break;
                case DeflateReset:
                    stream.ResetCompression();
                    break;
                case DeflateSetDictionary:
                    return Term.I(stream.Deflater.SetDictionary(data!));
                case DeflateParams:
                    stream.ChangeParameters(level, strategy, context.Cancellation);
                    break;
                case Deflate:
                    var previous = stream.RestoreProgress();
                    foreach (var vector in ZlibArguments.Vectors(args[1])) stream.Enqueue(vector);
                    string flush = args.Count == 2 ? NoFlush : ZlibArguments.Flush(args[2]);

                    return stream.Encode(flush, context.Cancellation, previous).List();
                case DeflateEnd:
                    stream.EndCompression();
                    break;
                case InflateInit:
                    stream.BeginInflation(bits, behavior);
                    break;
                case InflateReset:
                    stream.ResetInflation();
                    break;
                case InflateSetDictionary:
                    stream.Inflater.SetDictionary(data!);
                    break;
                case InflateGetDictionary:
                    return BitString.FromOwnedBytes(stream.Inflater.Dictionary);
                case Inflate:
                    foreach (var vector in vectors!) stream.Enqueue(vector);
                    var result = stream.Decode(context.Cancellation, out uint? required);
                    bool raise = args.Count == 2 || ZlibArguments.NeedException(args[2]);
                    if (required != null)
                    {
                        if (raise) throw DictionaryError(required.Value);

                        return Term.Tuple(Term.A(NeedDictionary), Term.I(required.Value), result.List());
                    }

                    return result.List();
                case SafeInflate:
                    foreach (var vector in vectors!) stream.Enqueue(vector);
                    var chunk = stream.Inflater.Decode();
                    var output = chunk.Bytes.Length == 0 ? Nil.Value : Term.List(BitString.FromOwnedBytes(chunk.Bytes));

                    return chunk.Dictionary.HasValue
                        ? Term.Tuple(Term.A(NeedDictionary), Term.I(chunk.Dictionary.Value), output)
                        : Term.Tuple(Term.A(chunk.More ? Continue : Finished), output);
                case InflateEnd:
                    stream.EndInflation();
                    break;
                default:
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
            }
        }

        return Term.A(Ok);
    }

    private static ErlangException DictionaryError(uint checksum)
        => new(Term.Tuple(Term.A(NeedDictionary), Term.I(checksum)));

    private static BitString Single(string name, byte[] payload, CancellationToken cancellation)
    {
        if (name == Uncompress && payload.Length < MinimumZlibBytes) throw new ErlangException(DataError);
        int bits = name switch
        {
            Gzip or Gunzip => GzipWindow,
            Zip or Unzip => RawWindow,
            _ => DefaultWindow
        };
        using var stream = new ZlibResource(0);
        ZlibOutput output;
        if (name is Compress or Gzip or Zip)
        {
            stream.BeginCompression(
                DefaultCompression,
                bits,
                DefaultMemory,
                ZlibStrategy.Default
            );
            stream.Enqueue(payload);
            output = stream.Encode(Finish, cancellation);
            stream.EndCompression();
        }
        else
        {
            stream.BeginInflation(bits, name == Gunzip ? Reset : Cut);
            stream.Enqueue(payload);
            output = stream.Decode(cancellation, out uint? dictionary);
            if (dictionary.HasValue) throw DictionaryError(dictionary.Value);
            stream.EndInflation();
        }

        return BitString.FromOwnedBytes(output.Flatten());
    }
}
