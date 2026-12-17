using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedCatchForwarding(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable parameter], Guard: var test,
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        { Guard: var guard, Patterns: [Erlang.Pattern.Variable matched], Body: Expr.Catch { Operand: Expr.Call consume } },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable result }]
                    }
                }]
                || !DistinctBindings(parameter, matched) || !DistinctBindings(parameter, other)
                || !IsUnaryBif(test, AutoImportNames.IsAtom, parameter) || !IsUnaryBif(guard, AutoImportNames.IsList, matched)
                || !MatchesVariables(query.Arguments, parameter) || !MatchesVariables(consume.Arguments, parameter, matched)
                || result.Name != other.Name || !TryResolveOrdinaryCallTarget(query, out _) || !TryResolveOrdinaryCallTarget(consume, out _))
            {
                return false;
            }

            int handler = Label();
            int skip = Label();
            owner.Op(IsAtom, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(query, location);
            owner.Op(IsList, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            EnterCatch(1, handler);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            EmitBranchCall(consume, at);
            EndCatch(1, handler);
            owner.EmitFrameReturn(2);
            Mark(skip);
            owner.EmitFrameReturn(2);

            return true;
        }

        private sealed record CheckedEffect(
            Expr.Call Call,
            Term First,
            Term Second,
            Expr.Call Raise
        );

        private CheckedEffect? ReadCheckedEffect(Expr expression, Erlang.Pattern.Variable argument, params Erlang.Pattern.Variable[] prior)
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call call, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal first], Body: Expr.Literal },
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: var fields }], Body: Expr.Literal },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Call failure }]
                }
                || !DistinctBindings([.. prior, argument, error]) || !MatchesVariables(call.Arguments, argument)
                || !MatchesVariables(failure.Arguments, error) || !TryResolveOrdinaryCallTarget(call, out _)
                || !fields.All(field => field is Erlang.Pattern.Literal)
                || ReadStackFreeThrow(failure, requireCallerHandler: true) is not { } raised)
            {
                return null;
            }

            var second = Term.Tuple(fields.Cast<Erlang.Pattern.Literal>().Select(field => field.Value).ToArray());

            return new(
                call,
                first.Value,
                second,
                raised
            );
        }

        private bool TryEmitCheckedEffects(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [{ Guard: null, Patterns: var arguments, Body: Expr.Sequence body }])
            {
                return false;
            }

            if (arguments is [Erlang.Pattern.Variable initial, Erlang.Pattern.Variable saved]
                && body.Items is [var effect, Expr.Call forward] && ReadCheckedEffect(effect, initial, saved) is { } direct
                && MatchesVariables(forward.Arguments, initial, saved) && TryResolveOrdinaryCallTarget(forward, out _))
            {
                EmitBranchFrame(2, 0);
                var (at, failure) = Check(direct, location);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                EmitBranchTail(forward, 2, at);
                Raise(
                    direct,
                    at,
                    failure,
                    2
                );

                return true;
            }

            if (arguments is not [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable rows]
                || body.Items is not [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable combined, Value: Expr.Call
                    {
                        Arguments: [
                        Expr.List { Items: var pair, Tail: null }]
                    } join
                }, var test,
                    Expr.Match { Pattern: Erlang.Pattern.Variable extra, Value: Expr.Call prepare },
                    Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Fun { SelfName: null } closure },
                    Expr.Call consume]
                || !DistinctBindings(
                    first,
                    second,
                    rows,
                    combined,
                    extra,
                    bound
                ) || !MatchesVariables(pair, first, second)
                || ReadCheckedEffect(
                    test,
                    combined,
                    first,
                    second,
                    rows
                ) is not { } check
                || !MatchesVariables(prepare.Arguments, second) || !MatchesVariables(consume.Arguments, bound, rows)
                || new[] { join, prepare, consume }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var names = new[] { first.Name, second.Name, rows.Name, combined.Name, extra.Name };
            var bindings = names.ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            try
            {
                if (!ClosureCaptures.Capture(closure, bindings).Keys.ToHashSet(StringComparer.Ordinal)
                    .SetEquals([first.Name, second.Name, extra.Name]))
                {
                    return false;
                }
            }
            catch (NotSupportedException)
            {
                return false;
            }

            EmitFrameAllocation(3, 3, 2 * ConsHeapWords);
            for (int i = 0; i < 3; i++)
            {
                SaveOutgoingX(2 - i, i);
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 0);
            var (previous, reject) = Check(check, EmitBranchCall(join, location));
            ReloadOutgoingY(1, 0);
            var next = EmitBranchCall(prepare, previous);
            var savedVariables = variables;
            var savedOrder = entryCaptureOrder;
            variables = new Dictionary<string, int>(StringComparer.Ordinal) { [first.Name] = 2, [second.Name] = 1 };
            entryCaptureOrder = new Dictionary<string, int>(StringComparer.Ordinal) { [first.Name] = 0, [second.Name] = 1, [extra.Name] = 2 };
            owner.EmitClosureAllocation(3, 1, 1);
            EmitGeneralClosure(closure, heapChecked: true, x0Capture: extra.Name);
            variables = savedVariables;
            entryCaptureOrder = savedOrder;
            ReloadOutgoingY(0, 1);
            EmitBranchTail(consume, 3, next);
            Raise(
                check,
                previous,
                reject,
                3
            );

            return true;

            (BeamSourceLocation Location, int Failure) Check(CheckedEffect action, BeamSourceLocation start)
            {
                var line = EmitBranchCall(action.Call, start);
                int accept = Label();
                int bad = Label();
                owner.Op(ExactNotEqualTest, LabelTag, accept);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(action.Second);
                owner.Op(ExactEqualTest, LabelTag, bad);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(action.First);
                Mark(accept);

                return (line, bad);
            }

            void Raise(
                CheckedEffect action,
                BeamSourceLocation start,
                int label,
                int frame
            )
            {
                Mark(label);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitBranchTail(action.Raise, frame, start);
            }
        }
    }
}
