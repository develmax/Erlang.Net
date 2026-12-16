using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedCheckedTupleFrames(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not [var selected, var remaining]
                || selected.Guard is not null || remaining.Guard is not null)
            {
                return false;
            }

            int input = -1;
            Pattern.Tuple? shape = null;
            Pattern.Tuple? fallbackShape = null;
            var selectedNames = new List<string>(function.Arity);
            var remainingNames = new List<string>(function.Arity);
            for (int index = 0; index < function.Arity; index++)
            {
                if (selected.Patterns[index] is Pattern.Tuple tuple && remaining.Patterns[index] is Pattern.Tuple fallback
                    && input < 0 && tuple.Items.Count > 0 && tuple.Items.Count == fallback.Items.Count)
                {
                    input = index;
                    shape = tuple;
                    fallbackShape = fallback;
                    selectedNames.Add(VariableScopeNames.Wildcard);
                    remainingNames.Add(VariableScopeNames.Wildcard);
                }
                else if (Parameter(selected.Patterns[index]) is { } first && Parameter(remaining.Patterns[index]) is { } second)
                {
                    selectedNames.Add(first);
                    remainingNames.Add(second);
                }
                else
                {
                    return false;
                }
            }

            if (shape is null || fallbackShape is null || function.Arity + shape.Items.Count > FirstReservedXRegister)
            {
                return false;
            }

            int selector = -1;
            Term? literal = null;
            var reads = new (int Field, int X)[shape.Items.Count];
            for (int field = 0; field < shape.Items.Count; field++)
            {
                string? left = Parameter(shape.Items[field]);
                string? right = Parameter(fallbackShape.Items[field]);
                if (right is null)
                {
                    return false;
                }

                // All reads precede the selector. The last read may overwrite
                // the checked carrier because neither clause binds that tuple.
                int register = field == shape.Items.Count - 1 ? input : function.Arity + field;
                if (left is null)
                {
                    literal = selector < 0 ? ReadSelector(shape.Items[field]) : null;
                    if (literal is null)
                    {
                        return false;
                    }

                    selector = register;
                    left = VariableScopeNames.Wildcard;
                }

                if (register == input)
                {
                    selectedNames[input] = left;
                    remainingNames[input] = right;
                }
                else
                {
                    selectedNames.Add(left);
                    remainingNames.Add(right);
                }

                reads[field] = (field, register);
            }

            if (literal is null || !HasDistinctTerminalBindings(selectedNames) || !HasDistinctTerminalBindings(remainingNames))
            {
                return false;
            }

            string[] selectedParameters = selectedNames.ToArray();
            string[] remainingParameters = remainingNames.ToArray();
            if (LowerTerminalCaseArm(
                null,
                selected.Body,
                selectedParameters,
                lowerAppend: true
            )
                    is not { RequiresFrame: false } accepted
                || LowerTerminalCaseArm(
                    null,
                    remaining.Body,
                    remainingParameters,
                    lowerAppend: true
                )
                    is not { RequiresFrame: true } rejected)
            {
                return false;
            }

            const int dispatch = 0;
            const int match = 1;
            const int fallbackBlock = 2;
            var graph = new BeamFrameBlock[]
            {
                new(
                    dispatch,
                    [fallbackBlock, match],
                    [],
                    RequiresFrame: false
                ),
                new(
                    match,
                    [],
                    [],
                    accepted.RequiresFrame
                ),
                new(
                    fallbackBlock,
                    [],
                    [],
                    rejected.RequiresFrame
                )
            };
            if (BeamFramePlacement.Place(dispatch, graph) is not { } frames
                || frames.Owners[match] is not null || frames.Owners[fallbackBlock] != fallbackBlock
                || AllocateTerminalCaseRegisters(accepted, selectedParameters) is not { } matchRegisters
                || AllocateTerminalCaseRegisters(rejected, remainingParameters) is not { } fallbackRegisters)
            {
                return false;
            }

            EmitTupleShapeTest(
                XRegisterTag,
                input,
                reads.Length,
                failure
            );
            foreach (var (field, register) in reads)
            {
                owner.EmitTuplePart(input, field, register);
            }

            int miss = Label();
            owner.Op(literal is Nil ? IsNil : ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, selector);
            if (literal is not Nil)
            {
                owner.LiteralOperand(literal);
            }

            EmitTerminalCaseArm(matchRegisters, frames.Owners[match] is not null);
            Mark(miss);
            EmitTerminalCaseArm(fallbackRegisters, frames.Owners[fallbackBlock] is not null);

            return true;

            static string? Parameter(Pattern pattern) => pattern switch
            {
                Pattern.Variable variable => variable.Name,
                Erlang.Pattern.Any => VariableScopeNames.Wildcard,
                _ => null
            };

            static Term? ReadSelector(Pattern pattern) => pattern switch
            {
                Pattern.Literal { Value: Atom or Integer or Nil } value => value.Value,
                Pattern.List { Items.Count: 0, Tail: null } => Nil.Value,
                _ => null
            };
        }
    }
}
