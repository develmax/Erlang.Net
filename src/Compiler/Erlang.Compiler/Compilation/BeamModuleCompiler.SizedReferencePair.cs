using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSizedReferencePair(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                    Body: Expr.Call simple
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Variable module, Erlang.Pattern.Variable name, Erlang.Pattern.Variable args]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable count, Value: Expr.Call measure },
                                Expr.Call computed
                            ]
                    }
                }
                ]
                || !DistinctBindings(first, second) || !DistinctBindings(
                    module,
                    name,
                    args,
                    count
                )
                || !IsDirectStateBif(measure, AutoImportNames.Length, args.Name)
                || ReadEmbeddedPair(simple) is not { } plain
                || !MatchesVariables(plain.Fields, [first, second])
                || ReadEmbeddedPair(computed) is not { } dynamicPair || dynamicPair.Position != plain.Position
                || dynamicPair.Fields is not [Expr.Call
                { DynamicRemote: false, Module: ErlangModuleNames.Module, Function: FunctionReferenceLoweringNames.MakeFunction } create,
                    Expr.Variable retained]
                || retained.Name != args.Name || !MatchesVariables(create.Arguments, [module, name, count]))
            {
                return false;
            }

            int triple = Label();
            int pair = Label();
            owner.EmitTupleArityDispatch(failure, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 2, 1);
            owner.EmitCallLine(measure, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, measure.Function, 1));
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);

            // A failed length/1 does not need a frame. On success retain the
            // argument list across make_fun/3 and rebuild only the new product.
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(create, CallLocation(measure, location));
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            dynamicPair.Finish(1);

            Mark(pair);
            EmitOwnedRecordHeap(3, 1);
            plain.Finish(null);

            return true;

            (int Position, IReadOnlyList<Expr> Fields, Action<int?> Finish)? ReadEmbeddedPair(Expr.Call target)
            {
                if (!HasOrdinaryClosedTryTarget(target) || target.Arguments.Count >= FirstReservedXRegister)
                {
                    return null;
                }

                int at = -1;
                Term? ending = null;
                IReadOnlyList<Expr>? fields = null;
                var constants = new List<(int Destination, Term Value)>();
                for (int index = 0; index < target.Arguments.Count; index++)
                {
                    if (TryFoldSourceConstant(target.Arguments[index], out var literal))
                    {
                        constants.Add((index, literal));
                    }
                    else if (at < 0 && target.Arguments[index] is Expr.Tuple { Items: [Expr.Tuple { Items.Count: 2 } inner, var marker] }
                        && TryFoldSourceConstant(marker, out var suffix))
                    {
                        at = index;
                        ending = suffix;
                        fields = inner.Items;
                    }
                    else
                    {
                        return null;
                    }
                }

                if (fields is null || ending is null)
                {
                    return null;
                }

                return (at, fields, frame =>
                {
                    owner.EmitTupleHeader(XRegisterTag, 2, at);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(ending);
                    owner.EmitOrderedTailMoves([], constants);
                    EmitTailLocal(
                        owner.LocalCallTarget(target.Function, target.Arguments.Count,
                        entries[(target.Function, target.Arguments.Count)]),
                        target.Arguments.Count,
                        frame
                    );
                }
                );
            }
        }
    }
}
