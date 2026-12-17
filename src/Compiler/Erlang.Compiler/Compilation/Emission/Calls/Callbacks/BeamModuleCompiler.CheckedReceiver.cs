using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedReceiver(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Patterns: [var pattern, ..], Guard: var guard, Body: Expr.Sequence body } clause]
                || ReadEventRecord(pattern) is not { Alias: { } whole } record
                || !IndependentVariables(clause.Patterns.Skip(1), whole))
                return false;

            var inputs = clause.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            Erlang.Pattern.Variable[] bindings = [whole, .. inputs, .. record.Fields.Keys.Select(name => new Erlang.Pattern.Variable(name))];
            if (!DistinctBindings(bindings) || guard is not null && (inputs.Length == 0 || !IsUnaryEntryTest(guard, AutoImportNames.IsAtom, inputs[0])))
                return false;

            bool early = body.Items is [Expr.Match, _, _];
            int dispatch = early ? 1 : 0;
            if (body.Items.Count <= dispatch || body.Items[dispatch] is not Expr.Binary { Left: Expr.Binary { Left: Expr.Variable type } } test
                || !record.Fields.TryGetValue(type.Name, out int field) || ReadWxClassTest(test, type.Name) is not { } check)
                return false;

            if (body.Items is [_, Expr.Call forward] && !early && TryResolveOrdinaryCallTarget(forward, out _)
                && forward.Arguments.Count > function.Arity && forward.Arguments.Count < FirstReservedXRegister
                && MatchesVariables(forward.Arguments.Take(function.Arity).ToArray(), [whole, .. inputs]))
            {
                var options = new List<Term>();
                foreach (var arg in forward.Arguments.Skip(function.Arity))
                {
                    if (!TryFoldSourceConstant(arg, out var value))
                        return false;

                    options.Add(value);
                }

                int done = Label();
                Begin(0);
                var at = CheckReceiver(done, location);
                for (int i = 1; i < function.Arity; i++)
                    ReloadOutgoingY(function.Arity - 1 - i, i);

                for (int i = 0; i < options.Count; i++)
                    owner.EmitConstant(options[i], function.Arity + i);

                ReloadOutgoingY(function.Arity - 1, 0);
                EmitProtectedProjectionTail(forward, function.Arity, at);

                return true;
            }

            if (inputs.Length != 2 || body.Items.Count != 3
                || body.Items[1 - dispatch] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable optionsValue,
                    Value: Expr.Call { Arguments: [Expr.Variable list, var seed] } parse
                }
                || !DistinctBindings([.. bindings, optionsValue]) || list.Name != inputs[1].Name
                || ReadProviderTuple(seed) is not { } tuple || !TryResolveOrdinaryCallTarget(parse, out _)
                || body.Items[^1] is not Expr.Case
                {
                    Value: Expr.Call invoke, Clauses: [..,
                    {
                        Guard: null, Patterns: [var closed], Body: Expr.Call
                        {
                            Function: AutoImportNames.Error, DynamicRemote: false, Arguments: [
                        Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable detail] }]
                        } error
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var fallback }]
                } decision
                || !MatchesVariables(invoke.Arguments, whole, optionsValue) || !TryResolveOrdinaryCallTarget(invoke, out _)
                || ReadRetainedCompoundPattern(closed) is not { } rejected || !owner.ResolvesErlangBif(error)
                || detail.Name != inputs[0].Name || !DistinctBindings([.. bindings, optionsValue, other]))
                return false;

            var template = new List<Term?>();
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Variable variable && variable.Name == inputs[0].Name)
                    template.Add(null);
                else if (TryFoldSourceConstant(item, out var constant))
                    template.Add(constant);
                else
                    return false;
            }

            Atom? success = null;
            Expr.Call? exceptional = null;
            if (decision.Clauses is [{ Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }], Body: Expr.Literal accepted }, _, _]
                && ok.Equals(accepted.Value) && fallback is Expr.Call
                {
                    Function: AutoImportNames.Error, DynamicRemote: false,
                    Arguments: [Expr.Tuple { Items: [Expr.Variable reason, Expr.Variable extra] }]
                } raise
                && owner.ResolvesErlangBif(raise) && other.Name == reason.Name && extra.Name == inputs[0].Name)
            {
                success = ok;
                exceptional = raise;
            }
            else if (decision.Clauses.Count != 2 || fallback is not Expr.Variable result || result.Name != other.Name)
                return false;

            int checkedClass = Label();
            int otherwise = Label();
            Begin(early ? template.Count + 1 : 0);
            BeamSourceLocation previous;
            if (early)
            {
                PutSeed();
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                previous = EmitBranchCall(parse, location);
                previous = CheckReceiver(checkedClass, previous);
                ReloadOutgoingY(0, 1);
            }
            else
            {
                previous = CheckReceiver(checkedClass, location);
                EmitOwnedRecordHeap(template.Count + 1, 0);
                PutSeed();
                ReloadOutgoingY(0, 0);
                ClearDetailSlots(0);
                previous = EmitBranchCall(parse, previous);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }

            ReloadOutgoingY(2, 0);
            if (early)
                ClearDetailSlots(0, 2);
            else
                ClearDetailSlots(2);

            previous = EmitBranchCall(invoke, previous);
            owner.Op(ExactEqualTest, LabelTag, otherwise);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(rejected);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 1);
            EmitBranchTail(error, 3, previous);
            Mark(otherwise);
            if (success is not null)
            {
                int reject = Label();
                owner.EmitAtomTest(0, success.Name, reject);
                owner.EmitFrameReturn(3);
                Mark(reject);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 1));
                EmitBranchTail(exceptional!, 3, previous);
            }
            else
                owner.EmitFrameReturn(3);

            return true;

            void Begin(int words)
            {
                EmitDetailRecordTest(
                    0,
                    record.Count,
                    record.Tag,
                    failure
                );
                if (guard is not null)
                    EmitProjectionTest(IsAtom, 1, failure);

                EmitFrameAllocation(function.Arity, function.Arity, words);
                if (early)
                    EmitFrameInitialization(0, 1);

                for (int i = function.Arity - (early ? 2 : 1); i >= 0; i--)
                    SaveOutgoingX(i, function.Arity - 1 - i);
            }

            BeamSourceLocation CheckReceiver(int done, BeamSourceLocation current)
            {
                int input = early ? 1 : 0;
                owner.EmitTuplePart(
                    early ? 2 : 0,
                    field,
                    input,
                    early ? YRegisterTag : XRegisterTag
                );
                if (early)
                    SaveOutgoingX(0, 0);

                owner.Op(ExactNotEqualTest, LabelTag, done);
                owner.Operand(XRegisterTag, input);
                owner.LiteralOperand(check.Class);
                if (!early)
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );

                owner.EmitConstant(((Expr.Literal)check.Call.Arguments[1]).Value, 2);
                owner.EmitConstant(check.Class, 0);
                owner.EmitCallLine(check.Call, current);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
                Mark(done);

                return CallLocation(check.Call, current);
            }

            void PutSeed()
            {
                owner.EmitTupleHeader(XRegisterTag, template.Count, 1);
                foreach (var value in template)
                {
                    if (value is not null)
                        owner.LiteralOperand(value);
                    else
                        owner.Operand(early ? XRegisterTag : YRegisterTag, 1);
                }
            }
        }
    }
}
