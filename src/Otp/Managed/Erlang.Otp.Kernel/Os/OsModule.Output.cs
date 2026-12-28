// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2026. All Rights Reserved.
// C# port of OTP-29.2.1 lib/kernel/src/os.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.OsNames;
using L = Erlang.OsLines;

namespace Erlang;

internal sealed partial class OsModule
{
    private async ValueTask<(Term Output, Term Status)> ReadCommand(
        Term port,
        Term reference,
        BitString end,
        Term limit,
        Term track
    )
    {
        var output = new List<Term>();
        long size = 0;
        while (true)
        {
            var message = await context.ReceiveAsync(value => Select(
                value,
                port,
                reference,
                true
            ));
            if (message is TupleTerm { Items: [_, TupleTerm { Items: [Atom { Name: PortNames.Data }, BitString bytes] }] })
            {
                (Term Last, BitString Remaining)? result;
                using (Site(GetData, 7, L.Eot))
                    result = await LastChunk(
                        bytes,
                        end,
                        size,
                        limit
                    );
                if (result is null)
                {
                    output.Add(bytes);
                    size += bytes.ByteLength;
                    continue;
                }

                try
                {
                    await Bif(PortNames.Close, port);
                }
                catch (ErlangException)
                {
                    // OTP also tolerates a port that exited after its last bytes.
                }
                await Drain(port, reference);
                output.Add(result.Value.Last);
                var rest = result.Value.Remaining;
                // The command's list-comprehension filter only enables tracking for true.
                // At truncation OTP also evaluates a strict 'andalso' on the original option.
                (Term Last, BitString Remaining)? trailer = null;
                using (Site(GetData, 7, L.Status))
                {
                    if (track is Atom { Name: ErlangBooleanAtoms.True })
                        trailer = await LastChunk(
                            rest,
                            end,
                            rest.ByteLength,
                            limit
                        );
                    else if (track is not Atom { Name: ErlangBooleanAtoms.False })
                        throw Error(Term.Tuple(A(ErlangErrorReasons.BadArgument), track));
                }
                using var site = Site(GetData, 7, L.ExitCode);
                var status = trailer is { } pair ? await Bif(ErlangDataBifNames.BinaryToInteger, pair.Last) : Term.I(0);

                return (Cons.From(output), status);
            }

            if (message is TupleTerm { Items: [_, TupleTerm { Items: [Atom { Name: PortNames.ExitStatus }, var code] }] })
            {
                await Drain(port, reference);
                await Flush(port);

                return (Cons.From(output), code);
            }
            await Flush(port);

            return (Cons.From(output), Term.I(KilledStatus));
        }
    }

    private static TupleTerm? Select(
        Term value,
        Term port,
        Term reference,
        bool status
    )
        => value is TupleTerm { Items: [Atom { Name: FileProtocol.Down }, var tag, _, _, _] } down && tag.Equals(reference)
            ? down : value is TupleTerm { Items: [var sender, TupleTerm { Items: [Atom kind, _] }] } data
                && sender.Equals(port) && (kind.Name == PortNames.Data || status && kind.Name == PortNames.ExitStatus)
                    ? data : null;

    private async ValueTask Drain(Term port, Term reference)
    {
        while (await context.ReceiveAsync(value => Select(
            value,
            port,
            reference,
            false
        ))
            is TupleTerm { Items.Count: 2 })
            context.Cancellation.ThrowIfCancellationRequested();
        await Flush(port);
    }

    private async ValueTask Flush(Term port)
        => _ = await context.ReceiveAsync(message =>
            message is TupleTerm { Items: [Atom { Name: Exit }, var sender, _] } && sender.Equals(port) ? message : null,
            TimeSpan.Zero);

    private async ValueTask<(Term Last, BitString Remaining)?> LastChunk(
        BitString bytes,
        BitString end,
        long size,
        Term limit
    )
    {
        if (end.ByteLength != 0)
        {
            using var match = Site(EndOfTransmission, 4, L.Match);
            var found = await Call(
                BinaryModuleNames.Module,
                Match,
                bytes,
                end
            );
            if (found is TupleTerm { Items: [Integer position, _] } && new Integer(size + position.Value).CompareTo(limit) < 0)
            {
                var offset = (long)position.Value + 1;
                var last = await Call(
                    BinaryModuleNames.Module,
                    Part,
                    bytes,
                    Term.I(0),
                    position
                );
                var rest = await Call(
                    BinaryModuleNames.Module,
                    Part,
                    bytes,
                    Term.I(offset),
                    Term.I(bytes.ByteLength - offset)
                );

                return (last, (BitString)rest);
            }
        }
        if (Term.I(size + bytes.ByteLength).CompareTo(limit) < 0)
            return null;

        using var site = Site(EndOfTransmission, 4, L.Limit);
        var length = await Bif(ErtsInternalProtocol.Subtract, limit, Term.I(size));
        var piece = await Call(
            BinaryModuleNames.Module,
            Part,
            bytes,
            Term.Tuple(Term.I(0), length)
        );

        return (piece, new BitString([]));
    }
}
