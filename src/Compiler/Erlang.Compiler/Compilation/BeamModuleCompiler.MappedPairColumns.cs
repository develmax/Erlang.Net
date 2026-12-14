using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MapFoldColumn(
            Atom Key,
            Atom Destination,
            Expr.Call Recur,
            bool Boolean,
            Expr.Call? Reject,
            Atom? Probe
        );

        private (Expr.Case Choice, MapFoldColumn[] Columns)? ReadMapColumnFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || function.Clauses is not [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable result], Body: Expr.Variable same },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable map
                    ],
                    Body: Expr.Case { Value: Expr.Variable input, Clauses.Count: >= 2 } decision
                }
            ]
                || !IsEmptyListPattern(empty) || IsWildcard(result) || result.Name != same.Name
                || !DistinctBindings(item, tail, map) || input.Name != item.Name)
            {
                return null;
            }

            var columns = new List<MapFoldColumn>();
            var seen = new HashSet<Term>();
            foreach (var row in decision.Clauses)
            {
                if (row.Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value] }]
                    || !seen.Add(key) || !DistinctBindings(
                        item,
                        tail,
                        map,
                        value
                    )
                    || row.Guard is not null && !IsDirectStateBif(row.Guard, AutoImportNames.IsBoolean, value.Name))
                {
                    return null;
                }

                Expr action = row.Body;
                Expr.Call? reject = null;
                Atom? probe = null;
                if (action is Expr.Sequence
                    {
                        Items: [
                    Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso,
                            Left: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.IsMapKey,
                                Arguments: [Expr.Literal { Value: Atom test }, Expr.Variable table]
                            } contains,
                            Right: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Throw, Arguments: [var reason] } raised
                        }, var next
                ]
                    })
                {
                    if (table.Name != map.Name || !owner.ResolvesErlangBif(contains)
                        || !owner.ResolvesErlangBif(raised) || !AttributeLiteral.TryNormalizeConstant(reason, out _))
                    {
                        return null;
                    }
                    action = next;
                    reject = raised;
                    probe = test;
                }

                if (action is not Expr.Call
                    {
                        Arguments: [Expr.Variable rest, Expr.Map
                        {
                            Base: Expr.Variable original, Fields: [
                                {
                                    Exact: false, Key: Expr.Literal { Value: Atom destination }, Value: Expr.Variable replacement
                                }]
                        }]
                    } recur
                    || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                    || rest.Name != tail.Name || original.Name != map.Name || value.Name != replacement.Name)
                {
                    return null;
                }
                columns.Add(new(
                    key,
                    destination,
                    recur,
                    row.Guard is not null,
                    reject,
                    probe
                ));
            }

            return (decision, columns.OrderByDescending(c => c.Key, AtomDispatchOrder).ToArray());
        }

        private bool TryEmitMapColumnFold(FunctionDefinition function, int failure)
        {
            if (ReadMapColumnFold(function) is not { } plan
                || !HasOnlyLocalCalls(function, 2, (_, call) => call.Arguments[1] is Expr.Map or Expr.Literal { Value: MapTerm }))
            {
                return false;
            }

            var rejected = new Dictionary<Atom, (Expr.Call Raise, Term Reason)>();
            foreach (var column in plan.Columns)
            {
                if (column.Reject is { } thrown)
                {
                    if (ReadLiteralRejection(thrown) is not { } error)
                    {
                        return false;
                    }
                    rejected.Add(column.Key, error);
                }
            }

            int invalid = Label();
            int done = Label();
            var arms = plan.Columns.Select(column => (Column: column, Entry: Label())).ToArray();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(2, 2, invalid);
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitTuplePart(2, 1, 4);
            EmitAtomMatrixSelection(3, invalid, arms.Reverse().Select(arm => (arm.Column.Key, arm.Entry)));
            foreach (var (column, entry) in arms)
            {
                Mark(entry);
                if (column.Boolean)
                {
                    owner.Op(IsBoolean, LabelTag, invalid);
                    owner.Operand(XRegisterTag, 4);
                }
                if (column.Probe is { } probe)
                {
                    int free = Label();
                    owner.Op(HasMapFields, LabelTag, free);
                    owner.Operand(XRegisterTag, 1);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.LiteralOperand(probe);
                    EmitLiteralRejection(rejected[column.Key], location);
                    Mark(free);
                }

                EmitMapInstruction(
                    false,
                    0,
                    1,
                    5,
                    1,
                    destination: 1
                );
                owner.LiteralOperand(column.Destination);
                owner.Operand(XRegisterTag, 4);
                EmitRegisterTailTarget(column.Recur, 2);
            }

            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            if (CaseSourceLocation(plan.Choice) is { } source)
            {
                owner.EmitLine(source);
            }
            owner.Op(CaseEnd, XRegisterTag, 2);

            return true;
        }

        // Follow bare formals only. A union of a list and a single record
        // shape allows an is_tuple test to distinguish both alternatives.
        private bool HasListOrRecordEntry(FunctionDefinition function, Atom tag, int width)
        {
            bool list = false;
            bool tuple = false;
            var work = new Stack<(FunctionDefinition Function, int Index)>();
            var seen = new HashSet<(string, int, int)>();
            work.Push((function, 0));
            while (work.TryPop(out var target))
            {
                var (definition, index) = target;
                if (!seen.Add((definition.Name, definition.Arity, index)))
                {
                    continue;
                }

                if (!HasOnlyLocalCalls(
                    definition,
                    definition.Arity,
                    (caller, site) =>
                {
                    if (site.Arguments[index] is not Expr.Variable input || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                    {
                        return false;
                    }
                    foreach (var row in caller.Clauses)
                    {
                        if (!HasUnshadowedInvocation(row, site) || !LocalFunctionEntries.Walk(row.Body).Any(e => ReferenceEquals(e, site)))
                        {
                            continue;
                        }
                        int source = Array.FindIndex(row.Patterns.ToArray(), p => p is Erlang.Pattern.Variable parameter
                            && parameter.Name == input.Name && !IsWildcard(parameter));
                        if (source < 0)
                        {
                            return false;
                        }
                        if (row.Guard is Expr.Call gate && IsListGuard(gate, input.Name))
                        {
                            list = true;
                        }
                        else if (row.Guard is { } guard && owner.ReadRecordTest(guard) is { Value: Expr.Variable tested } record
                            && tested.Name == input.Name && record.Arity == width && record.Name.Equals(tag))
                        {
                            tuple = true;
                        }
                        else
                        {
                            work.Push((caller, source));
                        }

                        return true;
                    }

                    return false;
                }
                ))
                {
                    return false;
                }
            }

            return list && tuple;
        }

        private bool TryEmitFoldedMapDefaults(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !owner.CoreMapCallsEnabled || function.Clauses is not [
                {
                    Guard: null, Patterns: [var shape, Erlang.Pattern.Variable unused],
                    Body: Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }
                },
                {
                    Guard: Expr.Call guard, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable fallback],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable map,
                            Value: Expr.Call { Arguments: [Expr.Variable load, var seed] } fold
                        },
                        Expr.Tuple
                        {
                            Items: [
                            Expr.Case
                            {
                                Value: Expr.Variable original, Clauses: [
                                { Guard: null, Patterns: [MapPattern lookup], Body: Expr.Call transform },
                                { Guard: null, Patterns: [MapPattern { Fields.Count: 0 }], Body: Expr.Variable preserved }
                                ]
                            },
                            Expr.Call
                            {
                                Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                                Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable table, Expr.Call { Arguments.Count: 0 } create]
                            }
                        ]
                        }
                    ]
                    }
                }
            ]
                || ReadEventRecord(shape) is not { Alias: null } record || record.Fields.ContainsKey(unused.Name)
                || !record.Fields.TryGetValue(left.Name, out int first) || !record.Fields.TryGetValue(right.Name, out int second)
                || !IsListGuard(guard, input.Name) || !DistinctBindings(input, fallback, map)
                || load.Name != input.Name || !AttributeLiteral.TryNormalizeConstant(seed, out var initial) || initial is not MapTerm
                || !HasOrdinaryClosedTryTarget(fold) || ReadMapColumnFold(localFunctions[(fold.Function, 2)]) is null
                || table.Name != map.Name || original.Name != map.Name || preserved.Name != fallback.Name
                || ReadAtomMapFields(lookup) is not [var field] || !DistinctBindings(
                    input,
                    fallback,
                    map,
                    field.Variable
                )
                || !MatchesVariables(transform.Arguments, fallback, field.Variable)
                || !TryResolveOrdinaryCallTarget(transform, out var target) || !TryResolveOrdinaryCallTarget(create, out var factory)
                || !HasListOrRecordEntry(function, record.Tag, record.Count))
            {
                return false;
            }

            int list = Label();
            int next = Label();
            int absent = Label();
            owner.Op(IsTuple, LabelTag, list);
            owner.EmitTypedRegister(0, ProperListTypeBits | TupleTypeBits);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, first, 1);
            owner.EmitTuplePart(0, second, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            Mark(list);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(initial, 1);
            var at = EmitBranchCall(fold, location);
            SaveOutgoingX(0, 0);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                next,
                (field.Key, XRegisterTag, 1)
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            EmitBranchCall(transform with { Module = target }, at);
            SaveOutgoingX(0, 1);

            Mark(next);
            // maps:get/3 evaluates its default even when the key is present.
            EmitBranchCall(create with { Module = factory }, at);
            EmitKnownMapFields(
                YRegisterTag,
                0,
                absent,
                (key, XRegisterTag, 1)
            );
            Pair(1);
            Mark(absent);
            Pair(0);

            return true;

            void Pair(int value)
            {
                EmitOwnedRecordHeap(3, value + 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, value);
                owner.EmitFrameReturn(2);
            }
        }
    }
}
