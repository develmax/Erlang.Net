using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedTaggedReceiveLoop(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Arity != 2
                || !entries.TryGetValue((function.Name, 2), out int entry)
                || function.Clauses is not
                [
                    {
                        Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable state],
                        Body: Expr.Receive
                        {
                            Timeout: null, After: null, Clauses:
                            [
                            {
                                Guard: null, Patterns: [AliasPattern alias], Body: Expr.Sequence
                                {
                                    Items: [Expr.Call effect, Expr.Call repeat]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple terminal], Body: Expr.Sequence
                                {
                                    Items: [Expr.Call finish, Expr.Call exit]
                                }
                            }
                            ]
                        }
                    }
                ]
                || !TryReadPatternAlias(alias, out var message, out var shape)
                || !DistinctBindings(key, state, message)
                || shape is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom continuingTag }, _, ..]
                } continuing
                || terminal.Items is not [Pattern.Literal { Value: Atom terminalTag }, Pattern.Variable bound, ..]
                || continuingTag.Equals(terminalTag) || continuing.Items.Count != terminal.Items.Count
                || bound.Name != key.Name
                || !FreshFields(continuing.Items.Skip(1), message.Name)
                || !FreshFields(terminal.Items.Skip(2), message.Name)
                || repeat is not { Module: null, DynamicRemote: false, Arguments: [Expr.Variable nextKey, Expr.Variable nextState] }
                || repeat.Function != function.Name || nextKey.Name != key.Name || nextState.Name != state.Name
                || effect.Arguments is not [Expr.Variable receiver, var format, Expr.List { Items: [Expr.Variable argument], Tail: null }]
                || receiver.Name != state.Name || argument.Name != message.Name
                || !AttributeLiteral.TryNormalizeConstant(format, out Term marker)
                || !TryResolveOrdinaryCallTarget(effect, out string? effectModule)
                || finish.Arguments is not [Expr.Variable retained] || retained.Name != state.Name
                || !TryResolveOrdinaryCallTarget(finish, out string? finishModule)
                || exit is not
                {
                    DynamicRemote: false, Function: AutoImportNames.Error or AutoImportNames.Exit or AutoImportNames.Throw,
                    Arguments: [var reason]
                }
                || !owner.ResolvesErlangBif(exit)
                || !AttributeLiteral.TryNormalizeConstant(reason, out Term result))
            {
                return false;
            }

            const int stateSlot = 0;
            const int keySlot = 1;
            const int frame = 2;
            int scan = Label();
            int stop = Label();
            int keep = Label();
            int retry = Label();
            int wait = Label();

            EmitFrameAllocation(2, frame);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                stateSlot
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                keySlot
            );
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, continuing.Items.Count);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAritySelect(1, 2, retry);
            var targets = new[] { (Tag: continuingTag, Label: keep), (Tag: terminalTag, Label: stop) };
            foreach (var target in targets.OrderBy(pair => pair.Tag, Comparer<Atom>.Create((left, right) =>
                TermOrder.Compare(left, right, exact: true))))
            {
                owner.LiteralOperand(target.Tag);
                owner.Operand(LabelTag, target.Label);
            }

            // Reverse postorder puts the later constructor arm first.
            Mark(stop);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, keySlot);
            owner.instructions.WriteByte(RemoveMessage);
            owner.MoveToX0(YRegisterTag, stateSlot);
            owner.Op(TrimFrame, BeamWire.UnsignedTag, frame);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitCallLine(finish, location);
            Call(finishModule, finish.Function, 1);
            owner.EmitConstant(result, 0);
            owner.EmitCallLine(exit, CallLocation(finish, location));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, exit.Function, 1));
            owner.Operand(BeamWire.UnsignedTag, 0);

            Mark(keep);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(marker, 1);
            owner.MoveToX0(YRegisterTag, stateSlot);
            owner.EmitCallLine(effect, location);
            Call(effectModule, effect.Function, 3);
            owner.MoveRegister(
                YRegisterTag,
                stateSlot,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, keySlot);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, frame);

            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;

            bool FreshFields(IEnumerable<Pattern> fields, string aliasName)
            {
                var names = new HashSet<string>(StringComparer.Ordinal) { key.Name, state.Name, aliasName };

                return fields.All(field => field is Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    || field is Pattern.Variable variable && names.Add(variable.Name));
            }
        }
    }
}
