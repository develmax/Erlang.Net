using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TupleOptionWrite(
            Atom Key,
            int Slot,
            int? TupleArity,
            Term? Constant
        );

        // The state is a known-width tuple only when every initial call
        // supplies one and every back edge replaces one field in that tuple.
        private bool TryEmitTupleOptionWrites(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 5
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Tuple initial],
                    Body: Expr.Tuple identity
                }
                || !IsEmptyListPattern(empty) || initial.Items.Count < 2 || initial.Items.Count >= FirstReservedXRegister
                || initial.Items.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(initial.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(identity.Items, initial.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var any, var ignored],
                    Body: Expr.Call { Function: AutoImportNames.Throw, Arguments: [var reason] } reject
                }
                || !IsEffectWildcard(any) || !IsEffectWildcard(ignored)
                || !owner.ResolvesErlangBif(reject) || !TryFoldSourceConstant(reason, out var value))
            {
                return false;
            }

            int width = initial.Items.Count;
            var tagged = new List<TupleOptionWrite>();
            TupleOptionWrite? flag = null;
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.List { Items: [var option], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Tuple state],
                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest, Expr.Tuple update] } call
                    } || call.Function != function.Name || tail.Name != rest.Name || IsWildcard(tail)
                    || state.Items.Count != width || update.Items.Count != width
                    || state.Items.Any(p => p is not Erlang.Pattern.Variable)
                    || !DistinctBindings([tail, .. state.Items.Cast<Erlang.Pattern.Variable>().Where(v => !IsWildcard(v))]))
                {
                    return false;
                }

                int changed = -1;
                for (int i = 0; i < width; i++)
                {
                    if (update.Items[i] is Expr.Variable field && field.Name == ((Erlang.Pattern.Variable)state.Items[i]).Name)
                    {
                        continue;
                    }

                    if (changed != -1)
                    {
                        return false;
                    }

                    changed = i;
                }

                if (changed < 0)
                {
                    return false;
                }

                Expr replacement = update.Items[changed];
                if (option is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    if (flag is not null || !TryFoldSourceConstant(replacement, out var constant))
                    {
                        return false;
                    }

                    flag = new TupleOptionWrite(
                        atom,
                        changed,
                        null,
                        constant
                    );
                }
                else if (option is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var payload] }
                    && tagged.All(item => !item.Key.Equals(key)))
                {
                    var scope = state.Items.Cast<Erlang.Pattern.Variable>().Where(v => !IsWildcard(v)).Append(tail);
                    int? arity = null;
                    if (payload is Erlang.Pattern.Tuple group && replacement is Expr.Tuple rebuilt
                        && group.Items.All(p => p is Erlang.Pattern.Variable)
                        && DistinctBindings([.. scope, .. group.Items.Cast<Erlang.Pattern.Variable>()])
                        && MatchesVariables(rebuilt.Items, group.Items.Cast<Erlang.Pattern.Variable>().ToArray()))
                    {
                        arity = group.Items.Count;
                    }
                    else if (payload is not Erlang.Pattern.Variable variable || replacement is not Expr.Variable actual
                        || !DistinctBindings([.. scope, variable]) || actual.Name != variable.Name)
                    {
                        return false;
                    }

                    tagged.Add(new TupleOptionWrite(
                        key,
                        changed,
                        arity,
                        null
                    ));
                }
                else
                {
                    return false;
                }

                edges.Add(call);
            }

            bool seeded = false;
            if (flag is null || tagged.Count < 2 || !HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
                {
                    if (edges.Contains(call))
                    {
                        return true;
                    }

                    seeded = true;

                    return call.Arguments[1] is Expr.Tuple tuple && tuple.Items.Count == width
                        || call.Arguments[1] is Expr.Literal { Value: TupleTerm literal } && literal.Items.Count == width;
                }
            ) || !seeded)
            {
                return false;
            }

            int entry = entries[(function.Name, function.Arity)];
            var choices = tagged.OrderByDescending(item => item.Key, AtomDispatchOrder)
                .Select(item => (Option: item, Target: Label())).ToArray();
            int untagged = Label();
            int done = Label();
            int invalid = Label();
            owner.Op(IsNonemptyList, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, untagged);
            owner.Operand(XRegisterTag, 2);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitTuplePart(2, 1, 2);
            EmitAtomMatrixSelection(3, invalid, choices.Reverse().Select(choice => (choice.Option.Key, choice.Target)));
            foreach (var choice in choices)
            {
                Mark(choice.Target);
                if (choice.Option.TupleArity is int size)
                {
                    owner.EmitTupleCheck(2, size, invalid);
                }

                Replace(choice.Option);
            }

            Mark(untagged);
            owner.EmitAtomTest(2, flag.Key.Name, invalid);
            Replace(flag);
            Mark(done);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            if (ReadStackFreeThrow(reject, requireCallerHandler: true) is { } raise)
            {
                EmitLiteralRejection((raise, value), location);
            }
            else
            {
                owner.EmitConstant(value, 0);
                EmitRegisterTailTarget(reject with { Module = ErlangModuleNames.Module }, 1, location);
            }

            return true;

            void Replace(TupleOptionWrite write)
            {
                int next = write.Constant is null ? 3 : 2;
                EmitOwnedRecordHeap(width + 1, next);
                var registers = new int[width];
                int last = write.Slot == width - 1 ? width - 2 : width - 1;
                for (int i = 0; i < width; i++)
                {
                    if (i != write.Slot)
                    {
                        registers[i] = i == last ? 1 : next++;
                        owner.EmitTuplePart(1, i, registers[i]);
                    }
                }

                owner.EmitTupleHeader(XRegisterTag, width, 1);
                for (int i = 0; i < width; i++)
                {
                    if (i == write.Slot && write.Constant is { } constant)
                    {
                        owner.LiteralOperand(constant);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, i == write.Slot ? 2 : registers[i]);
                    }
                }

                EmitTailLocal(entry, function.Arity, null);
            }
        }

        private sealed record PairedOptions(Atom Tag, int Width, Expr.Binary Append);

        private PairedOptions? ReadPairedOptions(IReadOnlyList<Clause> rows)
        {
            if (rows is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        AliasPattern alias]
                    }, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                    Body: Expr.Tuple { Items: [Expr.Variable kept, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail }] }
                },
                {
                    Guard: var listTest, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom listKey },
                        Erlang.Pattern.Variable list]
                    }, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d] }],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Variable passed, Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.Variable prefix, Right: Expr.Variable suffix
                        } append]
                    }
                },
                {
                    Guard: var intTest, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom intKey },
                        Erlang.Pattern.Variable number]
                    }, Erlang.Pattern.Tuple { Items: [var skip, Erlang.Pattern.Variable e] }],
                    Body: Expr.Tuple replace
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable ignored, AliasPattern pair], Body: Expr.Variable original }]
                || !TryReadPatternAlias(alias, out var value, out var pattern) || pattern is not Erlang.Pattern.Tuple tuple
                || tuple.Items.Count == 0 || !tuple.Items.All(IsWildcard) || !DistinctBindings(value, a, b)
                || kept.Name != a.Name || item.Name != value.Name || tail.Name != b.Name || !tag.Equals(listKey) || !tag.Equals(intKey)
                || !DistinctBindings(list, c, d) || !IsUnaryEntryTest(listTest, AutoImportNames.IsList, list)
                || c.Name != passed.Name || d.Name != suffix.Name || prefix.Name != list.Name
                || !IsWildcard(skip) || !DistinctBindings(number, e) || !IsUnaryEntryTest(intTest, AutoImportNames.IsInteger, number)
                || !MatchesVariables(replace.Items, number, e) || !TryReadPatternAlias(pair, out var acc, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items.Count: 2 } state || !state.Items.All(IsWildcard)
                || ignored.Name == acc.Name || IsWildcard(acc) || acc.Name != original.Name)
                return null;

            return new(tag, tuple.Items.Count, append);
        }

        private bool TryEmitPairedOptions(FunctionDefinition function, int failure)
        {
            if (ReadPairedOptions(function.Clauses) is not { } plan)
                return false;

            int scalar = Label();
            int integer = Label();
            int fallback = Label();
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                fallback
            );
            owner.EmitTuplePart(0, 1, 2);
            EmitTupleArityGuard(2, plan.Width, scalar);
            CheckState(scalar);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 3);
            owner.EmitTuplePart(1, 0, 0);
            owner.EmitTuplePart(1, 1, 1);
            EmitFormatCons(
                XRegisterTag,
                2,
                XRegisterTag,
                1,
                1
            );
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            Mark(scalar);
            CheckState(fallback);
            owner.EmitTuplePart(1, 1, 3);
            EmitProjectionTest(IsList, 2, integer);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            var at = location;
            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            Call(ErlangModuleNames.Module, plan.Append.Operator, 2);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            Mark(integer);
            EmitProjectionTest(IsInteger, 2, fallback);
            EmitOwnedRecordHeap(3, 4);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 2), (XRegisterTag, 3));
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(fallback);
            EmitTupleArityGuard(1, 2, failure);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            void CheckState(int wrongArity)
            {
                // A non-tuple can never match the accumulator. A tuple of a
                // different arity still participates in the next row.
                EmitProjectionTest(IsTuple, 1, failure);
                owner.Op(TestArity, LabelTag, wrongArity);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }
        }

        private bool TryEmitProjectedFoldRecord(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, GuardFailure: null, CaptureCount: 0 }
                || function.IsInlineFailure || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (function.Arity == 2)
                return TryEmitPairedOptions(function, failure);

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound,
                            Value: Expr.Call { Arguments: [Expr.FunctionReference reference, var seed, Expr.Variable input] } call
                        },
                    var built]
                    }
                }]
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [var left, var right] }
                || ReadRowPayload(left) is not
                {
                    Extra: null, Pattern: Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }
                } key
                || ReadEventRecord(right) is not { Alias: null, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(input.Name, out int field)
                || !DistinctBindings(
                    whole,
                    a,
                    b,
                    bound,
                    new Erlang.Pattern.Variable(input.Name)
                )
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || !TryFoldSourceConstant(seed, out var initial) || !TryResolveOrdinaryCallTarget(call, out _)
                || ReadFoldTuple(built) is not
                {
                    Items: [Expr.Literal { Value: Atom tag }, Expr.Variable x, Expr.Variable y,
                    Expr.Variable original, Expr.Variable result, ..]
                } tuple
                || x.Name != a.Name || y.Name != b.Name || original.Name != whole.Name || bound.Name != result.Name)
                return false;

            var defaults = new List<Term>();
            foreach (var item in tuple.Items.Skip(5))
            {
                if (!TryFoldSourceConstant(item, out var value))
                    return false;

                defaults.Add(value);
            }

            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            EmitDetailRecordTest(
                1,
                key.Width,
                key.Tag,
                failure
            );
            owner.EmitTuplePart(1, key.Index, 1);
            EmitTupleArityGuard(1, 2, failure);
            owner.EmitTuplePart(0, 1, 2);
            EmitDetailRecordTest(
                2,
                row.Count,
                row.Tag,
                failure
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 3, 1);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitDeclaredFunctionReference(reference, entry, 0);
            owner.EmitTuplePart(2, field, 2);
            owner.EmitConstant(initial, 1);
            EmitBranchCall(call, location);
            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                1,
                2,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            foreach (var value in defaults)
                owner.LiteralOperand(value);

            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
