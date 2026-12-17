using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitTagBranches(int input, IReadOnlyList<(Atom Tag, Action<int> Body)> branches)
        {
            var sorted = branches.OrderBy(x => x.Tag, Comparer<Atom>.Create(CompareAtoms)).Reverse()
                .Select(x => (x.Tag, x.Body, Label: Label())).ToArray();
            int fallback = Label();
            EmitAtomMatrixSelection(input, fallback, sorted.Reverse().Select(x => (x.Tag, x.Label)));
            foreach (var row in sorted)
            {
                Mark(row.Label);
                row.Body(fallback);
            }

            Mark(fallback);
        }

        private bool TryEmitTaggedSequences(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            return function.Arity switch
            {
                2 => TryEmitTaggedListChoice(function, failure) || TryEmitTaggedProjectionChoice(function),
                4 => TryEmitTaggedCursor(function, failure),
                _ => false
            };
        }

        private bool TryEmitTaggedListChoice(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [_, _, _,
                {
                    Patterns: [Erlang.Pattern.Variable tuple, Erlang.Pattern.Variable context], Guard: var check,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Call size, Expr.Variable source, var nil,
                        Expr.Variable extra]
                    } seed
                }]
                || !DistinctBindings(tuple, context) || tuple.Name != source.Name || context.Name != extra.Name || !IsNilExpression(nil)
                || !IsUnaryBif(check, AutoImportNames.IsTuple, tuple) || !IsUnaryBif(size, AutoImportNames.TupleSize, tuple)
                || !entries.ContainsKey((seed.Function, 4)))
            {
                return false;
            }

            var arms = new List<(Atom, Action<int>)>();
            var seen = new HashSet<Atom>();
            foreach (var row in function.Clauses.Take(3))
            {
                if (row.Patterns is not [Erlang.Pattern.Variable value, Erlang.Pattern.Literal { Value: Atom tag }] || IsWildcard(value) || !seen.Add(tag))
                {
                    return false;
                }

                if (IsUnaryBif(row.Guard, AutoImportNames.IsInteger, value)
                    && row.Body is Expr.List { Items: [Expr.Variable item], Tail: null } && item.Name == value.Name)
                {
                    arms.Add((tag, miss =>
                    {
                        owner.Op(IsInteger, LabelTag, miss);
                        owner.Operand(XRegisterTag, 0);
                        EmitOwnedRecordHeap(ConsHeapWords, 1);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                        owner.instructions.WriteByte(BeamEmissionFormat.Return);
                    }
                    ));
                    continue;
                }
                if (!IsUnaryBif(row.Guard, AutoImportNames.IsList, value))
                {
                    return false;
                }
                if (row.Body is Expr.Variable unchanged && unchanged.Name == value.Name)
                {
                    arms.Add((tag, miss =>
                    {
                        owner.Op(IsList, LabelTag, miss);
                        owner.Operand(XRegisterTag, 0);
                        owner.instructions.WriteByte(BeamEmissionFormat.Return);
                    }
                    ));
                }
                else if (row.Body is Expr.List { Items: [Expr.Call length], Tail: Expr.Variable tail }
                    && IsUnaryBif(length, AutoImportNames.Length, value) && tail.Name == value.Name)
                {
                    arms.Add((tag, miss =>
                    {
                        owner.Op(IsList, LabelTag, miss);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitCallLine(length, location);
                        owner.Op(GcBifOne, LabelTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, 1);
                        owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, length.Function, 1));
                        owner.EmitTypedRegister(0, ProperListTypeBits);
                        owner.Operand(XRegisterTag, 1);
                        EmitOwnedRecordHeap(ConsHeapWords, 2);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                        owner.instructions.WriteByte(BeamEmissionFormat.Return);
                    }
                    ));
                }
                else
                {
                    return false;
                }
            }

            EmitTagBranches(1, arms);
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, size.Function, 1));
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitConstant(Nil.Value, 2);
            EmitPreparedTail(seed, location);

            return true;
        }

        private bool TryEmitTaggedProjectionChoice(FunctionDefinition function)
        {
            if (function.Clauses is not [_, _, _,
                {
                    Patterns: [Erlang.Pattern.Variable tuple, Erlang.Pattern.Variable input], Guard: null,
                    Body: Expr.Try
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable values, Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Literal start, Expr.Call size, Expr.Variable original, Expr.Variable data]
                                } parse
                            },
                        Expr.Call convert]
                        }, Catches: [{ Body: Expr.Literal fallback }]
                    } attempt
                }]
                || !DistinctBindings(tuple, input, values) || !IsWholeTry(attempt)
                || !IsUnaryBif(size, AutoImportNames.TupleSize, tuple) || !IsUnaryBif(convert, AutoImportNames.ListToTuple, values)
                || original.Name != tuple.Name || data.Name != input.Name || !TryResolveOrdinaryCallTarget(parse, out _))
            {
                return false;
            }

            var arms = new List<(Atom, Action<int>)>();
            var seen = new HashSet<Atom>();
            foreach (var row in function.Clauses.Take(3))
            {
                if (row is not { Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, var arg], Guard: null, Body: Expr.Variable variable }
                    || !seen.Add(tag) || variable.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                if (arg is Erlang.Pattern.Variable same && same.Name == variable.Name)
                {
                    arms.Add((tag, _ =>
                    {
                        owner.MoveToX0(XRegisterTag, 1);
                        owner.instructions.WriteByte(BeamEmissionFormat.Return);
                    }
                    ));
                }
                else if (arg is Erlang.Pattern.List { Items: [Erlang.Pattern.Variable single], Tail: null } && single.Name == variable.Name)
                {
                    arms.Add((tag, miss =>
                    {
                        owner.EmitNonemptyList(1, miss);
                        owner.EmitListParts(
                            1,
                            XRegisterTag,
                            2,
                            XRegisterTag,
                            3
                        );
                        owner.Op(IsNil, LabelTag, miss);
                        owner.Operand(XRegisterTag, 3);
                        owner.MoveToX0(XRegisterTag, 2);
                        owner.instructions.WriteByte(BeamEmissionFormat.Return);
                    }
                    ));
                }
                else if (arg is Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest }
                    && rest.Name == variable.Name && head.Name != rest.Name)
                {
                    arms.Add((tag, miss =>
                    {
                        owner.EmitNonemptyList(1, miss);
                        owner.Op(GetTail, XRegisterTag, 1);
                        owner.Operand(XRegisterTag, 0);
                        owner.instructions.WriteByte(BeamEmissionFormat.Return);
                    }
                    ));
                }
                else
                {
                    return false;
                }
            }

            EmitTagBranches(0, arms);
            int handler = Label();
            EmitFrameAllocation(2, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            owner.EmitCallLine(size, location);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, size.Function, 1));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(start.Value, 0);
            var previous = EmitBranchCall(parse, location);
            EmitBranchCall(convert, previous);
            EmitNormalTryReturn(0, 1, handler);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private sealed record CursorStep(
            Expr.Match Match,
            Expr.Match? Pair,
            Expr.Call? Split,
            Expr.Call Loop,
            Expr.Binary Advance,
            Integer Step
        );

        private CursorStep? ReadCursorStep(
            Expr expression,
            string function,
            Erlang.Pattern.Variable n,
            Erlang.Pattern.Variable limit,
            Erlang.Pattern.Variable tuple,
            Erlang.Pattern.Variable input
        )
        {
            if (expression is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Value: Expr.Variable source
                    } match, ..,
                    Expr.List
                    {
                        Items: [Expr.Variable member], Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                        Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable index, Right: Expr.Literal { Value: Integer step } } advance,
                        Expr.Variable size, Expr.Variable values, Expr.Variable rest]
                        } loop
                    }]
                } body
                || !DistinctBindings(
                    n,
                    limit,
                    tuple,
                    input,
                    head,
                    tail
                ) || source.Name != input.Name || index.Name != n.Name
                || step.Value < 1 || size.Name != limit.Name || values.Name != tuple.Name || loop.Function != function)
            {
                return null;
            }

            if (body.Items.Count == 2 && member.Name == head.Name && rest.Name == tail.Name)
            {
                return new(
                    match,
                    null,
                    null,
                    loop,
                    advance,
                    step
                );
            }

            return body.Items is [_, Expr.Match
            {
                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                Value: Expr.Call split
            } pair, _]
                && DistinctBindings(
                    n,
                    limit,
                    tuple,
                    input,
                    head,
                    tail,
                    first,
                    second
                ) && member.Name == first.Name && rest.Name == second.Name
                && MatchesVariables(split.Arguments, head, tail) && TryResolveOrdinaryCallTarget(split, out _)
                ? new(
                    match,
                    pair,
                    split,
                    loop,
                    advance,
                    step
                )
                : null;
        }

        private bool TryEmitTaggedCursor(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable n, Erlang.Pattern.Variable limit, Erlang.Pattern.Variable tuple, Erlang.Pattern.Variable input],
                    Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable first, Right: Expr.Variable last },
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.Element } select, Clauses: [
                        { Patterns: [Erlang.Pattern.Literal { Value: Atom one }], Guard: null, Body: var consume },
                        {
                            Patterns: [Erlang.Pattern.Literal { Value: Atom final }], Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.Variable x, Right: Expr.Variable y
                            }, Body: Expr.List { Items: [Expr.Variable whole], Tail: null }
                        },
                        {
                            Patterns: [Erlang.Pattern.Literal { Value: Atom rejected }], Guard: null,
                            Body: Expr.Call { Arguments: [Expr.Literal reason] } thrown
                        },
                        { Patterns: [Erlang.Pattern.Literal { Value: Atom many }], Guard: null, Body: var span }]
                    } choice
                },
                {
                    Patterns: [Erlang.Pattern.Variable count, Erlang.Pattern.Variable size, Erlang.Pattern.Variable unused, var nil],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable cursor, Right:
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable length,
                            Right: Expr.Literal { Value: Integer unit }
                        } plus
                    }, Body: var result
                }]
                || !DistinctBindings(
                    n,
                    limit,
                    tuple,
                    input
                ) || !DistinctBindings(count, size) || !IndependentVariables([unused], count, size)
                || first.Name != n.Name || last.Name != limit.Name || x.Name != n.Name || y.Name != limit.Name || whole.Name != input.Name
                || cursor.Name != count.Name || length.Name != size.Name || !unit.Value.IsOne || !IsEmptyListPattern(nil) || !IsNilExpression(result)
                || !owner.ResolvesErlangBif(select) || !MatchesVariables(select.Arguments, n, tuple) || ReadStackFreeThrow(thrown) is not { } raise
                || !final.Equals(rejected) || one.Equals(many) || one.Equals(final) || many.Equals(final)
                || ReadCursorStep(
                    consume,
                    function.Name,
                    n,
                    limit,
                    tuple,
                    input
                ) is not { Split: null } single
                || ReadCursorStep(
                    span,
                    function.Name,
                    n,
                    limit,
                    tuple,
                    input
                ) is not { Split: { } split, Pair: { } pair } variable
                || !HasOnlyLocalCalls(
                    function,
                    4,
                    (caller, call) => caller == function
                    ? ReferenceEquals(call, single.Loop) || ReferenceEquals(call, variable.Loop)
                    : call.Arguments is [Expr.Literal { Value: Integer start },
                        Expr.Call { Function: AutoImportNames.TupleSize, Arguments: [Expr.Variable a] } measure, Expr.Variable b, _]
                        && start.Value >= 1 && a.Name == b.Name && owner.ResolvesErlangBif(measure)
                ))
            {
                return false;
            }

            var keys = new[] { one, final, many }.OrderBy(tag => tag, Comparer<Atom>.Create(CompareAtoms)).Reverse().ToArray();
            int reject = 0;
            var labels = new Dictionary<Atom, int>();
            foreach (var key in keys)
            {
                labels.Add(key, Label());
                if (key.Equals(final))
                {
                    reject = Label();
                }
            }

            int stop = Label();
            int badPair = Label();
            int badSpan = Label();
            int badHead = Label();
            int unknown = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, stop);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                MaxTupleArity
            );
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: 1);
            owner.EmitCallLine(select, location);
            var previous = CallLocation(select, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, select.Function, 2));
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                1,
                MaxTupleArity
            );
            owner.EmitTypedRegister(2, TupleTypeBits);
            owner.Operand(XRegisterTag, 4);
            EmitAtomMatrixSelection(4, unknown, keys.Reverse().Select(tag => (tag, labels[tag])));
            foreach (var key in keys)
            {
                Mark(labels[key]);
                if (key.Equals(final))
                {
                    owner.Op(ExactEqualTest, LabelTag, reject);
                    owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        1,
                        MaxTupleArity
                    );
                    owner.EmitTypedRegister(
                        1,
                        IntegerTypeBits,
                        1,
                        MaxTupleArity
                    );
                    EmitOwnedRecordHeap(ConsHeapWords, 4);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 0);
                    owner.instructions.WriteByte(BeamEmissionFormat.Return);
                    Mark(reject);
                    owner.EmitConstant(reason.Value, 1);
                    owner.EmitConstant(Nil.Value, 2);
                    owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                    EmitPreparedTail(raise, previous);
                    continue;
                }

                var at = previous;
                Expr.Call loop;
                if (key.Equals(many))
                {
                    owner.EmitNonemptyList(3, badSpan);
                    EmitFrameAllocation(4, 4);
                    EmitFrameInitialization(0, 1);
                    SaveOutgoingX(2, 1);
                    SaveOutgoingX(1, 2);
                    SaveOutgoingX(0, 3);
                    owner.EmitListParts(
                        3,
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    at = EmitBranchCall(split, at);
                    EmitTupleArityGuard(0, 2, badPair);
                    SaveRequestField(0, 0, 0);
                    owner.EmitArithmeticLine(variable.Advance.SourceLine, ref at);
                    owner.Op(GcBifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, variable.Advance.Operator, 2));
                    owner.EmitTypedRegister(
                        3,
                        IntegerTypeBits,
                        1,
                        MaxTupleArity,
                        YRegisterTag
                    );
                    owner.LiteralOperand(variable.Step);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitTuplePart(0, 1, 3);
                    ReloadOutgoingY(1, 2);
                    owner.MoveToX0(XRegisterTag, 1);
                    ReloadOutgoingY(2, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        3
                    );
                    EmitRangeTrim(3, 1);
                    loop = variable.Loop;
                }
                else
                {
                    owner.EmitNonemptyList(3, badHead);
                    EmitFrameAllocation(4, 1);
                    owner.EmitListParts(
                        3,
                        YRegisterTag,
                        0,
                        XRegisterTag,
                        3
                    );
                    owner.EmitArithmeticLine(single.Advance.SourceLine, ref at);
                    EmitProjectionArithmetic(
                        single.Advance,
                        4,
                        () => owner.EmitTypedRegister(
                            0,
                            IntegerTypeBits,
                            1,
                            MaxTupleArity
                        ),
                        () => owner.LiteralOperand(single.Step)
                    );
                    loop = single.Loop;
                }

                EmitBranchCall(loop, at);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }

            Mark(stop);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 3);
            var guard = location;
            owner.EmitArithmeticLine(plus.SourceLine, ref guard);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plus.Operator, 2));
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                MaxTupleArity
            );
            owner.LiteralOperand(unit);
            owner.Operand(XRegisterTag, 4);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: 1);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                1,
                MaxTupleArity + 1
            );
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            EmitTupleFormatFailure(badPair, pair, 0);
            EmitTupleFormatFailure(badSpan, variable.Match, 3);
            EmitTupleFormatFailure(badHead, single.Match, 3);
            Mark(unknown);
            if (CaseSourceLocation(choice) is { } source)
            {
                owner.EmitLine(source);
            }
            owner.Op(CaseEnd, XRegisterTag, 4);

            return true;
        }
    }
}
