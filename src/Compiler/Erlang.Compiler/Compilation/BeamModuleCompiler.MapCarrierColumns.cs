using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A successful map expression and the alias of a matched map both
        // prove the carrier type. Follow unchanged arguments across private
        // callers only while all call sites stay visible and unshadowed.
        private bool HasClosedCarrierColumn(FunctionDefinition function, int argument, int type)
        {
            if (!CanUseEntryTypeFacts() || owner.SourceModule?.DeclaredNifs is { Count: > 0 }
                || type is not (MapTypeBits or AtomTypeBits))
            {
                return false;
            }

            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            var pending = new Stack<(FunctionDefinition Function, int Argument)>();
            var expanded = new HashSet<(string Name, int Arity, int Argument)>();
            pending.Push((function, argument));
            bool seeded = false;
            while (pending.TryPop(out var node))
            {
                var signature = (node.Function.Name, node.Function.Arity);
                if (!expanded.Add((signature.Name, signature.Arity, node.Argument)))
                {
                    continue;
                }

                if (owner.exportedFunctions.Contains(signature) || sites.Indirect.Contains(signature)
                    || owner.IsDeclaredNative(signature) || !sites.Direct.TryGetValue(signature, out var calls))
                {
                    return false;
                }

                foreach (var site in calls)
                {
                    var actual = site.Call.Arguments[node.Argument];
                    if (type == MapTypeBits && actual is Expr.Map or Expr.Literal { Value: MapTerm }
                        || type == AtomTypeBits && actual is Expr.Literal { Value: Atom })
                    {
                        seeded = true;
                        continue;
                    }

                    if (site.InNestedScope || actual is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                    {
                        return false;
                    }

                    bool found = false;
                    for (int i = 0; i < site.Clause.Patterns.Count; i++)
                    {
                        var pattern = site.Clause.Patterns[i];
                        if (type == MapTypeBits && pattern is AliasPattern alias
                            && TryReadPatternAlias(alias, out var binding, out var shape)
                            && binding.Name == variable.Name && shape is MapPattern)
                        {
                            found = true;
                            seeded = true;
                            break;
                        }

                        if (pattern is Erlang.Pattern.Variable passed && passed.Name == variable.Name)
                        {
                            pending.Push((site.Caller, i));
                            found = true;
                            break;
                        }
                    }

                    if (!found)
                    {
                        return false;
                    }
                }
            }

            return seeded;
        }

        private bool TryEmitMapColumnFallback(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [MapPattern
                    {
                        Fields: [
                            {
                                Key: Expr.Literal { Value: Atom outer }, Value: MapPattern
                                {
                                    Fields: [
                                        { Key: Expr.Literal { Value: Atom nested }, Value: Erlang.Pattern.Variable first }
                            ]
                                }
                            }
                        ]
                    }], Body: Expr.Variable a
                },
                {
                    Guard: null, Patterns: [MapPattern
                    {
                        Fields: [
                            { Key: Expr.Literal { Value: Atom direct }, Value: Erlang.Pattern.Variable second }
                        ]
                    }], Body: Expr.Variable b
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable or Erlang.Pattern.Any], Body: var fallback }
                ]
                || IsWildcard(first) || IsWildcard(second) || a.Name != first.Name || b.Name != second.Name
                || !HasClosedCarrierColumn(function, 0, MapTypeBits))
            {
                return false;
            }

            Term? constant = ReadExternalFunctionLiteral(fallback);
            if (constant is null && !AttributeLiteral.TryNormalizeConstant(fallback, out constant))
            {
                return false;
            }

            int next = Label();
            int missing = Label();
            EmitKnownMapFields(
                XRegisterTag,
                0,
                next,
                (outer, XRegisterTag, 1)
            );
            EmitMapTypeTest(1, next);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                next,
                (nested, XRegisterTag, 1)
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(next);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                missing,
                (direct, XRegisterTag, 0)
            );
            owner.instructions.WriteByte(Return);
            Mark(missing);
            owner.EmitLiteralReturn(constant);

            return true;
        }

        private bool TryEmitMatchedMapBypass(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var any, Erlang.Pattern.Variable key, Erlang.Pattern.Variable input],
                    Body: Expr.Map
                    {
                        Base: Expr.Variable map,
                        Fields: [
                        {
                            Exact: false, Key: Expr.Literal { Value: Atom field },
                            Value: Expr.List { Items: [Expr.Variable item], Tail: null }
                        }
                        ]
                    }
                }
                || !IsEffectWildcard(any) || !DistinctBindings(input, key)
                || item.Name != key.Name || map.Name != input.Name)
            {
                return false;
            }

            var tests = new SortedDictionary<Atom, Atom>(AtomDispatchOrder);
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                            Erlang.Pattern.Literal { Value: Atom first },
                            Erlang.Pattern.Literal { Value: Atom second },
                            Erlang.Pattern.Variable original
                        ], Body: Expr.Variable returned
                    }
                    || IsWildcard(original) || returned.Name != original.Name || !tests.TryAdd(first, second))
                {
                    return false;
                }
            }

            if (!HasClosedCarrierColumn(function, 2, MapTypeBits))
            {
                return false;
            }

            int type = HasClosedCarrierColumn(function, 0, AtomTypeBits) ? AtomTypeBits : 0;
            var arms = tests.Reverse().Select(test => (test.Key, test.Value, Label: Label())).ToArray();
            int same = Label();
            int update = Label();
            owner.EmitMembershipSelect(
                0,
                update,
                arms.Reverse().Select(arm => ((Term)arm.Key, arm.Label)),
                type
            );
            foreach (var arm in arms)
            {
                Mark(arm.Label);
                owner.EmitAtomTest(1, arm.Value.Name, update);
                if (arm.Label != arms[^1].Label)
                {
                    JumpTo(same);
                }
            }

            Mark(same);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(update);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                0
            );
            EmitMapInstruction(
                false,
                0,
                2,
                3,
                1
            );
            owner.LiteralOperand(field);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
