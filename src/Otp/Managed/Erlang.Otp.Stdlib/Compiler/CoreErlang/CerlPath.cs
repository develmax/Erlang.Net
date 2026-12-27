// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;

namespace Erlang;

// A continuation chain for iterative Core tree walks. Keep the logical
// source callers, materializing execution frames only where observable.
internal sealed class CerlPath(
    string name,
    int arity,
    int line,
    CerlPath? caller,
    int site = 0
)
{
    private readonly string function = name;
    private readonly int argumentCount = arity;
    private readonly int sourceLine = line;
    private readonly int callSite = site;
    private readonly CerlPath? parent = caller;

    internal static CerlPath Push(
        CerlPath? path,
        string name,
        int arity,
        int line,
        int site = 0
    )
        => path is not null && path.function == name && path.argumentCount == arity && path.sourceLine == line && path.callSite == site
            ? path : new(
                name,
                arity,
                line,
                path,
                site
            );

    // A first list cell inlined in the caller, a repeated tail continuation
    // and the non-tail call for the current head occupy distinct call sites.
    internal static CerlPath Cell(
        CerlPath? path,
        bool meta,
        int index,
        bool head,
        int site = 0
    )
    {
        string list = meta ? MetaList : FoldLiteralList;
        int line = meta ? 4217 : 488;
        var outer = Push(
            path,
            meta ? Meta1 : FoldLiteral,
            meta ? 2 : 1,
            line,
            head && index == 0 ? site : ~site
        );
        var tail = index > 1 ? new CerlPath(
            list,
            1,
            line,
            outer
        ) : outer;

        return head && index > 0 ? new CerlPath(
            list,
            1,
            line,
            tail
        ) : tail;
    }

    internal static IDisposable? Enter(ProcessContext context, CerlPath? path)
    {
        if (path is null)
            return null;
        var frames = new Stack<CerlPath>();
        while (path is not null && frames.Count < Math.Max(1, context.Runtime.BacktraceDepth))
        {
            frames.Push(path);
            path = path.parent;
        }
        var scope = new Scope();
        while (frames.TryPop(out var frame))
            scope.Items.Push(CerlCall.Frame(frame.function, frame.argumentCount, frame.sourceLine).Enter(context));

        return scope;
    }

    private sealed class Scope : IDisposable
    {
        internal Stack<IDisposable> Items { get; } = new();

        public void Dispose()
        {
            while (Items.TryPop(out var item))
                item.Dispose();
        }
    }
}
