using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A default lookup followed by an exact two-way branch can send a
        // missing key straight to the fallback. A non-map must still raise.
        private bool TryEmitProjectedPairEnvelope(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !owner.CoreMapCallsEnabled
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                            Erlang.Pattern.Variable first, Erlang.Pattern.Variable second,
                            Erlang.Pattern.Variable third, Erlang.Pattern.Variable retained,
                            MapPattern { Fields.Count: 3 } input
                        ],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                                },
                                Value: Expr.Call producer
                            },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable chosen,
                                Value: Expr.Case
                                {
                                    Value: Expr.Call lookup,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom target }],
                                        Body: Expr.Literal { Value: Atom replacement }
                                    },
                                    { Guard: null, Patterns: [var any], Body: Expr.Variable fallback }
                                    ]
                                }
                            },
                            Expr.Call
                            {
                                Arguments: [var prefix, Expr.Tuple
                                {
                                    Items: [
                                Expr.Variable tag, Expr.Variable relayed, Expr.Tuple
                                    {
                                        Items: [
                                    Expr.Variable selected, Expr.Variable inner, Expr.Variable payload
                                ]
                                    }
                            ]
                                }]
                            } tail
                        ]
                        }
                    }
                ]
                || !IsEffectWildcard(any) || !MatchesVariables(
                    producer.Arguments,
                    first,
                    second,
                    third
                )
                || !HasOrdinaryClosedTryTarget(producer) || !HasFixedTupleCallResult(producer, 2)
                || owner.ResolveImportedCall(lookup, entries) is not
                {
                    Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                    Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable nested, Expr.Literal { Value: Atom missing }]
                }
                || target.Equals(missing) || tag.Name != left.Name || selected.Name != chosen.Name
                || inner.Name != right.Name || payload.Name != retained.Name
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term literal) || !BindActionCall(ref tail))
            {
                return false;
            }

            var fields = new Dictionary<string, Atom>(StringComparer.Ordinal);
            var bindings = new List<Erlang.Pattern.Variable> { first, second, third, retained, left, right, chosen };
            foreach (var field in input.Fields)
            {
                if (field.Key is not Expr.Literal { Value: Atom name } || field.Value is not Erlang.Pattern.Variable variable
                    || !fields.TryAdd(variable.Name, name))
                {
                    return false;
                }

                bindings.Add(variable);
            }

            if (!DistinctBindings(bindings.ToArray())
                || !fields.TryGetValue(nested.Name, out var source) || !fields.TryGetValue(relayed.Name, out var relay)
                || !fields.TryGetValue(fallback.Name, out var alternate)
                || source.Equals(relay) || source.Equals(alternate) || relay.Equals(alternate)
                || !HasClosedCarrierColumn(function, 4, MapTypeBits))
            {
                return false;
            }

            int original = Label();
            int join = Label();
            int bad = Label();
            EmitKnownMapFields(
                XRegisterTag,
                4,
                failure,
                (source, XRegisterTag, 5),
                (relay, XRegisterTag, 6),
                (alternate, XRegisterTag, 7)
            );
            EmitFrameAllocation(8, 4);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(6, 1);
            SaveOutgoingX(7, 2);
            SaveOutgoingX(3, 3);
            var at = EmitBranchCall(producer, location);
            owner.Op(IsMap, LabelTag, bad);
            owner.Operand(YRegisterTag, 0);
            EmitKnownMapFields(
                YRegisterTag,
                0,
                original,
                (key, XRegisterTag, 1)
            );
            owner.EmitAtomTest(1, target.Name, original);
            owner.EmitConstant(replacement, 1);
            JumpTo(join);
            Mark(original);
            ReloadOutgoingY(2, 1);
            Mark(join);
            EmitOwnedRecordHeap(8, 2);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 1),
                (XRegisterTag, 0),
                (YRegisterTag, 3)
            );
            owner.EmitTagMatchTuple(
                1,
                (XRegisterTag, 2),
                (YRegisterTag, 1),
                (XRegisterTag, 0)
            );
            owner.EmitConstant(literal, 0);
            EmitProtectedProjectionTail(tail, 4, at);
            Mark(bad);
            EmitBadMapTuple(0, YRegisterTag);
            owner.EmitLine(default);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 4);

            return true;
        }
    }
}
