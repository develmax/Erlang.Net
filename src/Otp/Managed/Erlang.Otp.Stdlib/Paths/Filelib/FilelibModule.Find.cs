// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilelibNames;
using N = Erlang.FilenameNames;
using F = Erlang.FilelibFrames;

namespace Erlang;

internal sealed partial class FilelibModule
{
    private async ValueTask<Term> Find(string operation, IReadOnlyList<Term> args)
    {
        Term filename, directory;
        if (args.Count == 1)
        {
            using var site = F.SourceName.Enter(context);
            filename = await Name(N.Basename, args[0]);
            directory = await Name(N.Dirname, args[0]);
        }
        else
        {
            filename = args[0];
            directory = args[1];
        }
        bool source = operation == FindSource;
        var rules = args.Count == 3 && args[2] is not Nil ? args[2] : await GetRules();
        var selected = FilterRules(source, rules);
        if (!source)
            return await SearchDirectories(selected, filename, directory);

        Term extension;
        using (F.SourceExt.Enter(context))
            extension = await Name(N.Extension, filename);
        Term root;
        using (F.SourceRoot.Enter(context))
            root = await Name(N.Rootname, filename, extension);
        foreach (var rule in Cons.Items(selected))
        {
            if (rule is not TupleTerm { Items: [var from, var to, var directories] }
                || !from.Equals(extension) || !IsList(to) || !IsList(directories))
                continue;
            using var site = F.SourceRule.Enter(context);
            var local = FilelibSearchRules.Local;
            var pattern = new Cons(local, Cons.From(Cons.Items(directories).Where(value => !value.Equals(local))));
            var result = await SearchDirectories(pattern, await Call(
                ErlangModuleNames.Module,
                N.PlusPlus,
                root,
                to
            ), directory);
            if (Success(result))
                return result;
        }

        return Error(NotFound);
    }

    private Term FilterRules(bool source, Term rules)
    {
        using var site = (source ? F.FindSourceRules : F.FindFileRules).Enter(context);
        var selected = new List<Term>();
        while (rules is Cons item)
        {
            if (item.Head is TupleTerm tuple && tuple.Items.Count == (source ? 3 : 2))
                selected.Add(item.Head);
            rules = item.Tail;
        }
        if (rules is not Nil)
        {
            var generator = source ? F.SuffixRules : F.DirRules;
            // A successful comprehension element leaves a non-tail continuation.
            using var pending = selected.Count == 0 ? null : generator.Enter(context);
            throw generator.Error(context, Term.Tuple(A(ErlangErrorReasons.BadGenerator), rules));
        }

        return Cons.From(selected);
    }

    private async ValueTask<Term> GetRules()
    {
        var result = await Call(
            ApplicationLibraryNames.Module,
            GetEnv,
            A(Kernel),
            A(SearchRules)
        );

        return result switch
        {
            Atom { Name: Undefined } or TupleTerm { Items: [Atom { Name: N.Ok }, Nil] } => await FilelibSearchRules.Defaults(context),
            TupleTerm { Items: [Atom { Name: N.Ok }, Cons rules] } => rules,
            _ => throw F.GetRules.Case(context, result)
        };
    }

    private async ValueTask<Term> SearchDirectories(Term rules, Term filename, Term directory)
    {
        while (rules is not Nil)
        {
            if (rules is not Cons { Head: TupleTerm { Items: [var from, var to] } } item || !IsList(from) || !IsList(to))
                throw F.TryRules.Clause(context, [rules, filename, directory]);
            rules = item.Tail;
            using var site = F.TryRule.Enter(context);
            Term matches;
            using (F.DirSuffix.Enter(context))
                matches = await Call(
                    ListModuleNames.Module,
                    ListModuleNames.Suffix,
                    from,
                    directory
                );
            if (!Yes(matches))
                continue;

            int length = Cons.Items(directory).Count() - Cons.Items(from).Count();
            var prefix = await Call(
                ListModuleNames.Module,
                ListModuleNames.Sublist,
                directory,
                Term.I(1),
                Term.I(length)
            );
            Term path;
            using (F.DirName.Enter(context))
                path = await Name(N.Join, Append(prefix, to), filename);
            if (Yes(await Inspect(IsRegular, path, FileNameEncodingNames.Module)))
                return Ok(path);
            Term candidates;
            using (F.DirWildcard.Enter(context))
                candidates = await Expand(Wildcard, [path]);
            foreach (var candidate in Cons.Items(candidates))
            {
                if (Yes(await Inspect(IsRegular, candidate, FileNameEncodingNames.Module)))
                    return Ok(candidate);
            }
        }

        return Error(NotFound);
    }
}
