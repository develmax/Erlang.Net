using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Every edge must pass an accepted value or forward a formal parameter.
        // Exports, callable references, shadowing and cycles disable the proof.
        private bool HasClosedRelayedInputs(
            FunctionDefinition target,
            int input,
            Func<FunctionDefinition, Expr.Call, int, bool> accepted
        )
        {
            var active = new HashSet<(string, int, int)>();
            var proven = new HashSet<(string, int, int)>();

            return CanUseEntryTypeFacts() && Follow(target, input);

            bool Follow(FunctionDefinition function, int column)
            {
                var key = (function.Name, function.Arity, column);
                if (proven.Contains(key))
                {
                    return true;
                }
                if (function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)) || !active.Add(key))
                {
                    return false;
                }

                bool valid = HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, site) =>
                {
                    if (accepted(caller, site, column))
                    {
                        return true;
                    }
                    if (site.Arguments[column] is not Expr.Variable parameter || parameter.Name == VariableScopeNames.Wildcard)
                    {
                        return false;
                    }
                    foreach (var clause in caller.Clauses)
                    {
                        if (!HasUnshadowedInvocation(clause, site))
                        {
                            continue;
                        }

                        for (int i = 0; i < clause.Patterns.Count; i++)
                        {
                            if (clause.Patterns[i] is Erlang.Pattern.Variable variable && variable.Name == parameter.Name)
                            {
                                return Follow(caller, i);
                            }
                        }
                    }

                    return false;
                }
                );
                active.Remove(key);
                if (valid)
                {
                    proven.Add(key);
                }

                return valid;
            }
        }

        private IntegerArgumentDomain? ReadRelayedBound(FunctionDefinition target, int input, bool allowAtom)
        {
            long lower = long.MaxValue;
            long upper = long.MinValue;
            int bits = IntegerTypeBits;

            return HasClosedRelayedInputs(target, input, Accept) && lower <= upper ? new(bits, lower, upper) : null;

            bool Accept(FunctionDefinition caller, Expr.Call site, int column)
            {
                if (!AttributeLiteral.TryNormalizeConstant(site.Arguments[column], out var term))
                {
                    return false;
                }
                if (term is Atom && allowAtom)
                {
                    bits |= AtomTypeBits;

                    return true;
                }
                if (term is not Integer number || number.Value < long.MinValue || number.Value > long.MaxValue)
                {
                    return false;
                }
                lower = Math.Min(lower, (long)number.Value);
                upper = Math.Max(upper, (long)number.Value);

                return true;
            }
        }

        internal bool TryEmitCheckedInputRange(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [var row])
            {
                return false;
            }
            if (row is
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable ignored, ..],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [var subject, var min, var max] } check, Expr.Variable retained]
                    }
                } && !IsWildcard(input) && input.Name == retained.Name && HasOrdinaryClosedTryTarget(check)
                && IndependentVariables(row.Patterns))
            {
                bool measured = row.Guard is { } guard && IsDirectStateBif(guard, AutoImportNames.IsList, input.Name);
                Expr.Call? measure = subject as Expr.Call;
                if (measured ? measure is null || !IsDirectStateBif(measure, AutoImportNames.Length, input.Name)
                    : row.Guard is not null || subject is not Expr.Variable returned || returned.Name != input.Name)
                {
                    return false;
                }

                Term? limit = null;
                Term? floor = null;
                if (row.Patterns is [_, _, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                    && DistinctBindings(input, first, second)
                    && min is Expr.Variable low && first.Name == low.Name
                    && max is Expr.Variable high && second.Name == high.Name)
                {
                    if (!measured)
                    {
                        if (ReadRelayedBound(function, 2, false) is not { } known || known.Minimum != known.Maximum)
                        {
                            return false;
                        }
                        floor = Term.I(known.Minimum);
                    }
                }
                else if (row.Patterns.Count == 2 && measured && TryFoldSourceConstant(min, out var a) && TryFoldSourceConstant(max, out var b))
                {
                    floor = a;
                    limit = b;
                }
                else
                {
                    return false;
                }

                var at = location;
                if (measure is not null)
                {
                    owner.Op(IsList, LabelTag, owner.nextLabel - 2);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitCallLine(measure, at);
                    at = CallLocation(measure, at);
                    EmitSizeInstruction(measure.Function, 0, limit is null ? function.Arity : 1);
                    owner.EmitTypedRegister(0, ProperListTypeBits);
                    owner.Operand(XRegisterTag, 1);
                }
                EmitFrameAllocation(function.Arity, 1);
                SaveOutgoingX(0, 0);
                if (limit is not null)
                {
                    owner.EmitConstant(limit, 2);
                }
                if (measured)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                }
                if (floor is null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                }
                if (limit is null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        2
                    );
                }
                if (floor is not null)
                {
                    owner.EmitConstant(floor, 1);
                }
                EmitBranchCall(check, at);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable minimum, Erlang.Pattern.Variable maximum],
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: { } integer,
                            Body: Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.AndAlso, Left: var lowerCheck,
                                        Right: Expr.Binary
                                        {
                                            Operator: ErlangOperators.GreaterOrEqual,
                                            Left: Expr.Variable n1, Right: Expr.Variable lower
                                        }
                                    },
                                    Body: Expr.If
                                    {
                                        Clauses: [
                                        {
                                            Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.AndAlso, Left: var upperCheck,
                                                Right: Expr.Binary
                                                {
                                                    Operator: ErlangOperators.LessOrEqual,
                                                    Left: Expr.Variable n2, Right: Expr.Variable upper
                                                }
                                            },
                                            Body: Expr.Variable within
                                        },
                                        {
                                            Guard: Expr.Binary
                                            {
                                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable other,
                                                Right: Expr.Literal { Value: Atom sentinel }
                                            }, Body: Expr.Variable unbounded
                                        }, var excess
                                            ]
                                    }
                                }, var insufficient
                                ]
                            }
                        }, var invalid
                    ]
                    }
                } || !DistinctBindings(item, minimum, maximum)
                || !IsDirectStateBif(integer, AutoImportNames.IsInteger, item.Name)
                || !IsDirectStateBif(lowerCheck, AutoImportNames.IsInteger, minimum.Name)
                || !IsDirectStateBif(upperCheck, AutoImportNames.IsInteger, maximum.Name)
                || n1.Name != item.Name || n2.Name != item.Name || lower.Name != minimum.Name || upper.Name != maximum.Name
                || within.Name != item.Name || unbounded.Name != item.Name || other.Name != maximum.Name
                || ReadRelayedBound(function, 1, false) is not { } lo
                || ReadRelayedBound(function, 2, true) is not { } hi || hi.Bits != (IntegerTypeBits | AtomTypeBits))
            {
                return false;
            }

            var bindings = new Dictionary<string, int> { [item.Name] = 0, [minimum.Name] = 1, [maximum.Name] = 2 };
            var failures = new List<(Expr.Call Error, CallArgumentConstructions Build)>();
            foreach (var branch in new[] { excess, insufficient, invalid })
            {
                if (branch is not
                    {
                        Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                        Body: Expr.Call { Function: AutoImportNames.Error, DynamicRemote: false, Arguments.Count: 1 } call
                    } || !owner.ResolvesErlangBif(call)
                    || ReadCallArgumentConstructions(
                        call.Arguments,
                        -1,
                        new Dictionary<string, int>(),
                        inputs: bindings
                    ) is not { } build)
                {
                    return false;
                }
                failures.Add((call with
                {
                    Module = ErlangModuleNames.Module
                }, build));
            }

            int compareAtom = Label();
            int done = Label();
            var exits = failures.Select(_ => Label()).ToArray();
            owner.Op(IsInteger, LabelTag, exits[2]);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, exits[1]);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.EmitTypedRegister(
                1,
                lo.Bits,
                lo.Minimum,
                lo.Maximum
            );
            owner.Op(IsInteger, LabelTag, compareAtom);
            owner.EmitTypedRegister(
                2,
                hi.Bits,
                hi.Minimum,
                hi.Maximum
            );
            owner.Op(IsLess, LabelTag, done);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                hi.Minimum,
                hi.Maximum
            );
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: lo.Minimum);
            Mark(compareAtom);
            owner.Op(ExactEqualTest, LabelTag, exits[0]);
            owner.EmitTypedRegister(
                2,
                hi.Bits,
                hi.Minimum,
                hi.Maximum
            );
            owner.LiteralOperand(sentinel);
            Mark(done);
            owner.instructions.WriteByte(Return);
            for (int i = 0; i < failures.Count; i++)
            {
                Mark(exits[i]);
                EmitCallArgumentConstructions(failures[i].Build, -1);
                EmitPreparedTail(failures[i].Error, location);
            }

            return true;
        }
    }
}
