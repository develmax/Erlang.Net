using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RetaggedArm(
            Atom Key,
            Atom Output,
            int Count,
            Expr.Call? Before,
            bool Identity
        );

        private RetaggedArm? ReadRetaggedArm(Clause arm, Erlang.Pattern.Variable[] parameters)
        {
            if (arm is not { Guard: null, Patterns: [var pattern] } || ReadEventRecord(pattern) is not { } record
                || record.Count < 2 || record.Count >= FirstReservedXRegister || record.Fields.Count != record.Count - 1
                || parameters.Any(p => record.Fields.ContainsKey(p.Name) || p.Name == record.Alias?.Name))
                return null;

            Expr body = arm.Body;
            Expr.Call? effect = null;
            if (body is Expr.Sequence { Items: [Expr.Call { Arguments: [] } before, var final] })
            {
                if (!TryResolveOrdinaryCallTarget(before, out _))
                    return null;

                effect = before;
                body = final;
            }

            if (body is Expr.Variable returned && returned.Name == record.Alias?.Name)
                return new(
                    record.Tag,
                    record.Tag,
                    record.Count,
                    effect,
                    true
                );

            if (body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple || tuple.Items.Count != record.Count)
                return null;

            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Expr.Variable field || !record.Fields.TryGetValue(field.Name, out int index) || index != i)
                    return null;
            }

            return new(
                record.Tag,
                tag,
                record.Count,
                effect,
                record.Tag.Equals(tag)
            );
        }

        private bool TryEmitRetaggedCallResults(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Body: Expr.Case { Value: Expr.Call start } choice } clause]
                || !IndependentVariables(clause.Patterns) || !TryResolveOrdinaryCallTarget(start, out _))
                return false;

            var inputs = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs) || !MatchesVariables(start.Arguments, inputs))
                return false;

            var arms = new List<RetaggedArm>();
            var keys = new HashSet<(int, Atom)>();
            foreach (var branch in choice.Clauses)
            {
                if (ReadRetaggedArm(branch, inputs) is not { } arm || !keys.Add((arm.Count, arm.Key)))
                    return false;

                arms.Add(arm);
            }

            if (!arms.Any(arm => arm.Before is not null) || !arms.Any(arm => arm.Identity))
                return false;

            var groups = arms.GroupBy(arm => arm.Count).OrderByDescending(group => group.Key).ToArray();
            if (groups.Length < 2)
                return false;

            int fail = Label();
            var labels = groups.ToDictionary(group => group.Key, _ => Label());
            EmitFrameAllocation(inputs.Length, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(start, location);
            SaveOutgoingX(0, 0);
            owner.EmitTupleArityDispatch(fail, groups.Reverse().Select(g => (g.Key, labels[g.Key])).ToArray());
            foreach (var group in groups)
            {
                Mark(labels[group.Key]);
                owner.EmitTuplePart(0, 0, 0);
                if (group.Count() == 1)
                {
                    owner.Op(ExactEqualTest, LabelTag, fail);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(group.First().Key);
                    Finish(group.First());
                    continue;
                }

                var targets = group.Select(row => (Arm: row, Label: Label())).ToArray();
                EmitAtomMatrixSelection(0, fail, targets.Select(t => (t.Arm.Key, t.Label))
                    .OrderBy(t => t.Key, Comparer<Atom>.Create(CompareAtoms)));
                foreach (var item in targets)
                {
                    Mark(item.Label);
                    Finish(item.Arm);
                }
            }

            Mark(fail);
            owner.EmitLine(CaseSourceLocation(choice) ?? at);
            owner.Op(CaseEnd, YRegisterTag, 0);

            return true;

            void Finish(RetaggedArm arm)
            {
                if (arm.Before is not null)
                    EmitBranchCall(arm.Before, at);

                if (arm.Identity)
                {
                    ReloadOutgoingY(0, 0);
                }
                else
                {
                    EmitOwnedRecordHeap(arm.Count + 1, 0);
                    for (int i = 1; i < arm.Count; i++)
                        EmitSavedRecordField(0, i, i - 1);

                    owner.EmitTupleHeader(XRegisterTag, arm.Count);
                    owner.LiteralOperand(arm.Output);
                    for (int i = 1; i < arm.Count; i++)
                        owner.Operand(XRegisterTag, i - 1);
                }

                owner.EmitFrameReturn(1);
            }
        }
    }
}
