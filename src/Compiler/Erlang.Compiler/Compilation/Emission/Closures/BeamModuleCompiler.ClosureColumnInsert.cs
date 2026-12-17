using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitClosureColumnInsert(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable parent,
                            Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Self, Arguments.Count: 0 } self
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 0 }] } closure },
                            Expr.Match { Pattern: var ignored, Value: Expr.Call { Arguments: [Expr.Variable called] } run },
                            Expr.Match { Pattern: Erlang.Pattern.Variable item, Value: var constructed },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable list, Value: Expr.List
                            {
                                Items: [Expr.Variable head], Tail: Expr.RecordAccess { Value: Expr.Variable basis } access
                            }
                        },
                            Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom output }, Expr.RecordUpdate { Fields: [{ Value: Expr.Variable value }] } update]
                        }
                        ]
                    }
                } row
            ]
                || !owner.ResolvesErlangBif(self) || !IsEffectWildcard(ignored)
                || callback.Name != called.Name || item.Name != head.Name || list.Name != value.Name
                || !WritesColumn(update, access) || access.Index < 1 || access.Index >= access.Arity
                || update.Arity >= RecordUpdateArityLimit || ReadProjectionFields(constructed) is not { Count: > 0 } fields
                || !TryResolveOrdinaryCallTarget(run, out var module) && !IsDirectStateBif(run, AutoImportNames.Spawn, callback.Name))
            {
                return false;
            }

            int width = function.Arity;
            int projected = -1;
            int field = -1;
            Erlang.Pattern.Variable? extracted = null;
            var arguments = new List<Erlang.Pattern.Variable>();
            for (int index = 0; index < width; index++)
            {
                if (row.Patterns[index] is Erlang.Pattern.Variable arg)
                {
                    arguments.Add(arg);
                }
                else if (projected < 0 && index > 0 && row.Patterns[index] is AliasPattern alias
                    && TryReadPatternAlias(alias, out var name, out var shape)
                    && shape is Erlang.Pattern.Tuple tuple && ReadOnlyField(tuple, out field, out var tag)
                    && tuple.Items[field] is Erlang.Pattern.Variable input
                    && HasProvenRecordInput(
                        function,
                        index,
                        tag.Name,
                        tuple.Items.Count
                    ))
                {
                    projected = index;
                    extracted = input;
                    arguments.Add(name);
                }
                else
                {
                    return false;
                }
            }

            if (extracted is null || !DistinctBindings([.. arguments, extracted, parent, callback, item, list]))
            {
                return false;
            }

            var order = new Dictionary<string, int>(StringComparer.Ordinal);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < width; index++)
            {
                saved.Add(arguments[index].Name, width - index - 1);
                order.Add(arguments[index].Name, index);
            }

            if (!saved.TryGetValue(basis.Name, out int state))
            {
                return false;
            }

            var operands = new List<(int Slot, Term? Value)>();
            foreach (var expression in fields)
            {
                if (expression is Expr.Variable variable && saved.TryGetValue(variable.Name, out int slot))
                {
                    operands.Add((slot, null));
                }
                else if (AttributeLiteral.TryNormalizeConstant(expression, out var constant))
                {
                    operands.Add((-1, constant));
                }
                else
                {
                    return false;
                }
            }

            order.Add(extracted.Name, width);
            order.Add(parent.Name, width + 1);
            var captures = ClosureCaptures.Capture(closure, order.ToDictionary(p => p.Key, _ => (Term)Nil.Value, StringComparer.Ordinal));
            if (!captures.ContainsKey(parent.Name) || !captures.ContainsKey(extracted.Name) || captures.Count > BeamWire.MaximumArity)
            {
                return false;
            }

            int failure = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, width);
            owner.EmitClosureHeap(captures.Count, width, 1);
            for (int index = width - 1; index >= 0; index--)
            {
                SaveOutgoingX(index, width - 1 - index);
            }

            EmitReceiverSelf(0);
            owner.EmitTuplePart(projected, field, 1);
            var previous = variables;
            var previousOrder = entryCaptureOrder;
            try
            {
                variables = saved;
                entryCaptureOrder = order;
                EmitGeneralClosure(
                    closure,
                    heapChecked: true,
                    captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        [parent.Name] = 0,
                        [extracted.Name] = 1
                    }
                );
            }
            finally
            {
                variables = previous;
                entryCaptureOrder = previousOrder;
            }

            var at = EmitBranchCall(
                run with
                {
                    Module = module ?? (IsDirectStateBif(run, AutoImportNames.Spawn, callback.Name)
                ? ErlangModuleNames.Module : null)
                },
                location
            );
            EmitOwnedRecordHeap(operands.Count + 1, 0);
            owner.EmitTupleHeader(XRegisterTag, operands.Count, 0);
            foreach (var (slot, literal) in operands)
            {
                if (literal is not null)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(YRegisterTag, slot);
                }
            }

            owner.EmitRecordTest(
                failure,
                YRegisterTag,
                state,
                Term.A(access.Name),
                access.Arity
            );
            EmitOwnedRecordHeap(access.Arity + 6, 1);
            EmitSavedRecordField(state, access.Index, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitOwnedRecordUpdate(
                access.Arity,
                YRegisterTag,
                state,
                0,
                [(access.Index, XRegisterTag, 0, null)],
                operandType: ConsTypeBits,
                forceCopy: true
            );
            EmitWrappingPair(output, 0);
            owner.EmitFrameReturn(width);
            Mark(failure);
            if (access.SourceLine > 0 && new BeamSourceLocation(access.PreprocessorFile ?? location.File, access.SourceLine) != at)
            {
                owner.EmitLine(new BeamSourceLocation(access.PreprocessorFile ?? location.File, access.SourceLine));
            }
            owner.Op(BadRecord, YRegisterTag, state);

            return true;
        }
    }
}
