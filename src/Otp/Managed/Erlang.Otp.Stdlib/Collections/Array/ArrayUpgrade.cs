// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2006-2026. All Rights Reserved.
// Copyright 2006-2016 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/array.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.ArrayNames;
using static Erlang.ArrayFrames;

namespace Erlang;

internal static class ArrayUpgrade
{
    // Older arrays store ten values in a leaf and add a child stride as
    // field eleven of each internal node. Integer branches denote holes.
    internal static async ValueTask<Term> Convert(ProcessContext context, Term value)
    {
        if (ArrayRecord.IsHeader(value))
            return value;
        if (value is not TupleTerm { Items.Count: LegacyFields } old || old.Items[0] is not Atom { Name: Module })
            throw UpgradeError.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadArgument), value));

        using var call = UpgradeCall.Enter(context);
        if (old.Items[1] is not Integer size)
            throw BifError(
                context,
                ErlangOperators.Minus,
                old.Items[1],
                Term.I(1),
                ErlangErrorReasons.BadArithmetic
            );

        Term fallback = old.Items[3];
        var array = ArrayRecord.Create(0, CoreModules.Boolean(false), fallback);
        var stack = new Stack<(Term Node, BigInteger Start, BigInteger Last)>();
        stack.Push((old.Items[4], 0, size.Value - 1));
        while (stack.TryPop(out var current))
        {
            await context.ReduceAsync();
            if (current.Node is Integer)
                continue;
            if (current.Node is TupleTerm { Items.Count: LegacyBranchFields } branch)
            {
                if (branch.Items[^1] is not Integer stride || stride.Value.IsZero)
                {
                    using var frame = LegacyDiv.Enter(context);

                    throw BifError(
                        context,
                        ErlangOperators.IntegerDivide,
                        new Integer(current.Last),
                        branch.Items[^1],
                        ErlangErrorReasons.BadArithmetic
                    );
                }
                BigInteger last = current.Last / stride.Value;
                if (last < 0 || last >= LegacyBranchFields)
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
                for (int i = (int)last; i >= 0; i--)
                {
                    BigInteger high = i == last ? current.Last % stride.Value : stride.Value - 1;
                    stack.Push((branch.Items[i], current.Start + i * stride.Value, high));
                }
                continue;
            }

            for (int i = 0; i <= current.Last; i++)
            {
                if (current.Node is not TupleTerm leaf || i >= leaf.Items.Count)
                {
                    using var failure = LegacyLeaf.Enter(context);

                    throw BifError(
                        context,
                        ErlangModuleNames.Element,
                        Term.I(i + 1),
                        current.Node,
                        ErlangErrorReasons.BadArgument
                    );
                }
                Term item = leaf.Items[i];
                if (!item.Equals(fallback))
                    array = ArrayTree.Put(array, current.Start + i, item);
            }
        }
        if (old.Items[2].NumericEquals(Term.I(0)))
            array = array with { Fixed = CoreModules.Boolean(true) };

        return array.Export();
    }

    private static ErlangException BifError(
        ProcessContext context,
        string name,
        Term left,
        Term right,
        string reason
    )
        => RuntimeExceptionCapture.Call(
            context,
            new ErlangException(reason),
            context.CaptureExecutionChain(),
            ErlangModuleNames.Module,
            name,
            [left, right],
            true
        );
}
