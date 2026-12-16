using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedRecordFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable state, Erlang.Pattern.Variable acc
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable product,
                            Value: Expr.Try
                            {
                                Clauses: [], After: null,
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: Expr.Fun closure },
                                    Expr.Call
                                    {
                                        Arguments: [
                                        Expr.Variable source, var nil, Expr.Variable context, Expr.Variable callback
                                    ]
                                    } operation
                                ]
                                },
                                Catches: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                            Erlang.Pattern.Literal { Value: Atom kind },
                                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom outer }, AliasPattern alias] },
                                            Erlang.Pattern.Any or Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }
                                        ]
                                        }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [
                                            Expr.Call
                                            {
                                                Arguments: [
                                                var format, Expr.List { Items: [.., Expr.Variable detail], Tail: null } arguments
                                            ]
                                            } report,
                                            Expr.Call
                                            {
                                                Function: AutoImportNames.Exit, DynamicRemote: false,
                                                Arguments: [Expr.Variable exception]
                                            } stop
                                        ]
                                        }
                                    }
                                ]
                            }
                        },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable next, Expr.Variable current, Expr.List { Items: [Expr.Tuple row], Tail: Expr.Variable prior }
                        ]
                        } fold
                    ]
                    }
                },
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable rows], Body: Expr.Variable left }
            ] || !IsEmptyListPattern(empty) || IsWildcard(rows) || rows.Name == ignored.Name || left.Name != rows.Name
                || !IsNilExpression(nil) || context.Name != state.Name || fold.Function != function.Name
                || next.Name != tail.Name || current.Name != state.Name || prior.Name != acc.Name
                || !HasTupleTag(tuple, out var tag) || tuple.Items.Count < 3 || tuple.Items.Count >= FirstReservedXRegister
                || row.Items.Count != tuple.Items.Count || row.Items[0] is not Expr.Literal { Value: Atom key } || !tag.Equals(key)
                || tuple.Items[^1] is not Erlang.Pattern.Variable field || source.Name != field.Name || callback.Name != local.Name
                || row.Items[^1] is not Expr.Variable fresh || fresh.Name != product.Name
                || !TryReadPatternAlias(alias, out var reason, out var shape) || exception.Name != reason.Name
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, Erlang.Pattern.Variable payload] }
                || detail.Name != payload.Name || arguments.Items.Count > tuple.Items.Count - 1
                || !AttributeLiteral.TryNormalizeConstant(format, out var text) || !owner.ResolvesErlangBif(stop)
                || !TryResolveOrdinaryCallTarget(operation, out var module)
                || !TryResolveOrdinaryCallTarget(report, out var output))
            {
                return false;
            }

            int width = tuple.Items.Count;
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                tail,
                state,
                acc,
                product,
                local,
                reason,
                payload,
                field
            ))
            {
                return false;
            }
            var scope = new List<Pattern> { tail, state, acc, field };
            for (int i = 1; i < width - 1; ++i)
            {
                if (tuple.Items[i] is not Erlang.Pattern.Variable variable || !BindOnce(names, variable)
                    || row.Items[i] is not Expr.Variable copy || copy.Name != variable.Name)
                {
                    return false;
                }
                scope.Add(variable);
            }
            var projected = new List<int>();
            foreach (var item in arguments.Items.SkipLast(1))
            {
                if (item is not Expr.Variable input)
                {
                    return false;
                }
                int index = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable v && v.Name == input.Name);
                if (index < 1 || index >= width - 1)
                {
                    return false;
                }
                projected.Add(index);
            }
            if (ReadUsedEntryParameters(new Clause(scope, null, closure)) is not { Count: 0 }
                || !ProvesStructuralValue(function, 0, new RequiredList(new RequiredTuple(width, tag))))
            {
                return false;
            }

            int size = width + 2;
            int token = size - 1;
            int handler = Label();
            int mismatch = Label();
            int finish = Label();
            owner.EmitNonemptyList(0, finish);
            EmitFrameAllocation(3, size);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                width - 1
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                width
            );
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                width - 2
            );
            for (int i = 1; i < width - 1; ++i)
            {
                EmitRangeProjection(0, i, width - 2 - i);
            }
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            owner.instructions.WriteByte(TestHeap);
            owner.EmitClosureHeap(0, 1, 1);
            EmitGeneralClosure(closure, heapChecked: true, destination: 3);
            owner.EmitTuplePart(0, width - 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                width,
                XRegisterTag,
                2
            );
            owner.EmitConstant(Nil.Value, 1);
            EmitEntryCall(new EntryCall(
                operation,
                module,
                [],
                []
            ));
            owner.Op(TryEnd, YRegisterTag, token);
            EmitOwnedRecordHeap(width + 1 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, width);
            owner.LiteralOperand(tag);
            for (int i = 1; i < width - 1; ++i)
            {
                owner.Operand(YRegisterTag, width - 2 - i);
            }
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, width - 1);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                YRegisterTag,
                width,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, width - 2);
            EmitPreparedFrameTail(new EntryCall(
                fold,
                null,
                [],
                []
            ), CallLocation(operation, location), size);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
            owner.EmitRecordTest(
                mismatch,
                XRegisterTag,
                1,
                outer,
                2
            );
            EmitRangeProjection(1, 1, token);
            owner.EmitRecordTest(
                mismatch,
                YRegisterTag,
                token,
                inner,
                2
            );
            EmitOwnedRecordHeap(arguments.Items.Count * ConsHeapWords, 0);
            EmitSavedRecordField(token, 1, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, projected.Count == 0 ? 1 : 0);
            for (int i = projected.Count - 1; i >= 0; --i)
            {
                int slot = width - 2 - projected[i];
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, i == 0 ? 1 : 0);
            }
            EmitRangeTrim(token, 1);
            owner.EmitConstant(text, 0);
            EmitEntryCall(new EntryCall(
                report,
                output,
                [],
                []
            ));
            owner.MoveToX0(YRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                stop,
                ErlangModuleNames.Module,
                [],
                []
            ), CallLocation(report, location), 1);
            Mark(mismatch);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(finish);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
