// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.LocalLoaderNames;
using F = Erlang.LocalFileNames;
using static Erlang.LocalLoaderLayout;

namespace Erlang;

internal sealed partial class ManagedLocalLoader
{
    private async ValueTask<(Term Response, Term State)> ChangePrimary(
        Term state,
        Term file,
        Term bytes,
        Term metadata,
        Term parser
    )
    {
        bool reset = file is Atom { Name: N.Undefined };
        var path = reset ? Undefined : await RealPath(await Absolute(file));
        var old = Primary(state);
        if (old is Atom { Name: N.Undefined })
        {
            if (reset) return (Failure(N.Missing), state);
        }
        else
        {
            bool found = context.Dictionary.TryGetValue(old, out var previous);
            context.Dictionary.Remove(old);
            if (!found || previous is not TupleTerm { Items: [Atom { Name: N.Primary }, var archive, _, _] })
                throw Bad(previous ?? Undefined);
            var closed = await Zip(F.Close, archive);
            if (!closed.Equals(Ok)) throw Bad(closed);
            state = StateWith(state, Undefined);
            if (reset) return (Success(Nil.Value), state);
            path = await RealPath(await Absolute(path));
        }

        var result = await LoadPrimary(path, bytes, metadata);
        if (result is not TupleTerm { Items: [Atom { Name: F.Ok }, var zip, var info, var paths] })
            return (result, state);
        context.Dictionary[path] = Term.Tuple(
            Term.A(N.Primary),
            zip,
            info,
            parser
        );

        return (Success(paths), StateWith(state, path));
    }

    private static Term StateWith(Term state, Term path)
        => state is TupleTerm { Items: [Atom { Name: N.State } tag, var debug, _] }
            ? Term.Tuple(tag, debug, path) : throw BadRecord(state);

    private async ValueTask<Term> LoadPrimary(Term path, Term bytes, Term info)
    {
        var loaded = await OpenArchive(
            Pair(path, bytes),
            info,
            Term.List(path),
            Closures.Bind(N.Ebins)
        );
        if (loaded is not TupleTerm
            { Items: [Atom { Name: F.Ok }, var archive, TupleTerm { Items: [var reverse, var data, _] }] })
            return loaded;

        return Term.Tuple(
            Ok,
            archive,
            data,
            Reverse(reverse)
        );
    }
}
