using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private (Atom Tag, int Width, Expr.Call Next, string Comparison)? ReadListTagPredicate(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } record],
                        Tail: Erlang.Pattern.Variable rest
                    }], Body: Expr.Call next
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable value],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                        Left: Expr.Variable subject, Right: var empty
                    } compare
                }]
                || IsWildcard(rest) || IsWildcard(value) || !record.Items.Skip(1).All(IsWildcard)
                || !HasOrdinaryClosedTryTarget(next) || next.Function != function.Name || !MatchesVariables(next.Arguments, rest)
                || subject.Name != value.Name || !TryFoldSourceConstant(empty, out var literal) || literal is not Nil)
            {
                return null;
            }

            return (tag, record.Items.Count, next, compare.Operator);
        }

        private bool TryEmitListTagPredicate(FunctionDefinition function)
        {
            if (recursiveClosure is not null || ReadListTagPredicate(function) is not { } check)
            {
                return false;
            }

            int other = Label();
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitDetailRecordTest(
                1,
                check.Width,
                check.Tag,
                other
            );
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(check.Next, location);
            Mark(other);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, check.Comparison, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitTupleFieldCons(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable target, Erlang.Pattern.Variable value],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Setelement, Arguments: [
                          Expr.Literal { Value: Integer destination }, Expr.Variable source,
                          Expr.List
                        {
                            Items: [Expr.Variable head],
                            Tail: Expr.Call
                            {
                                Function: AutoImportNames.Element,
                                Arguments: [Expr.Literal { Value: Integer }, Expr.Variable tuple]
                            } read
                        }]
                    } update
                }]
                || !DistinctBindings(target, value) || source.Name != target.Name || tuple.Name != target.Name
                || head.Name != value.Name || !owner.ResolvesErlangBif(read) || !owner.ResolvesErlangBif(update))
            {
                return false;
            }

            EmitStackElement(
                read,
                XRegisterTag,
                0,
                2,
                location
            );
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(destination, 0);
            EmitPreparedTail(update with
            {
                Module = ErlangModuleNames.Module
            }, CallLocation(read, location));

            return true;
        }

        // The recursive predicate has only boolean results. On the true
        // edge keep the two outer fields, and replace the innermost
        // call by its X0 result before allocating the full tuple chain.
        private bool TryEmitListPredicateConstruction(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable error,
                        Erlang.Pattern.Variable items, Erlang.Pattern.Variable last],
                    Body: Expr.Case
                    {
                        Value: Expr.Call test, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var ok },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Call { Arguments: [Expr.Call project, var detail] } reject
                        }]
                    }
                }]
                || !DistinctBindings(
                    first,
                    error,
                    items,
                    last
                ) || !MatchesVariables(test.Arguments, items)
                || !HasOrdinaryClosedTryTarget(test) || ReadListTagPredicate(localFunctions[(test.Function, 1)]) is null
                || !MatchesVariables(project.Arguments, error) || !HasOrdinaryClosedTryTarget(project)
                || !HasOrdinaryClosedTryTarget(reject) || !TryFoldSourceConstant(detail, out var reason))
            {
                return false;
            }

            var expanded = ExpandStackRecords(ok);
            if (expanded is not Expr.Tuple
                || LocalFunctionEntries.Walk(expanded).OfType<Expr.Call>().ToArray() is not [var action]
                || !MatchesVariables(action.Arguments, items) || !BindActionCall(ref action)
                || action.Module is null && !HasOrdinaryClosedTryTarget(action)
                || LocalFunctionEntries.Walk(expanded).OfType<Expr.Variable>().Count(v => v.Name == items.Name) != 1)
            {
                return false;
            }

            var build = ReadCallArgumentConstructions(
                [Rewrite(expanded)],
                -1,
                new Dictionary<string, int> { [first.Name] = 1, [last.Name] = 0 },
                inputs: new Dictionary<string, int> { [items.Name] = 0 }
            );
            if (build is not { Moves.Count: 0, Loads.Count: 0, Constants.Count: 0 })
            {
                return false;
            }

            int failed = Label();
            EmitBranchFrame(function.Arity, 0);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(test, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, failed);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            EmitBranchCall(action, at);
            EmitCallArgumentConstructions(build, -1);
            owner.EmitFrameReturn(2);
            Mark(failed);
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(function.Arity, 0);
            at = EmitBranchCall(project, at);
            owner.EmitConstant(reason, 1);
            EmitProtectedProjectionTail(reject, 0, at);

            return true;

            Expr Rewrite(Expr value) => value switch
            {
                Expr.Tuple tuple => tuple with { Items = tuple.Items.Select(Rewrite).ToArray() },
                Expr.Call => new Expr.Variable(items.Name),
                _ => value
            };
        }
    }
}
