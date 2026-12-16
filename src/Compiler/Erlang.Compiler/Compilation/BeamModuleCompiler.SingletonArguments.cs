using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (Atom Tag, Erlang.Pattern.Variable Value)? ReadTaggedSingleton(Pattern pattern) =>
            pattern is Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] }], Tail: null }
                && !IsWildcard(field) ? (tag, field) : null;

        private void EmitTaggedSingleton(
            int input,
            int head,
            int tail,
            Atom tag,
            int other,
            int fail
        )
        {
            owner.EmitNonemptyList(input, other);
            owner.EmitListParts(
                input,
                XRegisterTag,
                head,
                XRegisterTag,
                tail
            );
            owner.EmitCatchTagTest(head, tag.Name, fail);
            owner.Op(IsNil, LabelTag, fail);
            owner.Operand(XRegisterTag, tail);
        }

        private static bool IsWholeTry(Expr.Try expression) =>
            expression is
            {
                After: null, Clauses.Count: 0, Catches: [
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var kind, var reason, var stack] }] }]
            }
                && IsWildcard(kind) && IsWildcard(reason) && IsWildcard(stack);

        private void EmitNormalTryReturn(int token, int size, int handler)
        {
            owner.Op(TryEnd, YRegisterTag, token);
            owner.EmitFrameReturn(size);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
        }

        private bool TryEmitSingletonArguments(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            if (function.Clauses is [
                { Patterns: [var nil], Guard: null, Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } },
                { Patterns: [var argument], Guard: null, Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Call convert] } test },
                { Patterns: [var any], Guard: null, Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } no }]
                && IsEmptyListPattern(nil) && IsWildcard(any) && ReadTaggedSingleton(argument) is { } input
                && MatchesVariables(convert.Arguments, input.Value) && TryResolveOrdinaryCallTarget(convert, out _)
                && entries.TryGetValue((test.Function, 1), out int at))
            {
                int invalid = Label();
                int empty = Label();
                EmitTaggedSingleton(
                    0,
                    1,
                    0,
                    input.Tag,
                    empty,
                    invalid
                );
                EmitFrameAllocation(2, 0);
                owner.EmitTuplePart(1, 1, 0);
                EmitBranchCall(convert, location);
                EmitTailLocal(owner.LocalCallTarget(test.Function, 1, at), 1, 0);
                Mark(invalid);
                owner.EmitConstant(no.Value, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
                Mark(empty);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);

                return true;
            }

            if (function.Clauses is [
                {
                    Patterns: [Erlang.Pattern.Variable kept, Erlang.Pattern.Variable source], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: var result, Value: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Variable key, var literal] }] } read } match,
                    Expr.Call { Module: null, DynamicRemote: false } resume]
                    }
                }]
                && ReadTaggedSingleton(result) is { } item && DistinctBindings(kept, source, item.Value) && source.Name == key.Name
                && AttributeLiteral.TryNormalizeConstant(literal, out var suffix) && TryResolveOrdinaryCallTarget(read, out _)
                && match.SourceLine == read.SourceLine && MatchesVariables(resume.Arguments, item.Value, kept)
                && entries.TryGetValue((resume.Function, 2), out int entry))
            {
                int invalid = Label();
                EmitFrameAllocation(2, 1, 3);
                SaveOutgoingX(0, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(suffix);
                EmitBranchCall(read, location);
                EmitTaggedSingleton(
                    0,
                    1,
                    2,
                    item.Tag,
                    invalid,
                    invalid
                );
                owner.EmitTuplePart(1, 1, 0);
                ReloadOutgoingY(0, 1);
                EmitTailLocal(owner.LocalCallTarget(resume.Function, 2, entry), 2, 1);
                Mark(invalid);
                owner.Op(BadMatch, XRegisterTag, 0);

                return true;
            }

            if (function.Clauses is [
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, var config], Guard: null,
                    Body: Expr.Try
                    {
                        Body: Expr.Call attempt, Catches: [
                            {
                                Body: Expr.Call
                                {
                                    Arguments: [Expr.Tuple
                                    {
                                        Items: [
                        Expr.Literal reason, Expr.Tuple pair, Expr.Variable extra]
                                    }]
                                } abort
                            }]
                    } guarded
                }]
                && IsWholeTry(guarded) && ReadTaggedSingleton(config) is { } data && DistinctBindings(first, second, data.Value)
                && MatchesVariables(attempt.Arguments, second, data.Value) && MatchesVariables(pair.Items, first, second)
                && extra.Name == data.Value.Name && TryResolveOrdinaryCallTarget(attempt, out _)
                && TryResolveOrdinaryCallTarget(abort, out _, allowControlTransfer: true))
            {
                int handler = Label();
                EmitTaggedSingleton(
                    2,
                    3,
                    4,
                    data.Tag,
                    failure,
                    failure
                );
                EmitFrameAllocation(4, 4);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                SaveRequestField(3, 1, 0);
                owner.Op(TryEnter, YRegisterTag, 3);
                owner.Operand(LabelTag, handler);
                owner.MoveToX0(XRegisterTag, 1);
                ReloadOutgoingY(0, 1);
                var previous = EmitBranchCall(attempt, location);
                EmitNormalTryReturn(3, 4, handler);
                EmitOwnedRecordHeap(3 + 4, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(reason.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                EmitBranchTail(abort, 4, previous);

                return true;
            }

            return function.Arity == 3 && TryEmitSeededTraversal(function, failure)
                || function.Arity == 5 && TryEmitAdvancingTraversal(function);
        }

        private bool TryEmitSeededTraversal(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [var empty, Erlang.Pattern.Variable subject, Erlang.Pattern.Variable ignored], Guard: null,
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable arg, var detail] }] } abort
                },
                {
                    Patterns: [var singleton, Erlang.Pattern.Variable key, Erlang.Pattern.Variable context], Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable resource, Value: Expr.Call open },
                        Expr.Call { Arguments: [Expr.Variable c, Expr.Variable k, var on] } activate,
                        Expr.Match { Pattern: Erlang.Pattern.Variable start, Value: Expr.Call begin },
                        Expr.Call traverse,
                        Expr.Call { Arguments: [Expr.Variable source, Expr.Variable target, var off] } release,
                        Expr.Variable result]
                    }
                }]
                || !IsEmptyListPattern(empty) || IsWildcard(subject) || subject.Name == ignored.Name || subject.Name != arg.Name
                || !AttributeLiteral.TryNormalizeConstant(detail, out Term explanation)
                || !TryResolveOrdinaryCallTarget(abort, out var external, allowControlTransfer: true) || external is null
                || ReadTaggedSingleton(singleton) is not { } item || !DistinctBindings(
                    item.Value,
                    key,
                    context,
                    resource,
                    start
                )
                || !MatchesVariables(open.Arguments, key, item.Value) || c.Name != context.Name || k.Name != key.Name
                || !MatchesVariables(begin.Arguments, context, key) || !MatchesVariables(
                    traverse.Arguments,
                    start,
                    key,
                    resource,
                    item.Value,
                    context
                )
                || source.Name != context.Name || target.Name != key.Name || result.Name != resource.Name
                || !AttributeLiteral.TryNormalizeConstant(on, out var enable) || !AttributeLiteral.TryNormalizeConstant(off, out var disable)
                || !TryResolveOrdinaryCallTarget(open, out _) || !TryResolveOrdinaryCallTarget(activate, out _)
                || !TryResolveOrdinaryCallTarget(begin, out _) || !TryResolveOrdinaryCallTarget(traverse, out _)
                || !TryResolveOrdinaryCallTarget(release, out _))
            {
                return false;
            }

            int absent = Label();
            EmitTaggedSingleton(
                0,
                3,
                4,
                item.Tag,
                absent,
                failure
            );
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            SaveRequestField(3, 1, 1);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            var previous = EmitBranchCall(open, location);
            ReloadOutgoingY(2, 2);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(3, 1);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitConstant(enable, 2);
            previous = EmitBranchCall(activate, previous);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(begin, previous);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 4);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 3);
            previous = EmitBranchCall(traverse, previous);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(disable, 2);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(release, previous);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(absent);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(reason.Value);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(explanation);
            EmitPreparedTail(abort, location);

            return true;
        }

        private bool TryEmitAdvancingTraversal(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable current, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c, Erlang.Pattern.Variable d],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom sentinel }
                    },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call convert }, Expr.Call insert,
                        Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call advance },
                        Expr.Call { Module: null, DynamicRemote: false } loop]
                    }
                },
                { Patterns: [Erlang.Pattern.Literal { Value: Atom end }, ..], Guard: null, Body: Expr.Literal answer } stop]
                || !sentinel.Equals(end) || !IndependentVariables(stop.Patterns.Skip(1))
                || !DistinctBindings(
                    current,
                    a,
                    b,
                    c,
                    d,
                    mapped,
                    next
                ) || tested.Name != current.Name
                || !MatchesVariables(convert.Arguments, current, c) || !MatchesVariables(
                    insert.Arguments,
                    b,
                    mapped,
                    current
                )
                || !MatchesVariables(
                    advance.Arguments,
                    d,
                    a,
                    current
                ) || !MatchesVariables(
                    loop.Arguments,
                    next,
                    a,
                    b,
                    c,
                    d
                )
                || loop.Function != function.Name || !entries.TryGetValue((function.Name, 5), out int entry)
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(insert, out _)
                || !TryResolveOrdinaryCallTarget(advance, out _))
            {
                return false;
            }

            int more = Label();
            owner.EmitAtomTest(0, sentinel.Name, more);
            owner.EmitConstant(answer.Value, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(more);
            EmitBranchFrame(5, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var previous = EmitBranchCall(convert, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(4, 2);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(insert, previous);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(4, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                4
            );
            EmitRangeTrim(1, 4);
            ReloadOutgoingY(3, 0);
            EmitBranchCall(advance, previous);
            ReloadOutgoingY(3, 4);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 5, entry), 5, 4);

            return true;
        }
    }
}
