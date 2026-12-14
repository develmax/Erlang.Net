using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PreparedEffect(Expr.Call Call, Term?[] Args);

        private PreparedEffect? ReadLiteralEffect(Expr expression, Erlang.Pattern.Variable saved)
        {
            if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }
            var args = new Term?[call.Arguments.Count];
            for (int i = 0; i < args.Length; ++i)
            {
                if (TryFoldSourceConstant(call.Arguments[i], out var value))
                {
                    args[i] = value;
                }
                else if (call.Arguments[i] is not Expr.Variable item || item.Name != saved.Name)
                {
                    return null;
                }
            }

            return new(call, args);
        }

        private BeamSourceLocation EmitLiteralEffect(PreparedEffect plan, BeamSourceLocation previous)
        {
            bool finalList = plan.Args.Length > 2 && plan.Args[^1] is Nil;
            for (int i = plan.Args.Length - (finalList ? 2 : 1); i >= 0; --i)
            {
                if (i == 0 && finalList)
                {
                    owner.EmitConstant(Nil.Value, plan.Args.Length - 1);
                }
                if (plan.Args[i] is { } value)
                {
                    owner.EmitConstant(value, i);
                }
                else
                {
                    ReloadOutgoingY(0, i);
                }
            }

            return EmitBranchCall(plan.Call, previous);
        }

        private bool TryEmitFilteredMapProvider(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved, Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Variable source] } read, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Literal fallback },
                                {
                                    Guard: Expr.Call { Function: AutoImportNames.IsList } guard, Patterns: [Erlang.Pattern.Variable path],
                                    Body: Expr.Sequence
                                    {
                                        Items: [Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Tuple
                                            {
                                                Items: [
                                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable result]
                                            },
                                            Value: Expr.Call { Arguments: [Expr.Variable first, var options] } open
                                        } match,
                                        Expr.Variable same]
                                    }
                                }]
                            } choice
                        },
                        Expr.ListComprehension
                        {
                            Items: [Expr.Block { Body: Expr.Sequence block }],
                            Qualifiers: [ComprehensionQualifier.Filter
                            {
                                Expression: Expr.Call
                                {
                                    Function: ListModuleNames.Member, Arguments: [Expr.Literal item, Expr.Variable list]
                                } member
                            }]
                        },
                        Expr.Tuple { Items: [Expr.Literal prefix, Expr.Map { Base: null } map] }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    saved,
                    path,
                    result
                ) || input.Name != source.Name || input.Name != list.Name
                || !owner.ResolvesErlangBif(guard) || !MatchesVariables(guard.Arguments, path) || path.Name != first.Name
                || result.Name != same.Name || !TryFoldSourceConstant(options, out var option)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(open, out _)
                || !TryResolveOrdinaryCallTarget(member, out var module) || module != ListModuleNames.Module)
            {
                return false;
            }
            var effects = new List<PreparedEffect>();
            foreach (var expression in block.Items)
            {
                if (ReadLiteralEffect(expression, saved) is not { } effect)
                {
                    return false;
                }
                effects.Add(effect);
            }
            var fields = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            Expr.Call? provider = null;
            foreach (var field in map.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom name } } || fields.ContainsKey(name))
                {
                    return false;
                }
                if (field.Value is Expr.Variable variable && variable.Name == saved.Name)
                {
                    fields.Add(name, () => owner.Operand(YRegisterTag, 0));
                }
                else if (field.Value is Expr.Call { Arguments.Count: 0 } call && provider is null && TryResolveOrdinaryCallTarget(call, out _))
                {
                    provider = call;
                    fields.Add(name, () => owner.Operand(XRegisterTag, 0));
                }
                else if (TryFoldSourceConstant(field.Value, out var literal))
                {
                    fields.Add(name, () => owner.LiteralOperand(literal));
                }
                else
                {
                    return false;
                }
            }
            if (provider is null)
            {
                return false;
            }

            int selected = Label();
            int joined = Label();
            int skipped = Label();
            int invalid = Label();
            int badCase = Label();
            EmitBranchFrame(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(read, location);
            owner.Op(ExactEqualTest, LabelTag, selected);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(missing.Value);
            owner.EmitConstant(fallback.Value, 0, YRegisterTag);
            JumpTo(joined);
            Mark(selected);
            owner.Op(IsList, LabelTag, badCase);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(option, 1);
            EmitBranchCall(open, at);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            SaveOutgoingX(0, 0);
            Mark(joined);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            owner.EmitConstant(item.Value, 0);
            at = EmitBranchCall(member, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, skipped);
            var effectLocation = at;
            foreach (var effect in effects)
            {
                effectLocation = EmitLiteralEffect(effect, effectLocation);
            }
            Mark(skipped);
            EmitBranchCall(provider, at);
            owner.Op(PutMapAssoc, LabelTag, 0);
            owner.LiteralOperand(new MapTerm([]));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Count * 2);
            foreach (var (name, emit) in fields)
            {
                owner.LiteralOperand(name);
                emit();
            }
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            EmitRowFailure(
                invalid,
                match,
                XRegisterTag,
                0
            );
            Mark(badCase);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
