using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitShiftedPairResult(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity < 3 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call produce },
                            Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call consume },
                            Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }
                        ]
                    }
                } row
                ] || !HasUnconditionalParameters(row) || !DistinctBindings(first, second)
                    || first.Name != left.Name || second.Name != right.Name || consume.Arguments.Count != 3
                    || consume.Arguments.Any(operand => operand is not Expr.Variable)
                    || !TryResolveOrdinaryCallTarget(consume, out var module))
            {
                return false;
            }

            var parameters = row.Patterns.OfType<Erlang.Pattern.Variable>().ToArray();
            if (parameters.Length != function.Arity || !DistinctBindings(parameters)
                || parameters.Any(parameter => parameter.Name == first.Name || parameter.Name == second.Name)
                || ReadEntryCall(produce, parameters.Select(parameter => parameter.Name).ToArray()) is not { } start
                || consume.Arguments.Select(arg => Array.FindIndex(parameters, parameter => parameter.Name == ((Expr.Variable)arg).Name)).ToArray() is not [var a, var b, var c]
                || a < 0 || a >= b || b >= c)
            {
                return false;
            }

            // The oldest two inputs occupy the high end of the frame. Park
            // the first argument in the spare X register to release its slot
            // before trimming the rest of the argument vector.
            EmitFrameAllocation(function.Arity, 3);
            SaveOutgoingX(c, 0);
            SaveOutgoingX(b, 1);
            SaveOutgoingX(a, 2);
            EmitEntryCall(start);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 3);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(0, 2);
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(consume with { Module = module }, CallLocation(produce, location));
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitCheckedBooleanOption(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: Expr.Call { Arguments.Count: 0 } defaultValue },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }],
                        Tail: null
                    }],
                    Body: Expr.Case { Value: Expr.Variable test } choice
                }
            ] || !IsEmptyListPattern(nil) || IsWildcard(value) || test.Name != value.Name
                || !ReadBooleanBranches(choice, out var positive, out var negative)
                || positive is not Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                || negative is not Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                || !TryResolveOrdinaryCallTarget(defaultValue, out var module))
            {
                return false;
            }

            bool lists = !owner.IsDeclaredNative((function.Name, 1)) && HasOnlyLocalCalls(
                function,
                1,
                (caller, invocation) =>
                invocation.Arguments is [Expr.Variable argument] && caller.Clauses.Any(row => row.Guard is Expr.Call guard
                    && IsListGuard(guard, argument.Name) && row.Patterns.Any(pattern => pattern is Erlang.Pattern.Variable parameter && parameter.Name == argument.Name)
                    && HasUnshadowedInvocation(row, invocation))
            );
            int info = owner.nextLabel - 2;
            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                info,
                XRegisterTag,
                1,
                tag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, info);
            owner.EmitTuplePart(1, 1, 0);
            owner.Op(IsBoolean, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(empty);
            if (!lists)
            {
                owner.EmitNilTest(XRegisterTag, 0, info);
            }

            EmitRegisterTailTarget(defaultValue with { Module = module }, 0, location);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private sealed record GroundBranch(int[] Key, Func<int, Action> Prepare);
        private sealed record AppendedFailure(
            Expr.Call Reject,
            Term? Outer,
            Term Inner,
            Expr.Binary Append,
            Term Prefix
        );

        private AppendedFailure? ReadAppendedFailure(Expr expression)
        {
            if (expression is Expr.Call
                {
                    Function: AutoImportNames.Throw or AutoImportNames.Error or AutoImportNames.Exit,
                    DynamicRemote: false, Arguments: [Expr.Tuple
                    {
                        Items: [
                        Expr.Literal tag, Expr.Binary { Operator: ErlangOperators.Append } concat
                    ]
                    }]
                } direct
                && owner.ResolvesErlangBif(direct) && AttributeLiteral.TryNormalizeConstant(concat.Left, out var first))
            {
                return new(
                    direct,
                    null,
                    tag.Value,
                    concat,
                    first
                );
            }

            return expression is Expr.Call
            {
                Function: AutoImportNames.Throw or AutoImportNames.Error or AutoImportNames.Exit,
                DynamicRemote: false, Arguments: [Expr.Tuple
                {
                    Items: [
                    Expr.Literal outer, Expr.Tuple
                    {
                        Items: [
                        Expr.Literal inner, Expr.Binary { Operator: ErlangOperators.Append } append
                    ]
                    }
                ]
                }]
            } reject && owner.ResolvesErlangBif(reject) && AttributeLiteral.TryNormalizeConstant(append.Left, out var prefix)
                ? new(
                    reject,
                    outer.Value,
                    inner.Value,
                    append,
                    prefix
                ) : null;
        }

        private void EmitAppendedFailure(AppendedFailure failure, BeamSourceLocation previous)
        {
            owner.EmitConstant(failure.Prefix, 0);
            owner.EmitArithmeticLine(failure.Append.SourceLine, ref previous);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            if (failure.Outer is null)
            {
                var raise = ReadStackFreeThrow(failure.Reject);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, raise is null ? 0 : 1);
                owner.LiteralOperand(failure.Inner);
                owner.Operand(XRegisterTag, 0);
                if (raise is not null)
                {
                    owner.EmitConstant(Nil.Value, 2);
                    owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                }
                EmitPreparedFrameTail(new EntryCall(
                    raise ?? failure.Reject,
                    ErlangModuleNames.Module,
                    [],
                    []
                ), previous, 0);

                return;
            }

            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(failure.Inner);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(failure.Outer);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                failure.Reject,
                ErlangModuleNames.Module,
                [],
                []
            ), previous, 0);
        }

        private static bool CanSplitPrefix(IReadOnlyList<GroundBranch> branches, int[] key) =>
            key.Length > 0 && branches.All(branch => !branch.Key.AsSpan().StartsWith(key) && !key.AsSpan().StartsWith(branch.Key));

        private Action PlanGroundChoice(
            IReadOnlyList<GroundBranch> branches,
            int input,
            int head,
            Func<int> fallback,
            Action? afterTest = null,
            int inputTag = XRegisterTag
        )
        {
            int tail = head + 1;
            if (branches is [var leaf])
            {
                var emit = leaf.Prepare(head);

                return () =>
                {
                    owner.Op(leaf.Key.Length == 0 ? IsNil : ExactEqualTest, LabelTag, fallback());
                    owner.Operand(inputTag, input);
                    if (leaf.Key.Length != 0)
                    {
                        owner.LiteralOperand(Term.List(leaf.Key.Select(value => (Term)Term.I(value)).ToArray()));
                    }
                    emit();
                };
            }

            var groups = branches.GroupBy(branch => branch.Key[0]).OrderByDescending(group => group.Key).ToArray();
            var parts = groups.Select(group =>
            {
                int target = groups.Length == 1 ? 0 : Label();
                var rest = group.Select(branch => branch with { Key = branch.Key[1..] }).ToArray();

                return (group.Key, Target: target, Emit: PlanGroundChoice(
                    rest,
                    tail,
                    head,
                    fallback
                ));
            }).ToArray();

            return () =>
            {
                owner.Op(IsNonemptyList, LabelTag, fallback());
                owner.Operand(inputTag, input);
                afterTest?.Invoke();
                owner.Op(GetList, inputTag, input);
                owner.Operand(XRegisterTag, head);
                owner.Operand(XRegisterTag, tail);
                if (groups.Length == 1)
                {
                    owner.Op(ExactEqualTest, LabelTag, fallback());
                    owner.Operand(XRegisterTag, head);
                    owner.LiteralOperand(Term.I(parts[0].Key));
                    parts[0].Emit();

                    return;
                }
                owner.Op(SelectValue, XRegisterTag, head);
                owner.Operand(LabelTag, fallback());
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, parts.Length * 2);
                foreach (var part in parts.Reverse())
                {
                    owner.LiteralOperand(Term.I(part.Key));
                    owner.Operand(LabelTag, part.Target);
                }
                foreach (var part in parts)
                {
                    Mark(part.Target);
                    part.Emit();
                }
            };
        }

        private bool TryEmitGroundSuffixFailure(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable option],
                    Body: Expr.Case { Value: Expr.Variable key, Clauses: [_, _, .., { Guard: null, Patterns: [var otherwise], Body: var failure }] } choice
                }
            ] || !DistinctBindings(input, option) || input.Name != key.Name || !IsEffectWildcard(otherwise)
                || ReadAppendedFailure(failure) is not { Append.Right: Expr.Variable suffix } rejected || suffix.Name != input.Name)
            {
                return false;
            }

            int fallback = 0;
            var branches = new List<GroundBranch>();
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not { Patterns: [var pattern], Body: Expr.Literal result }
                    || ReadGroundIntegerList(pattern) is not { } text || !CanSplitPrefix(branches, text))
                {
                    return false;
                }

                Term? test = null;
                if (row.Guard is not null)
                {
                    if (row.Guard is not Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable argument, Right: Expr.Literal expected
                        } || argument.Name != option.Name)
                    {
                        return false;
                    }
                    test = expected.Value;
                }

                branches.Add(new(
                    text,
                    _ => () =>
                {
                    if (test is not null)
                    {
                        owner.Op(ExactEqualTest, LabelTag, fallback);
                        owner.Operand(XRegisterTag, 1);
                        owner.LiteralOperand(test);
                    }
                    owner.EmitConstant(result.Value, 0);
                    owner.instructions.WriteByte(Return);
                }
                ));
            }

            var select = PlanGroundChoice(
                branches,
                0,
                2,
                () => fallback
            );
            fallback = Label();
            select();
            Mark(fallback);
            EmitFrameAllocation(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitAppendedFailure(rejected, location);

            return true;
        }

        private sealed record MeasuredPair(
            Atom Kind,
            Term Expected,
            Expr.Call Size,
            Expr.Call Format,
            string? Formatter,
            Expr.Call Recur,
            PairMeasurementSource? Source = null
        );

        private sealed record PairMeasurementSource(
            Expr.Case Choice,
            Expr.RecordAccess Projection,
            Atom Success,
            Atom Failure,
            Expr.Call Skip
        );

        private MeasuredPair? ReadGroundRecordMeasurement(
            FunctionDefinition function,
            Expr.Case nested,
            Erlang.Pattern.Variable mode,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable value,
            Erlang.Pattern.Variable rest
        )
        {
            var scope = new HashSet<string>(StringComparer.Ordinal) { mode.Name, input.Name, key.Name, value.Name, rest.Name };
            if (nested is not
                {
                    Value: Expr.Variable selector, Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom kind }],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable requested, Right: var expected
                        },
                        Body: Expr.Case choice
                    },
                    { Guard: null, Patterns: [var fallback] }
                    ]
                }
                || !IsEffectWildcard(fallback) || selector.Name != mode.Name || requested.Name != value.Name
                || !AttributeLiteral.TryNormalizeConstant(expected, out var literal)
                || ReadPairInspection(choice, scope) is not
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable formatted,
                            Value: Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable record } field] } convert
                        },
                            Expr.List
                        {
                            Items: [Expr.Tuple { Items: [Expr.Variable name, Expr.Variable payload] }],
                            Tail: Expr.Call recur
                        }
                        ]
                    },
                    Otherwise:
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failed }, var ignored] }],
                        Body: Expr.Call skip
                    }
                } pair
                || !MatchesVariables(pair.Read.Arguments, input) || !BindOnce(scope, formatted)
                || field.Index <= 0 || field.Index >= field.Arity || record.Name != pair.Value.Name
                || !TryResolveOrdinaryCallTarget(convert, out var target)
                || name.Name != key.Name || payload.Name != formatted.Name || !IsEffectWildcard(ignored)
                || failed.Equals(pair.Tag) || !Repeats(recur) || !Repeats(skip))
            {
                return null;
            }

            return new(
                kind,
                literal,
                pair.Read,
                convert,
                target,
                recur,
                new(
                    choice,
                    field,
                    pair.Tag,
                    failed,
                    skip
                )
            );

            bool Repeats(Expr.Call call) => call.Function == function.Name && HasOrdinaryClosedTryTarget(call)
                && MatchesVariables(
                    call.Arguments,
                    mode,
                    input,
                    rest
                );
        }

        private void EmitGroundMeasurement(
            MeasuredPair special,
            PairMeasurementSource source,
            int normal,
            List<Action> errors
        )
        {
            int success = Label();
            int failed = Label();
            int invalid = Label();
            int malformed = Label();
            EmitFrameAllocation(5, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(special.Size, location);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, invalid,
                new[] { (source.Success, success), (source.Failure, failed) }.OrderBy(item => item.Item1, AtomDispatchOrder));
            Mark(success);
            owner.EmitTuplePart(0, 1, 0);
            var field = source.Projection;
            owner.EmitRecordTest(
                malformed,
                XRegisterTag,
                0,
                Term.A(field.Name),
                field.Arity
            );
            owner.EmitTuplePart(0, field.Index, 0);
            var converted = EmitBranchCall(special.Format with { Module = special.Formatter }, at);
            EmitMeasuredContinuation(special, converted);

            Mark(failed);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(special.Kind, 0);
            EmitPreparedFrameTail(new EntryCall(
                source.Skip,
                null,
                [],
                []
            ), at, 3);
            Mark(normal);

            errors.Add(() => EmitProjectionRecordError(field, 0, malformed));
            errors.Add(() =>
            {
                Mark(invalid);
                EmitCaseEnd(CaseSourceLocation(source.Choice));
            });
        }

        private void EmitMeasuredContinuation(MeasuredPair special, BeamSourceLocation previous)
        {
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            owner.EmitConstant(special.Kind, 0);
            EmitBranchCall(special.Recur, previous);
            EmitDelayedPairCons();
        }

        private sealed record GroundPairColumn(
            int[] Text,
            Expr.Call Forward,
            Term Minimum,
            Term Maximum,
            MeasuredPair? Special
        );

        private GroundPairColumn[]? ReadGroundPairColumns(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable mode, Erlang.Pattern.Variable input,
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }],
                        Tail: Erlang.Pattern.Variable rest
                    }
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selector,
                        Clauses: [_, _, .., { Guard: null, Patterns: [var any], Body: Expr.Call { Module: null, DynamicRemote: false } skip }]
                    } choice
                },
                { Guard: null, Patterns: [var a, var b, var empty], Body: var nil }
            ] || !DistinctBindings(
                mode,
                input,
                key,
                value,
                rest
            ) || !IsEmptyListPattern(empty) || !IsNilExpression(nil)
                || a is not Erlang.Pattern.Variable pa || b is not Erlang.Pattern.Variable pb
                || !IsEffectWildcard(a) && pa.Name == pb.Name
                || key.Name != selector.Name || !IsEffectWildcard(any) || skip.Function != function.Name
                || !MatchesVariables(
                    skip.Arguments,
                    mode,
                    input,
                    rest
                ))
            {
                return null;
            }

            var columns = new List<GroundPairColumn>();
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [var pattern] } || ReadGroundIntegerList(pattern) is not { Length: > 0 } text
                    || columns.Any(column => column.Text.AsSpan().StartsWith(text) || text.AsSpan().StartsWith(column.Text)))
                {
                    return null;
                }

                MeasuredPair? special = null;
                Expr simple = row.Body;
                if (simple is Expr.Case measurement
                    && ReadGroundRecordMeasurement(
                        function,
                        measurement,
                        mode,
                        input,
                        key,
                        value,
                        rest
                    ) is { } projection)
                {
                    special = projection;
                    simple = measurement.Clauses[1].Body;
                }
                else if (simple is Expr.Case nested)
                {
                    if (nested is not
                        {
                            Value: Expr.Variable lengthMode,
                            Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Literal { Value: Atom kind }],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable requested, Right: var expected },
                                    Right: Expr.Call isBinary
                                },
                                Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable bound,
                                        Value: Expr.Call { Arguments: [Expr.Call size] } format
                                    },
                                        Expr.List
                                    {
                                        Items: [Expr.Tuple { Items: [Expr.Variable useKey, Expr.Variable useValue] }],
                                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                                    }
                                    ]
                                }
                            },
                            { Guard: null, Patterns: [var defaultRow], Body: var other }
                            ]
                        } || !IsEffectWildcard(defaultRow) || lengthMode.Name != mode.Name || requested.Name != value.Name
                        || !AttributeLiteral.TryNormalizeConstant(expected, out var literal)
                        || !IsDirectStateBif(isBinary, AutoImportNames.IsBinary, input.Name)
                        || !IsDirectStateBif(size, AutoImportNames.ByteSize, input.Name)
                        || !TryResolveOrdinaryCallTarget(format, out var target) || recur.Function != function.Name
                        || !DistinctBindings(
                            mode,
                            input,
                            key,
                            value,
                            rest,
                            bound
                        )
                        || useKey.Name != key.Name || useValue.Name != bound.Name
                        || !MatchesVariables(
                            recur.Arguments,
                            mode,
                            input,
                            rest
                        ))
                    {
                        return null;
                    }

                    special = new(
                        kind,
                        literal,
                        size,
                        format,
                        target,
                        recur
                    );
                    simple = other;
                }

                if (simple is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [_, _, _, _, _, var min, var max] } forward
                    || !entries.ContainsKey((forward.Function, 7))
                    || !MatchesVariables(
                        forward.Arguments.Take(5).ToArray(),
                        mode,
                        input,
                        key,
                        value,
                        rest
                    )
                    || !AttributeLiteral.TryNormalizeConstant(min, out var minimum)
                    || !AttributeLiteral.TryNormalizeConstant(max, out var maximum))
                {
                    return null;
                }

                columns.Add(new(
                    text,
                    forward,
                    minimum,
                    maximum,
                    special
                ));
            }

            return columns.ToArray();
        }

        private void EmitDelayedPairCons()
        {
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
        }

        private bool TryEmitGroundPairColumns(FunctionDefinition function)
        {
            if (ReadGroundPairColumns(function) is not { } columns)
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int skip = 0;
            var errors = new List<Action>();
            var branches = columns.Select(column => new GroundBranch(
                column.Text,
                _ =>
            {
                int normal = column.Special is null ? 0 : Label();

                return () =>
                {
                    if (column.Special is { } special)
                    {
                        owner.EmitAtomTest(0, special.Kind.Name, normal);
                        owner.Op(ExactEqualTest, LabelTag, normal);
                        owner.Operand(XRegisterTag, 3);
                        owner.LiteralOperand(special.Expected);
                        if (special.Source is { } source)
                        {
                            EmitGroundMeasurement(
                                special,
                                source,
                                normal,
                                errors
                            );
                        }
                        else
                        {
                            owner.Op(IsBinary, LabelTag, normal);
                            owner.Operand(XRegisterTag, 1);
                            EmitFrameAllocation(5, 3);
                            SaveOutgoingX(2, 0);
                            SaveOutgoingX(4, 1);
                            SaveOutgoingX(1, 2);
                            EmitStateByteSize(
                                special.Size,
                                1,
                                2,
                                0
                            );
                            var previous = EmitBranchCall(special.Format with { Module = special.Formatter }, CallLocation(special.Size, location));
                            EmitMeasuredContinuation(special, previous);
                            Mark(normal);
                        }
                    }

                    owner.EmitConstant(column.Maximum, 6);
                    owner.EmitConstant(column.Minimum, 5);
                    EmitRegisterTailTarget(column.Forward, 7, location);
                };
            }
            )).ToArray();

            var select = PlanGroundChoice(
                branches,
                2,
                5,
                () => skip,
                () => owner.EmitTuplePart(3, 1, 3)
            );
            skip = Label();
            int empty = Label();
            owner.EmitNonemptyList(2, empty);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleArityGuard(3, 2, info);
            owner.EmitTuplePart(3, 0, 2);
            select();
            Mark(skip);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, entries[(function.Name, 3)]);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 2, info);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(Return);

            foreach (var error in errors)
            {
                error();
            }

            return true;
        }
    }
}
