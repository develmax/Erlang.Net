using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A command bound to a fresh variable can be propagated to both
        // uses. In particular do not remove a match against a parameter or
        // a variable already bound by a class or option expression.
        private bool TryEmitWxBoundCommand(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Body: Expr.Sequence
                    {
                        Items: [_, .., Expr.Call
                        {
                            Module: "wxe_util", Function: "queue_cmd", DynamicRemote: false,
                            Arguments: [.., Expr.Case environment, Expr.Variable issued]
                        } queue,
                    Expr.Call
                        {
                            Module: "wxe_util", Function: "rec", DynamicRemote: false,
                            Arguments: [Expr.Variable received]
                        } receive]
                    } body
                } clause]
                || issued.Name != received.Name || issued.Name == VariableScopeNames.Wildcard
                || clause.Patterns.SelectMany(Semantics.Variables).Contains(issued.Name)
                || !UsesFreshWxEnvironment(
                    environment,
                    clause.Patterns.SelectMany(Semantics.Variables)
                    .Concat(body.Items.OfType<Expr.Match>().SelectMany(match => Semantics.Variables(match.Pattern)))
                ))
                return false;

            var before = new List<Expr>();
            Expr.Literal? number = null;
            foreach (var item in body.Items.SkipLast(2))
            {
                if (item is Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Literal { Value: Integer } literal }
                    && name.Name == issued.Name)
                {
                    if (number is not null)
                        return false;

                    number = literal;
                    continue;
                }

                if (LocalFunctionEntries.Walk(item).Any(node => node is Expr.Variable variable && variable.Name == issued.Name
                    || node is Expr.Match match && Semantics.Variables(match.Pattern).Contains(issued.Name)))
                    return false;

                before.Add(item);
            }

            if (number is null || queue.Arguments.SkipLast(2).Any(item => item is not Expr.Variable input || input.Name == issued.Name))
                return false;

            before.Add(queue with { Arguments = [.. queue.Arguments.SkipLast(1), number] });
            before.Add(receive with { Arguments = [number] });
            var command = function with { Clauses = [clause with { Body = body with { Items = before.ToArray() } }] };

            return TryEmitWxStaticCommand(command) || TryEmitWxObjectCommand(command);
        }

        // All incoming arguments are consumed by the second call. Save the
        // initializer result in the first slot freed by reloading an argument.
        private bool TryEmitCheckedInitializer(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity < 2 || function.Arity >= BeamWire.MaximumArity
                || function.Clauses is not [
                {
                    Patterns: [var receiver, ..], Guard: { } guard, Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable instance, Value: Expr.Call { Arguments.Count: 0 } make },
                        Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call check } match,
                        Expr.Variable returned]
                    }
                } clause]
                || ReadEventRecord(receiver) is not { Alias: { } parent, Fields.Count: 0 } record
                || !IndependentVariables(clause.Patterns.Skip(1), parent, instance)
                || !DistinctBindings(parent, instance) || returned.Name != instance.Name
                || !HasOrdinaryClosedTryTarget(make) || !HasOrdinaryClosedTryTarget(check))
                return false;

            Erlang.Pattern.Variable[] arguments = [parent, .. clause.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>()];
            if (arguments.Any(IsWildcard) || !MatchesVariables(check.Arguments, [instance, .. arguments])
                || ReadForwardGuard(guard, arguments.Select(variable => variable.Name).ToArray()) is not { } tests)
                return false;

            int count = arguments.Length;
            int mismatch = Label();
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                failure
            );
            EmitForwardGuard(tests, failure);
            EmitFrameAllocation(count, count);
            for (int i = count - 1; i >= 0; i--)
                SaveOutgoingX(i, count - 1 - i);

            var at = EmitBranchCall(make, location);
            ReloadOutgoingY(count - 1, 1);
            SaveOutgoingX(0, count - 1);
            for (int i = 1; i < count; i++)
                ReloadOutgoingY(count - 1 - i, i + 1);

            EmitRangeTrim(count - 1, 1);
            at = EmitBranchCall(check, at);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            if (match.SourceLine == at.Line && (match.PreprocessorFile ?? at.File) == at.File)
            {
                Mark(mismatch);
                owner.Op(BadMatch, XRegisterTag, 0);
            }
            else
                EmitBinaryDetailBadMatch(mismatch, match, check);

            return true;
        }

        private static WxOption? ReadWxCallbackAdapter(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable input]
                    }]
                } || IsWildcard(input))
                return null;

            Expr expression = clause.Body;
            string passed = input.Name;
            Expr.Fun? wrapper = null;
            if (expression is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable output, Value: Expr.Fun
                        {
                            SelfName: null, Clauses: [
                            {
                                Guard: null, Body: Expr.Call
                                {
                                    DynamicRemote: false, Arguments: [
                            Expr.Apply { Function: Expr.Variable callback } invoke]
                                }
                            } adapter]
                        } lambda
                    }, var result]
                })
            {
                if (!DistinctBindings(input, output) || callback.Name != input.Name || adapter.Patterns.Count >= BeamWire.MaximumArity
                    || !IndependentVariables(adapter.Patterns, input)
                    || !MatchesVariables(invoke.Arguments, adapter.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                    || adapter.Patterns.Cast<Erlang.Pattern.Variable>().Any(IsWildcard))
                    return null;

                wrapper = lambda;
                expression = result;
                passed = output.Name;
            }

            if (expression is not Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Call convert] }
                || !label.Equals(tag) || !IsWxCallbackRegistration(convert, passed))
                return null;

            return new(
                tag,
                convert,
                Adapter: wrapper,
                CallbackParameter: input.Name
            );
        }
    }
}
