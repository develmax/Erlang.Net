using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Fusion of nested result cases with the same handler is legal
        // only when every stage passes the same context and wraps exactly
        // its own second field. Other arities still raise case_clause.
        private bool TryEmitJoinedTagReaders(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable initial, Erlang.Pattern.Variable context],
                    Body: Expr.Case root
                }])
            {
                return false;
            }

            var stages = new List<(Expr.Call Read, Atom Success, Atom Error, int Count, Expr.Case Choice)>();
            var bound = new HashSet<string>(StringComparer.Ordinal) { initial.Name, context.Name };
            if (!DistinctBindings(initial, context))
            {
                return false;
            }

            Expr.Call? handler = null;
            Term? wrapper = null;
            var source = initial;
            Expr current = root;
            while (current is Expr.Case
                {
                    Value: Expr.Call read, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable next, ..] } ok],
                        Body: var body
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable detail, ..] } bad],
                        Body: Expr.Call
                        {
                            Arguments: [
                                Expr.Tuple { Items: [var tag, Expr.Variable value] }, Expr.Variable extra]
                        } fail
                    }]
                } choice)
            {
                if (success.Equals(error) || ok.Items.Count != bad.Items.Count
                    || !ok.Items.Skip(2).All(IsWildcard) || !bad.Items.Skip(2).All(IsWildcard)
                    || IsWildcard(next) || IsWildcard(detail) || bound.Contains(detail.Name) || !bound.Add(next.Name)
                    || !MatchesVariables(read.Arguments, source, context) || !BindActionCall(ref read)
                    || read.Module is null && !HasOrdinaryClosedTryTarget(read)
                    || !HasOrdinaryClosedTryTarget(fail) || extra.Name != context.Name || value.Name != detail.Name
                    || !TryFoldSourceConstant(tag, out var label)
                    || handler is not null && (handler.Function != fail.Function || !label.Equals(wrapper)))
                {
                    return false;
                }

                stages.Add((read, success, error, ok.Items.Count, choice));
                handler = fail;
                wrapper = label;
                current = body;
                source = next;
            }

            if (stages.Count < 2 || handler is null || wrapper is null
                || current is not Expr.Variable result || result.Name != source.Name)
            {
                return false;
            }

            int[] accepted = stages.Select(_ => Label()).ToArray();
            int failed = Label();
            int[] invalid = stages.Select(_ => Label()).Reverse().ToArray();
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(1, 0);
            var at = location;
            for (int i = 0; i < stages.Count; i++)
            {
                var row = stages[i];
                if (i != 0)
                {
                    ReloadOutgoingY(0, 1);
                    owner.MoveToX0(XRegisterTag, 2);
                }

                at = EmitBranchCall(row.Read, at);
                owner.EmitTupleCheck(0, row.Count, invalid[i]);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
                var keys = new[] { (Key: row.Success, Label: accepted[i]), (Key: row.Error, Label: failed) };
                owner.EmitMembershipSelect(1, invalid[i], keys.OrderBy(pair => pair.Key, AtomDispatchOrder)
                    .Select(pair => ((Term)pair.Key, pair.Label)));
                Mark(accepted[i]);
            }

            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitFrameReturn(1);
            Mark(failed);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(wrapper);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(0, 1);
            EmitProtectedProjectionTail(handler, 1, at);
            for (int i = stages.Count - 1; i >= 0; i--)
            {
                if (stages[i].Choice.SourceLine == at.Line && (stages[i].Choice.PreprocessorFile ?? location.File) == at.File)
                {
                    Mark(invalid[i]);
                    owner.Op(CaseEnd, XRegisterTag, 0);
                }
                else
                {
                    EmitBinaryCaseFailure(stages[i].Choice, invalid[i], 0);
                }
            }

            return true;
        }
    }
}
