// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2026. All Rights Reserved.
// C# port of OTP 29.2.1 lib/stdlib/src/digraph.erl. See licenses/OTP-LICENSE.txt.
using System.Collections.Concurrent;

namespace Erlang;

internal static class DigraphSource
{
    private static readonly ConcurrentDictionary<(string Module, string Function, int Arity, int Line), CollectionFrame> frames = new();

    internal static CollectionFrame Frame(
        string module,
        string function,
        int arity,
        int line
    )
        => frames.GetOrAdd((module, function, arity, line), static key => new CollectionFrame(
            key.Module,
            key.Function,
            key.Arity,
            key.Line
        ));

    internal static Term Arithmetic(
        ProcessContext context,
        string operation,
        Term left,
        Term right
    )
    {
        try
        {
            return CoreModules.Arithmetic(operation, left, right);
        }
        catch (ErlangException error)
        {
            throw RuntimeExceptionCapture.Call(
                context,
                error,
                context.CaptureExecutionChain(),
                ErlangModuleNames.Module,
                operation,
                [left, right],
                true
            );
        }
    }
}
