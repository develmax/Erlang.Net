// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using N = Erlang.LocalLoaderNames;
using F = Erlang.LocalFileNames;
using static Erlang.LocalLoaderLayout;

namespace Erlang;

internal sealed partial class ManagedLocalLoader
{
    private async ValueTask<Term> Primitive(
        Term state,
        string operation,
        Term target,
        Term? follow = null
    )
    {
        await Debug(state, Pair(Term.A(operation), target));
        var split = await SplitName(Primary(state), target);
        if (split is TupleTerm { Items: [_, var plain] })
        {
            if (follow != null)
                operation = follow switch
                {
                    Atom { Name: N.True } => N.ReadInfo,
                    Atom { Name: N.False } => N.LinkInfo,
                    _ => throw Choice(follow)
                };

            return await File(operation, plain);
        }
        if (split is not TupleTerm { Items: [_, var archive, var name] }) throw Choice(split);
        if (name is Nil && operation is N.ReadInfo or N.LinkInfo)
        {
            var result = await File(N.ReadInfo, archive);

            return result is TupleTerm { Items: [Atom { Name: F.Ok }, var metadata] }
                ? Success(DirectoryInfo(metadata)) : result;
        }

        var parts = Components(name);
        if (operation == N.ListDir)
        {
            var listing = await Visit(archive, Closures.Bind(N.List, parts), Pair(Error, Nil.Value));

            return listing switch
            {
                TupleTerm { Items: [Atom { Name: F.Ok }, _] } => listing,
                TupleTerm { Items: [Atom { Name: F.Error }, _] } => Failure(N.NotDirectory),
                _ => throw Bad(listing)
            };
        }

        var visitor = Closures.Bind(operation == F.ReadFile ? N.Read : N.Info, parts);

        return await Visit(archive, visitor, Failure(N.Missing));
    }

    private static TupleTerm DirectoryInfo(Term value)
    {
        if (value is not TupleTerm info || !IsInfo(info)) throw BadRecord(value);
        var fields = info.Items.ToArray();
        fields[TypeField] = Term.A(F.Directory);

        return Term.Tuple(fields);
    }

    private static bool Unchanged(Term old, Term fresh)
        => old is TupleTerm before && fresh is TupleTerm after && IsInfo(before) && IsInfo(after)
            && before.Items[ModifiedField].Equals(after.Items[ModifiedField]);

    private async ValueTask<Term> Visit(Term path, FunctionTerm visitor, Term initial)
    {
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var dictionary = context.Dictionary;
            if (!dictionary.TryGetValue(path, out var entry) || entry is Atom { Name: N.Undefined })
            {
                var stat = await File(N.ReadInfo, path);
                if (stat is not TupleTerm { Items: [Atom { Name: F.Ok }, var metadata] }) return stat;
                var fresh = await OpenArchive(
                    path,
                    metadata,
                    initial,
                    visitor
                );
                if (fresh is not TupleTerm
                    { Items: [Atom { Name: F.Ok }, var archive, TupleTerm { Items: [var acc, var info, _] }] })
                    return fresh;

                dictionary[path] = Pair(Success(archive), info);

                return acc;
            }

            if (entry is TupleTerm { Items: [Atom { Name: N.Primary }, var main, var stored, var parser] })
            {
                var stat = await File(N.ReadInfo, path);
                if (stat is TupleTerm { Items: [Atom { Name: F.Ok }, var info] })
                {
                    if (Unchanged(stored, info))
                    {
                        var result = await FoldArchive(main, initial, visitor);

                        return result is TupleTerm { Items: [Atom { Name: F.Ok }, _, var value] } ? value : result;
                    }

                    await Clear(path, Success(main));
                    if (await Apply(parser, path) is TupleTerm { Items: [Atom { Name: F.Ok }, var bytes] })
                    {
                        var next = await LoadPrimary(path, bytes, info);
                        if (next is TupleTerm { Items: [Atom { Name: F.Ok }, var zip, var data, _] })
                            dictionary[path] = Term.Tuple(
                                Term.A(N.Primary),
                                zip,
                                data,
                                parser
                            );
                    }
                }
                else await Clear(path, Success(main));
                continue;
            }

            if (entry is not TupleTerm { Items: [var cached, var previous] }) throw Choice(entry);
            if (await File(N.ReadInfo, path) is not TupleTerm { Items: [Atom { Name: F.Ok }, var now] }
                || !Unchanged(previous, now))
            {
                await Clear(path, cached);
                continue;
            }
            if (cached is not TupleTerm { Items: [Atom { Name: F.Ok }, var stream] }) return cached;
            var folded = await FoldArchive(stream, initial, visitor);
            if (folded is TupleTerm { Items: [Atom { Name: F.Ok }, _, var output] }) return output;
            await Clear(path, cached);
            dictionary.Remove(path);

            return folded;
        }
    }

    private ValueTask<Term> OpenArchive(
        Term source,
        Term metadata,
        Term initial,
        Term visitor
    )
    {
        var info = DirectoryInfo(metadata);
        var wrapper = Closures.Bind(N.Open, visitor, info);

        return Zip(
            F.Open,
            wrapper,
            Term.Tuple(initial, info, Nil.Value),
            source
        );
    }

    private ValueTask<Term> FoldArchive(Term archive, Term initial, Term visitor)
        => Zip(
            PrimZipNames.Fold,
            Closures.Bind(N.Fold, visitor),
            initial,
            archive
        );

    private async ValueTask Clear(Term path, Term cached)
    {
        context.Dictionary.Remove(path);
        if (cached is TupleTerm { Items: [Atom { Name: F.Ok }, var archive] })
        {
            var result = await Zip(F.Close, archive);
            if (!result.Equals(Ok)) throw Bad(result);
        }
        else if (cached is not TupleTerm { Items: [Atom { Name: F.Error }, _] })
            throw Choice(cached);
    }

    private async ValueTask Purge()
    {
        foreach (var (key, entry) in context.Dictionary)
        {
            if (entry is not TupleTerm { Items: [var cache, _] }) continue;
            try
            {
                await Clear(key, cache);
            }
            catch (ErlangException)
            {
                // OTP deliberately ignores close failures of secondary archives.
            }
        }
    }
}
