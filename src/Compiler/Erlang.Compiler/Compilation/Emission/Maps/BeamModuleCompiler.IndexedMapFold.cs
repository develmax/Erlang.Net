using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIndexedMapFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var empty], Tail: Erlang.Pattern.Variable t1 },
                    Erlang.Pattern.Variable i1, Erlang.Pattern.Variable m1],
                    Body: Expr.Call { Arguments: [Expr.Variable a, Expr.Binary step, Expr.Variable b] } skip
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                        }], Tail: Erlang.Pattern.Variable t2
                    },
                    Erlang.Pattern.Variable i2, Erlang.Pattern.Variable m2],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable c, Expr.Variable d, Expr.Map
                        {
                            Base: Expr.Variable baseMap, Fields: [
                            {
                                Exact: false, Key: Expr.Literal fixedKey,
                                Value: Expr.Call special
                            }]
                        }]
                    } preserve
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable t3 },
                    Erlang.Pattern.Variable i3, Erlang.Pattern.Variable m3],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable e, Expr.Binary advance, Expr.Map
                        {
                            Base: Expr.Variable current, Fields: [
                                {
                                    Exact: false, Key: Expr.Variable index,
                                    Value: Expr.Call normal
                                }]
                        }]
                    } put
                },
                { Guard: null, Patterns: [var nil, var any, Erlang.Pattern.Variable acc], Body: Expr.Variable answer }]
                || !IsEmptyListPattern(empty) || !IsEmptyListPattern(nil) || !IsWildcard(any)
                || !DistinctBindings(t1, i1, m1) || !DistinctBindings(
                    field,
                    t2,
                    i2,
                    m2
                ) || !DistinctBindings(
                    item,
                    t3,
                    i3,
                    m3
                )
                || IsWildcard(acc) || answer.Name != acc.Name || a.Name != t1.Name || b.Name != m1.Name
                || c.Name != t2.Name || d.Name != i2.Name || baseMap.Name != m2.Name || e.Name != t3.Name
                || current.Name != m3.Name || index.Name != i3.Name
                || !Increments(step, i1) || !Increments(advance, i3)
                || !MatchesVariables(special.Arguments, field) || !HasOrdinaryClosedTryTarget(special)
                || !MatchesVariables(normal.Arguments, item) || !HasOrdinaryClosedTryTarget(normal)
                || !Recursive(skip) || !Recursive(preserve) || !Recursive(put)
                || !HasOnlyLocalCalls(
                    function,
                    3,
                    (caller, call) =>
                    ReferenceEquals(skip, call) || ReferenceEquals(preserve, call) || ReferenceEquals(put, call)
                    || Seed(caller, call, tag)
                ))
            {
                return false;
            }

            int scalar = Label();
            int nonempty = Label();
            int done = Label();
            int types = AtomTypeBits | (ProperListTypeBits & ~ConsTypeBits) | MatchableTypeBits;
            EmitProjectList(
                0,
                3,
                0,
                done
            );
            owner.Op(IsTuple, LabelTag, scalar);
            owner.EmitTypedRegister(3, types | TupleTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTuplePart(3, 1, 0);
            var at = EmitBranchCall(special, location);
            Update(
                preserve,
                3,
                1,
                2,
                () => owner.LiteralOperand(fixedKey.Value),
                at
            );
            Mark(scalar);
            owner.Op(IsNil, LabelTag, nonempty);
            owner.EmitTypedRegister(3, types, unit: BitSyntaxDefaults.BinaryUnit);
            EmitPreparedTail(skip, Increment(step, 3, 1));
            Mark(nonempty);
            var previous = Increment(advance, 4, 4);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.MoveToX0(XRegisterTag, 3);
            var next = EmitBranchCall(normal, previous);
            Update(
                put,
                4,
                2,
                1,
                () => owner.Operand(YRegisterTag, 3),
                next
            );
            Mark(done);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;

            bool Recursive(Expr.Call call) => call.Function == function.Name && HasOrdinaryClosedTryTarget(call);

            static bool Increments(Expr.Binary op, Erlang.Pattern.Variable operand) =>
                op is { Operator: ErlangOperators.Plus, Left: Expr.Variable input, Right: Expr.Literal { Value: Integer { Value.IsOne: true } } }
                && input.Name == operand.Name;

            bool Seed(FunctionDefinition caller, Expr.Call call, Atom key)
            {
                if (call.Arguments is not [var input, Expr.Literal { Value: Integer { Value.IsOne: true } }, var seed]
                    || !TryFoldSourceConstant(seed, out var map) || map is not MapTerm)
                {
                    return false;
                }

                if (input is not Expr.Variable name)
                {
                    return ProveIndexedRows(input, key);
                }

                return caller.Clauses.Any(row => row.Body is Expr.Sequence
                {
                    Items: [..,
                    Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var rows }, var finish]
                }
                    && ReferenceEquals(finish, call) && result.Name == name.Name && ProveIndexedRows(rows, key));
            }

            BeamSourceLocation Increment(Expr.Binary op, int live, int dest)
            {
                int line = op.PreprocessorLine > 0 ? op.PreprocessorLine : op.SourceLine;
                var source = line > 0 ? new BeamSourceLocation(op.PreprocessorFile ?? location.File, line) : location;
                owner.EmitLine(source);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2));
                owner.EmitTypedRegister(1, IntegerTypeBits, lower: 1);
                owner.LiteralOperand(((Expr.Literal)op.Right).Value);
                owner.Operand(XRegisterTag, dest);

                return source;
            }

            void Update(
                Expr.Call loop,
                int frame,
                int mapSlot,
                int number,
                Action writeKey,
                BeamSourceLocation source
            )
            {
                owner.Op(PutMapAssoc, LabelTag, 0);
                owner.Operand(YRegisterTag, mapSlot);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                writeKey();
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(number, 1);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(loop, frame, source);
            }
        }

        // The recursive walk is allowed to consume the tail without a
        // proper-list check only when every seed and every producer proves it.
        // Track the sole possible pair tag separately from scalar elements.
        private bool ProveIndexedRows(Expr root, Atom tag)
        {
            const int MaxProofSteps = 4096;
            int remaining = MaxProofSteps;
            var direct = new HashSet<Expr.Case>(ReferenceEqualityComparer.Instance);

            return Prove(
                root,
                new(StringComparer.Ordinal),
                true,
                null
            );

            bool Prove(
                Expr expression,
                Dictionary<string, Func<bool, Atom?, bool>> scope,
                bool list,
                Atom? excluded
            )
            {
                if (--remaining < 0)
                {
                    return false;
                }

                switch (expression)
                {
                    case Expr.Variable variable:
                        return scope.TryGetValue(variable.Name, out var proof) && proof(list, excluded);
                    case Expr.List items when list:
                        return items.Items.All(item => Prove(
                            item,
                            scope,
                            false,
                            null
                        ))
                            && (items.Tail is null || Prove(
                                items.Tail,
                                scope,
                                true,
                                null
                            ));
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, _] } when !list:
                        return key.Equals(tag) || key.Equals(excluded);
                    case Expr.Sequence sequence:
                        var current = new Dictionary<string, Func<bool, Atom?, bool>>(scope);
                        foreach (var item in sequence.Items.SkipLast(1))
                        {
                            if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var value })
                            {
                                return false;
                            }

                            var prior = new Dictionary<string, Func<bool, Atom?, bool>>(current);
                            current[name.Name] = (many, skip) => Prove(
                                value,
                                prior,
                                many,
                                skip
                            );
                        }

                        return Prove(
                            sequence.Items[^1],
                            current,
                            list,
                            excluded
                        );
                    case Expr.Case choice:
                        Atom? covered = null;
                        foreach (var row in choice.Clauses)
                        {
                            if (row.Patterns is [Erlang.Pattern.Variable id] && row.Body is Expr.Variable result
                                && id.Name == result.Name && !IsWildcard(id))
                            {
                                if (!Prove(
                                    choice.Value,
                                    scope,
                                    list,
                                    covered
                                ))
                                {
                                    return false;
                                }
                            }
                            else if (!Prove(
                                row.Body,
                                scope,
                                list,
                                excluded
                            ))
                            {
                                return false;
                            }

                            if (row is
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                    Erlang.Pattern.Literal { Value: Atom head }, Erlang.Pattern.Variable field]
                                    }]
                                }
                                && (IsWildcard(field) || direct.Contains(choice) && !scope.ContainsKey(field.Name)))
                            {
                                covered = head;
                            }
                        }

                        return true;
                    case Expr.If branch:
                        return branch.Clauses.All(row => Prove(
                            row.Body,
                            scope,
                            list,
                            excluded
                        ));
                    case Expr.Try guarded when guarded.Clauses.Count != 0:
                        return guarded.Clauses.Concat(guarded.Catches).All(row => Prove(
                            row.Body,
                            scope,
                            list,
                            excluded
                        ));
                    case Expr.Call call when HasOrdinaryClosedTryTarget(call):
                        var callee = localFunctions[(call.Function, call.Arguments.Count)];
                        foreach (var row in callee.Clauses)
                        {
                            var bindings = new Dictionary<string, Func<bool, Atom?, bool>>(StringComparer.Ordinal);
                            for (int i = 0; i < row.Patterns.Count; i++)
                            {
                                if (row.Patterns[i] is Erlang.Pattern.Variable parameter && !IsWildcard(parameter))
                                {
                                    var arg = call.Arguments[i];
                                    bindings[parameter.Name] = (many, skip) => Prove(
                                        arg,
                                        scope,
                                        many,
                                        skip
                                    );
                                }
                            }

                            if (row.Body is Expr.Case entry && row.Patterns.All(p => p is Erlang.Pattern.Variable)
                                && entry.Value is Expr.Call simple && simple.Arguments.All(arg => arg is Expr.Variable))
                            {
                                direct.Add(entry);
                            }

                            if (row.Body is Expr.Case dispatch && row.Patterns is [Erlang.Pattern.Variable parameterName]
                                && call.Arguments is [Expr.Fun { SelfName: null, Clauses: [{ Patterns: [], Guard: null } lambda] }])
                            {
                                foreach (var arm in dispatch.Clauses)
                                {
                                    if (arm.Body is Expr.Apply { Arguments: [], Function: Expr.Variable callback }
                                        && parameterName.Name == callback.Name && !IsWildcard(parameterName))
                                    {
                                        if (!Prove(
                                            lambda.Body,
                                            scope,
                                            list,
                                            excluded
                                        ))
                                        {
                                            return false;
                                        }
                                    }
                                    else if (!Prove(
                                        arm.Body,
                                        bindings,
                                        list,
                                        excluded
                                    ))
                                    {
                                        return false;
                                    }
                                }
                            }
                            else if (!Prove(
                                row.Body,
                                bindings,
                                list,
                                excluded
                            ))
                            {
                                return false;
                            }
                        }

                        return true;
                    default:
                        return TryFoldSourceConstant(expression, out var term)
                            && (term is Nil || !list && (term is Atom || term is BitString bits
                                && bits.BitLength % BitSyntaxDefaults.BinaryUnit == 0));
                }
            }
        }
    }
}
