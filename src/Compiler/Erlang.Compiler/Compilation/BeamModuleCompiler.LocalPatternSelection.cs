using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasLocalPatternArgument(FunctionDefinition function, Func<Pattern, bool> accepts) =>
            CanUseEntryTypeFacts() && !owner.IsDeclaredNative((function.Name, 1))
            && HasOnlyLocalCalls(
                function,
                1,
                (caller, invocation) =>
                invocation.Arguments is [Expr.Variable argument]
                && caller.Clauses.Any(clause => HasUnshadowedInvocation(clause, invocation)
                    && clause.Patterns.Any(pattern => HasEntryAlias(pattern, argument.Name, accepts)))
            );

        private static bool HasEntryAlias(Pattern pattern, string name, Func<Pattern, bool> accepts)
        {
            if (pattern is AliasPattern alias)
            {
                return TryReadPatternAlias(alias, out var variable, out var nested)
                    && (variable.Name == name && accepts(nested) || HasEntryAlias(nested, name, accepts));
            }

            return pattern switch
            {
                Erlang.Pattern.Tuple tuple => tuple.Items.Any(field => HasEntryAlias(field, name, accepts)),
                MapPattern map => map.Fields.Any(field => HasEntryAlias(field.Value, name, accepts)),
                _ => false
            };
        }

        private bool TryEmitLocalPatternSelection(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Arity != 1 || function.Clauses is not
                [{ Guard: null, Patterns: [var shape], Body: var body }, { Guard: null, Patterns: [var any], Body: var other }]
                || !IsWildcard(any) || !TryFoldSourceConstant(other, out var fallback))
            {
                return false;
            }

            if (shape is Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: null } && !IsWildcard(head)
                && body is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable first] } test,
                    Clauses: [
                    { Guard: null, Patterns: [var fixedKey], Body: var yes },
                    { Guard: null, Patterns: [var ignored], Body: var no }
                    ]
                } && first.Name == head.Name && IsWildcard(ignored)
                && ReadClosedTuplePatternLiteral(fixedKey) is { } key
                && TryFoldSourceConstant(yes, out var accepted) && TryFoldSourceConstant(no, out var rejected)
                && TryResolveOrdinaryCallTarget(test, out var testModule)
                && HasLocalPatternArgument(function, value => value is Erlang.Pattern.List { Items.Count: > 0 }))
            {
                int mismatch = Label();
                int longer = Label();
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitNilTest(XRegisterTag, 0, longer);
                EmitFrameAllocation(2, 0);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(test with
                {
                    Module = testModule
                }, location);
                owner.Op(ExactEqualTest, LabelTag, mismatch);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(key);
                owner.EmitConstant(accepted, 0);
                owner.EmitFrameReturn(0);
                Mark(mismatch);
                owner.EmitConstant(rejected, 0);
                owner.EmitFrameReturn(0);
                Mark(longer);
                owner.EmitLiteralReturn(fallback);

                return true;
            }

            if (shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || body is not Expr.Call
                {
                    Arguments: [Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self, Expr.Variable payload]
                } send || !owner.ResolvesErlangBif(self) || !TryResolveOrdinaryCallTarget(send, out var target)
                || !HasLocalPatternArgument(
                    function,
                    value => value is Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom known }, ..]
                    } proven && proven.Items.Count == tuple.Items.Count && known.Equals(tag)
                ))
            {
                return false;
            }

            var fields = tuple.Items.Select((field, index) => (Field: field, Index: index))
                .Skip(1).Where(item => !IsWildcard(item.Field)).ToArray();
            if (fields is not [{ Field: MapPattern { Fields: [var testKey, var dataKey] }, Index: var column }]
                || testKey.Key is not Expr.Literal { Value: Atom control } || testKey.Value is not Erlang.Pattern.Literal expected
                || dataKey.Key is not Expr.Literal { Value: Atom data } || dataKey.Value is not Erlang.Pattern.Variable dest
                || IsWildcard(dest) || payload.Name != dest.Name || data.Equals(control)
                || MapKeyOrder.Compare(data, control) <= 0)
            {
                return false;
            }

            int miss = Label();
            owner.EmitTuplePart(0, column, 0);
            EmitMapTest(0, miss);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                miss,
                (data, XRegisterTag, 0),
                (control, XRegisterTag, 1)
            );
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(expected.Value);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitReceiverSelf(0);
            EmitPreparedTail(send with
            {
                Module = target
            }, location);
            Mark(miss);
            owner.EmitLiteralReturn(fallback);

            return true;
        }

        private static Term? ReadCheckedEventConstant(Expr expression)
        {
            if (TryFoldSourceConstant(expression, out var literal))
            {
                return literal;
            }

            return expression is Expr.Match { Pattern: var target, Value: var value }
                && ReadClosedTuplePatternLiteral(target) is { } required
                && TryFoldSourceConstant(value, out var result) && required.Equals(result) ? result : null;
        }

        private Action? ReadSimpleEventAction(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom }, Erlang.Pattern.Variable payload, Erlang.Pattern.Variable state]
                } || IsWildcard(state) || payload.Name == state.Name)
            {
                return null;
            }

            if (row.Body is Expr.Tuple { Items: [var tag, Expr.Variable retained] } && retained.Name == state.Name
                && ReadCheckedEventConstant(tag) is { } key)
            {
                return () =>
                {
                    EmitOwnedRecordHeap(3, 3);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(key);
                    owner.Operand(XRegisterTag, 2);
                    owner.instructions.WriteByte(Return);
                };
            }

            if (row.Body is not Expr.Call { Arguments: [Expr.Variable message, var selector, Expr.Variable kept] } call
                || IsWildcard(payload) || message.Name != payload.Name || kept.Name != state.Name
                || ReadCheckedEventConstant(selector) is not { } value || !TryResolveOrdinaryCallTarget(call, out var target))
            {
                return null;
            }

            return () =>
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(value, 1);
                EmitPreparedTail(call with
                {
                    Module = target
                }, location);
            };
        }

        private Action? ReadPrefixedEventTail(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable kind, Erlang.Pattern.Variable item, Erlang.Pattern.Variable state],
                    Body: Expr.Call { Arguments: [var prefix, ..] } call
                } || !DistinctBindings(kind, item, state) || !MatchesVariables(
                    call.Arguments.Skip(1).ToArray(),
                    kind,
                    item,
                    state
                )
                || ReadCheckedEventConstant(prefix) is not { } key || !TryResolveOrdinaryCallTarget(call, out var target))
            {
                return null;
            }

            return () =>
            {
                for (int index = 2; index >= 0; index--)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        index,
                        XRegisterTag,
                        index + 1
                    );
                }

                owner.EmitConstant(key, 0);
                EmitPreparedTail(call with
                {
                    Module = target
                }, location);
            };
        }

        private bool TryEmitSimpleEventColumns(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 3
                || function.Clauses.Count < 3 || ReadPrefixedEventTail(function.Clauses[^1]) is not { } fallback)
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, Action>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns[0] is not Erlang.Pattern.Literal { Value: Atom key }
                    || ReadSimpleEventAction(row) is not { } action || !rows.TryAdd(key, action))
                {
                    return false;
                }
            }

            var sorted = rows.Reverse().Select(item => (item.Key, item.Value, Entry: Label())).ToArray();
            int miss = Label();
            owner.EmitMembershipSelect(0, miss, sorted.Reverse().Select(row => ((Term)row.Key, row.Entry)));
            foreach (var row in sorted)
            {
                Mark(row.Entry);
                row.Value();
            }

            Mark(miss);
            fallback();

            return true;
        }
    }
}
