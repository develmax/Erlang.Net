// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 2010-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Collections.Concurrent;
using C = Erlang.CerlNames;

namespace Erlang;

// Preserve independent module selection. All guest calls, including the
// syntax getters and constructors, use the actor's selected module owners.
internal sealed class CoreTreeCall(ProcessContext context, string module)
{
    private static readonly ConcurrentDictionary<(string, string, int, int, int), CollectionFrame> locations = new();
    internal ProcessContext Context => context;
    private const int AsyncDepth = 32;

    internal async ValueTask Checkpoint(int depth)
    {
        if (depth > 0 && depth % AsyncDepth == 0)
            await Task.Yield();
        await context.ReduceAsync();
    }

    internal CollectionFrame Frame(
        string name,
        int arity,
        int line,
        int site = 0
    )
        => locations.GetOrAdd((module, name, arity, line, site),
            static key => new CollectionFrame(
                key.Item1,
                key.Item2,
                key.Item3,
                key.Item4
            ));

    internal IDisposable Enter(
        string name,
        int arity,
        int line,
        int site = 0
    )
        => Frame(
            name,
            arity,
            line,
            site
        ).Enter(context);

    internal ValueTask<Term> Call(string target, string operation, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            target,
            operation,
            args
        );

    internal ValueTask<Term> Syntax(string operation, params Term[] args)
        => Call(C.Module, operation, args);

    internal async ValueTask<Term> Read(
        string caller,
        int arity,
        int line,
        string operation,
        Term node
    )
    {
        using var frame = Enter(caller, arity, line);

        return await Syntax(operation, node);
    }

    internal async ValueTask<string> Kind(
        string caller,
        int arity,
        int line,
        Term node
    )
    {
        Term type = await Read(
            caller,
            arity,
            line,
            C.NodeType,
            node
        );

        return ((Atom)type).Name;
    }

    internal ErlangException Clause(string name, int line, params Term[] args)
        => Frame(name, args.Length, line).Clause(context, args);

    internal async ValueTask<Term> TailCallback(Term function, Term[] args, CollectionFrame site)
    {
        if (function is not FunctionTerm callback || callback.Arity != args.Length)
            return await site.Invoke(context, function, args);

        try
        {
            return await context.InvokeLibraryCallback(callback, args);
        }
        catch (ErlangException error)
        {
            // A valid callback in tail position removes the caller. At a
            // top-level boundary, an empty source chain is already final.
            throw context.CaptureSourceFailure(error).WithCapturedStack(Nil.Value);
        }
    }
}
