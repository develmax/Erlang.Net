// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 2010-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using C = Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlTreesNames;

namespace Erlang;

internal static class CerlTreesModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] names)
            {
                foreach (string name in names)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        name,
                        arity,
                        (context, args) => Invoke(context, name, args)
                    );
            }

            Add(
                1,
                Depth,
                Size,
                Variables,
                FreeVariables,
                NextFreeVariableName,
                Label,
                GetLabel
            );
            Add(2, Map, Label);
            Add(3, Fold, Mapfold);
            Add(4, Mapfold);
        });

    private static async ValueTask<Term> Invoke(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Module, name);
        var call = new CoreTreeCall(context, Module);
        switch (name)
        {
            case Depth:
                return await Measure(call, args[0], 0);
            case Fold or Map or Mapfold or Size:
                return await new CoreTreeTraversal(call, name, args).Visit(args[^1]);
            case Variables or FreeVariables:
                return await new CoreTreeVariables(call).Names(args[0], name == FreeVariables);
            case NextFreeVariableName:
                return await new CoreTreeNextFree(call).Next(args[0]);
            case GetLabel:
                return await CoreTreeLabels.Get(call, args[0]);
            case Label:
                return await new CoreTreeLabels(call).Apply(args[0], args.Count == 2 ? args[1] : Term.I(0));
            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    private static async ValueTask<Term> Measure(CoreTreeCall call, Term node, int nesting)
    {
        await call.Checkpoint(nesting);
        Term groups = await call.Read(
            Depth,
            1,
            103,
            C.Subtrees,
            node
        );
        if (groups is Nil)
            return Term.I(0);
        var child = new FunctionTerm(
            2,
            async (_, args) =>
        {
            using var frame = call.Enter(DepthNode, 2, 111);
            Term value = await Measure(call, args[0], nesting + 1);

            return value.CompareTo(args[1]) > 0 ? value : args[1];
        }
        );
        var group = new FunctionTerm(
            2,
            async (_, args) =>
        {
            using var frame = call.Enter(DepthGroup, 2, 111);
            Term value = await call.Call(
                ListModuleNames.Module,
                ListModuleNames.FoldLeft,
                child,
                Term.I(0),
                args[0]
            );

            return value.CompareTo(args[1]) > 0 ? value : args[1];
        }
        );
        using var caller = call.Enter(Depth, 1, 107);
        var deepest = (Integer)await call.Call(
            ListModuleNames.Module,
            ListModuleNames.FoldLeft,
            group,
            Term.I(0),
            groups
        );

        return new Integer(deepest.Value + 1);
    }
}
