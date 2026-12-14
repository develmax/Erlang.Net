using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CollectedDiagnostics(
            Expr.Call Prefix,
            Expr.Case Select,
            Atom[] Keys,
            Expr.Call[] Actions,
            Expr.Case Inspect,
            Atom Tag,
            Atom Miss,
            Expr.Call Skip,
            Expr.Call Push,
            Term Base,
            Expr.Call Map,
            Term Header,
            Expr.Call Flatten,
            Expr.Call Notify,
            Term Result
        );

        // The last argument is private and seeded only by []. Recursive
        // calls retain it or cons one element. A generator over that argument
        // therefore cannot reach bad_generator at any recursive depth.
        private CollectedDiagnostics? ReadCollectedDiagnostics(FunctionDefinition function)
        {
            if (function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable choice, Erlang.Pattern.Variable sink, Erlang.Pattern.Variable collected],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call prefix },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable res, Value: Expr.Case
                            {
                                Value: Expr.Variable selector, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom first }], Body: Expr.Call left },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom second }], Body: Expr.Call right }]
                            } select
                        },
                        Expr.Case
                        {
                            Value: Expr.Variable tested, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Variable unused]
                                }], Body: Expr.Call { Module: null, DynamicRemote: false } skip
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom miss }], Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [_, _, _, _, Expr.List
                                    {
                                        Items: [Expr.Variable item], Tail: Expr.Variable prior
                                    }]
                                } push
                            }]
                        } inspect]
                    }
                },
                {
                    Guard: null, Patterns: [var a, var nil, var b, var c, var empty], Body: var initial
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable parent, var exhausted, var unusedMode,
                        Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable errors],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable text, Value: Expr.Call { Module: null, DynamicRemote: false } map },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable all, Value: Expr.List
                            {
                                Tail: null,
                                Items: [var title, Expr.Variable messages]
                            }
                        },
                        Expr.Call { Arguments: [Expr.Variable destination, Expr.Call flatten] } notify, var result]
                    }
                }]
                || !DistinctBindings(
                    context,
                    head,
                    rest,
                    choice,
                    sink,
                    collected,
                    value,
                    res
                )
                || !IndependentVariables(
                    [unused],
                    context,
                    head,
                    rest,
                    choice,
                    sink,
                    collected,
                    value,
                    res
                )
                || !MatchesVariables(prefix.Arguments, context, head) || selector.Name != choice.Name || first.Equals(second)
                || !MatchesVariables(left.Arguments, value) || !MatchesVariables(right.Arguments, value) || tested.Name != res.Name
                || !TryResolveOrdinaryCallTarget(prefix, out _) || !TryResolveOrdinaryCallTarget(left, out _) || !TryResolveOrdinaryCallTarget(right, out _)
                || skip.Function != function.Name || push.Function != function.Name || !entries.ContainsKey((function.Name, 5))
                || !MatchesVariables(
                    skip.Arguments,
                    context,
                    rest,
                    choice,
                    sink,
                    collected
                )
                || !MatchesVariables(
                    push.Arguments.Take(4).ToArray(),
                    context,
                    rest,
                    choice,
                    sink
                )
                || prior.Name != collected.Name || item.Name != head.Name || !IndependentVariables([a, b, c])
                || !Empty(nil) || !Empty(empty) || !Empty(exhausted) || !TryFoldSourceConstant(initial, out var baseValue)
                || !DistinctBindings(
                    parent,
                    receiver,
                    errors,
                    text,
                    all
                ) || !IndependentVariables(
                    [unusedMode],
                    parent,
                    receiver,
                    errors,
                    text,
                    all
                )
                || !MatchesVariables(map.Arguments, errors, parent) || !localFunctions.TryGetValue((map.Function, 2), out var helper)
                || !helper.IsRecursiveListMapper || helper.IsStrictRecursiveListMapper || !entries.ContainsKey((map.Function, 2))
                || messages.Name != text.Name || !TryFoldSourceConstant(title, out var header)
                || destination.Name != receiver.Name || !MatchesVariables(flatten.Arguments, all)
                || !TryResolveOrdinaryCallTarget(notify, out _) || !TryResolveOrdinaryCallTarget(flatten, out _)
                || !TryFoldSourceConstant(result, out var final))
                return null;

            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, site) =>
            {
                if (ReferenceEquals(site, skip) || ReferenceEquals(site, push))
                    return true;
                if (site.Arguments[^1] is not (Expr.List { Tail: null, Items: [] } or Expr.Literal { Value: Nil }))
                    return false;

                seeded = true;

                return true;
            }
            ) || !seeded)
                return null;

            return new(
                prefix,
                select,
                [first, second],
                [left, right],
                inspect,
                tag,
                miss,
                skip,
                push,
                baseValue,
                map,
                header,
                flatten,
                notify,
                final
            );

            static bool Empty(Erlang.Pattern p) => p is Erlang.Pattern.List { Tail: null, Items: [] } or Erlang.Pattern.Literal { Value: Nil };
        }

        private bool TryEmitCollectedDiagnostics(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;
            if (function.IsRecursiveListMapper)
                return TryEmitCollectedLines(function);

            if (function.Arity != 5 || ReadCollectedDiagnostics(function) is not { } plan)
                return false;

            var alternatives = plan.Keys.Select((key, index) => (Key: key, Call: plan.Actions[index]))
                .OrderByDescending(item => item.Key, MapKeyOrder).Select(item => (item.Key, item.Call, Target: Label())).ToArray();
            int join = Label();
            int miss = Label();
            int exhausted = Label();
            int report = Label();
            int failed = Label();
            int unknown = Label();
            owner.EmitNonemptyList(1, exhausted);
            EmitFrameAllocation(5, 6);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(2, 4);
            SaveOutgoingX(0, 5);
            owner.EmitListParts(
                1,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 1);
            var at = EmitBranchCall(plan.Prefix, location);
            owner.Op(SelectValue, YRegisterTag, 4);
            owner.Operand(LabelTag, unknown);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, alternatives.Length * 2);
            foreach (var option in alternatives.Reverse())
            {
                owner.LiteralOperand(option.Key);
                owner.Operand(LabelTag, option.Target);
            }

            for (int i = 0; i < alternatives.Length; i++)
            {
                Mark(alternatives[i].Target);
                EmitBranchCall(alternatives[i].Call, at);
                if (i + 1 != alternatives.Length)
                    JumpTo(join);
            }

            Mark(join);
            EmitProjectionTest(IsTuple, 0, miss);
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                failed,
                TupleTypeBits
            );
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 4);
            ReloadOutgoingY(3, 3);
            ReloadOutgoingY(4, 2);
            ReloadOutgoingY(5, 0);
            EmitProtectedProjectionTail(plan.Skip, 6, location);

            Mark(miss);
            owner.EmitAtomTest(0, plan.Miss.Name, failed);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Op(PutList, YRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 4);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(3, 3);
            ReloadOutgoingY(4, 2);
            ReloadOutgoingY(5, 0);
            EmitProtectedProjectionTail(plan.Push, 6, location);

            Mark(exhausted);
            EmitProjectionTest(IsNil, 1, failure);
            owner.Op(IsNil, LabelTag, report);
            owner.EmitTypedRegister(4, ProperListTypeBits);
            owner.EmitLiteralReturn(plan.Base);

            Mark(report);
            EmitFrameAllocation(5, 1);
            SaveOutgoingX(3, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(plan.Map, location);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2 * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(plan.Header);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(plan.Flatten, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(plan.Notify, at);
            owner.EmitConstant(plan.Result, 0);
            owner.EmitFrameReturn(0);
            Mark(failed);
            owner.EmitLine(plan.Inspect.SourceLine == 0 ? location : new(plan.Inspect.PreprocessorFile, plan.Inspect.SourceLine));
            owner.Op(CaseEnd, XRegisterTag, 0);
            Mark(unknown);
            owner.EmitLine(plan.Select.SourceLine == 0 ? location : new(plan.Select.PreprocessorFile, plan.Select.SourceLine));
            owner.Op(CaseEnd, YRegisterTag, 4);

            return true;
        }

        private bool TryEmitCollectedLines(FunctionDefinition function)
        {
            if (function.IsStrictRecursiveListMapper || function.Arity != 2 || function.RecursiveGenerator is not { Qualifiers.Count: 1 }
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable element], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable context],
                    Body: Expr.List { Items: [var mapped], Tail: Expr.Call { Module: null, DynamicRemote: false } recur }
                }
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, tail, context)
                || !entries.ContainsKey((function.Name, 2)))
                return false;

            if (mapped is Expr.Block block)
                mapped = block.Body;

            if (mapped is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable path, Value: Expr.Call combine },
                    Expr.Match { Pattern: Erlang.Pattern.Variable label, Value: Expr.Call { Arguments: [Expr.Call inspect] } convert },
                    Expr.List { Tail: null, Items: [var before, Expr.Variable input, var separator, Expr.Variable value] }]
                }
                || !DistinctBindings(
                    element,
                    tail,
                    context,
                    path,
                    label
                ) || !MatchesVariables(combine.Arguments, context, element)
                || !MatchesVariables(inspect.Arguments, path) || input.Name != element.Name || value.Name != label.Name
                || !TryFoldSourceConstant(before, out var prefix) || !TryFoldSourceConstant(separator, out var delimiter)
                || !TryResolveOrdinaryCallTarget(combine, out _) || !TryResolveOrdinaryCallTarget(inspect, out _)
                || !TryResolveOrdinaryCallTarget(convert, out _))
                return false;

            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                2,
                (caller, site) =>
            {
                if (ReferenceEquals(site, recur))
                    return true;
                if (caller.Arity != 5 || ReadCollectedDiagnostics(caller) is not { } source || !ReferenceEquals(site, source.Map))
                    return false;

                seeded = true;

                return true;
            }
            ) || !seeded)
                return false;

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            ReloadOutgoingY(1, 1);
            var at = EmitBranchCall(combine, location);
            at = EmitBranchCall(inspect, at);
            at = EmitBranchCall(convert, at);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            EmitRangeTrim(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            if (at != location)
                owner.EmitLine(location);

            Call(null, function.Name, function.Arity);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 5 * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutList, YRegisterTag, 1);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 1);
            Prepend(delimiter);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            Prepend(prefix);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(done);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            void Prepend(Term item)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(item);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
            }
        }
    }
}
