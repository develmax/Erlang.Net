using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Dictionary<string, int>? PredicateFields(
            Erlang.Pattern.Tuple tuple,
            Erlang.Pattern.Variable key,
            bool tagged
        )
        {
            if (IsEffectWildcard(key))
            {
                return null;
            }

            var bindings = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = tagged ? 1 : 0; index < tuple.Items.Count; index++)
            {
                var field = tuple.Items[index];
                if (IsEffectWildcard(field))
                {
                    continue;
                }

                if (field is not Erlang.Pattern.Variable variable || variable.Name == key.Name
                    || !bindings.TryAdd(variable.Name, index))
                {
                    return null;
                }
            }

            return bindings;
        }

        private (EntryCall Plan, int Field)? ReadPredicateField(
            Expr expression,
            string key,
            Dictionary<string, int> fields
        )
        {
            if (expression is not Expr.Call { Arguments: [Expr.Variable outer, Expr.Variable value] } call
                || outer.Name != key || !fields.TryGetValue(value.Name, out int index)
                || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }

            return (new EntryCall(
                call,
                module,
                [],
                []
            ), index);
        }

        private bool TryEmitTuplePredicateClosure(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, CaptureCount: 1, GuardFailure: not null }
                || !CanUseEntryTypeFacts()
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable key], Body: var body }])
            {
                return false;
            }

            bool tagged = HasTupleTag(tuple, out var tag);
            if (PredicateFields(tuple, key, tagged) is not { } fields)
            {
                return false;
            }

            (EntryCall Plan, int Field)? first = null;
            if (body is Expr.Binary { Operator: ErlangOperators.OrElse } test)
            {
                first = ReadPredicateField(test.Left, key.Name, fields);
                if (first is null || !HasPredicateResult(first.Value.Plan.Call))
                {
                    return false;
                }

                body = test.Right;
            }
            if (ReadPredicateField(body, key.Name, fields) is not { } tail
                || first is { } initial && initial.Field >= tail.Field)
            {
                return false;
            }

            int more = first is null ? 0 : Label();
            int failed = Label();
            if (tagged)
            {
                owner.EmitRecordTest(
                    failed,
                    XRegisterTag,
                    0,
                    tag,
                    tuple.Items.Count
                );
            }
            else
            {
                EmitTupleArityGuard(0, tuple.Items.Count, failed);
            }

            if (first is { } step)
            {
                EmitFrameAllocation(2, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    1
                );
                owner.EmitTuplePart(0, step.Field, 1);
                EmitRangeProjection(0, tail.Field, 0);
                owner.MoveToX0(YRegisterTag, 1);
                EmitEntryCall(step.Plan);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, more);
                owner.EmitFrameReturn(2);
                Mark(more);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(YRegisterTag, 1);
                EmitPreparedFrameTail(tail.Plan, CallLocation(step.Plan.Call, location), 2);
            }
            else
            {
                owner.EmitTuplePart(0, tail.Field, 0);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitRegisterTailTarget(tail.Plan.Call with { Module = tail.Plan.Module }, 2);
            }

            Mark(failed);
            EmitClosureFailureCall(1);

            return true;
        }

        private static bool CapturesPredicateKey(Expr.Fun fun, string key)
        {
            var scope = new Dictionary<string, Term>(StringComparer.Ordinal) { [key] = Nil.Value };

            return ClosureCaptures.Capture(fun, scope).ContainsKey(key);
        }

        private void MakePredicateClosure(Expr.Fun fun, string key, int? slot = null)
        {
            var saved = variables;
            variables = new(StringComparer.Ordinal);
            if (slot is int register)
            {
                variables.Add(key, register);
                EmitGeneralClosure(fun, heapChecked: true);
            }
            else
            {
                EmitGeneralClosure(fun, heapChecked: true, captureRegisters: new Dictionary<string, int> { [key] = 0 });
            }

            variables = saved;
        }

        private bool TryEmitDeferredPredicateFields(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Tuple tuple],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Any or ListModuleNames.All,
                            DynamicRemote: false, Arguments: [Expr.Fun fun, Expr.Variable items]
                        } predicate,
                        Right: Expr.Binary { Operator: ErlangOperators.OrElse } body
                    }
                }
            ] || !HasTupleTag(tuple, out var tag) || PredicateFields(tuple, key, true) is not { } fields
                || !fields.TryGetValue(items.Name, out int first)
                || !CapturesPredicateKey(fun, key.Name)
                || ClosureCaptures.Capture(fun, fields.Keys.ToDictionary(name => name, _ => (Term)Nil.Value)).Count != 0
                || ReadPredicateField(body.Left, key.Name, fields) is not { } middle
                || !HasPredicateResult(middle.Plan.Call)
                || ReadPredicateField(body.Right, key.Name, fields) is not { } tail)
            {
                return false;
            }

            int failed = owner.nextLabel - 2;
            int success = Label();
            int more = Label();
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                1,
                tag,
                tuple.Items.Count
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(1, 2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            MakePredicateClosure(fun, key.Name);
            owner.EmitTuplePart(1, first, 1);
            EmitEntryCall(new EntryCall(
                predicate,
                predicate.Module,
                [],
                []
            ));
            owner.Op(ExactNotEqualTest, LabelTag, success);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            EmitSavedRecordField(0, middle.Field, 1);
            owner.MoveToX0(YRegisterTag, 1);
            var previous = CallLocation(predicate, location);
            EmitEntryCall(middle.Plan, previous);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, more);
            Mark(success);
            owner.EmitFrameReturn(2);
            Mark(more);
            EmitSavedRecordField(0, tail.Field, 1);
            owner.MoveToX0(YRegisterTag, 1);
            EmitPreparedFrameTail(tail.Plan, CallLocation(middle.Plan.Call, previous), 2);

            return true;
        }
    }
}
