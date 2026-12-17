using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitBoundSingletonChoice(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Literal { Value: Atom symbol } },
                        Expr.Match { Pattern: Erlang.Pattern.Variable baseName, Value: Expr.Call find },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable filename, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.List { Tail: null, Items: [Expr.Variable root, ..] } segments]
                            } assemble
                        },
                        Expr.Case
                        {
                            Value: Expr.Call read, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.List
                                    {
                                        Tail: null, Items: [
                                    Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom kind },
                                        Erlang.Pattern.Variable id, Erlang.Pattern.Variable data]
                                        }]
                                    }]
                                }],
                                Body: Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Arguments: [Expr.Literal key, Expr.Literal position,
                                    Expr.Variable objectName]
                                    } lookup, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                        Erlang.Pattern.Literal { Value: Atom matched }, Erlang.Pattern.Tuple
                                            {
                                                Items: [
                                            Erlang.Pattern.Literal { Value: Atom field }, Erlang.Pattern.Variable input]
                                            }]
                                        }],
                                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom ok }, Expr.Call project] }
                                    },
                                    { Guard: null, Patterns: [var any], Body: var missing }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Tuple
                                {
                                    Items: [
                                Expr.Literal outer, Expr.Tuple { Items: [Expr.Literal inner, Expr.Variable reason] }]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    name,
                    baseName,
                    filename,
                    data,
                    input
                ) || !DistinctBindings(
                    name,
                    baseName,
                    filename,
                    error
                )
                || !MatchesVariables(find.Arguments, name) || root.Name != baseName.Name || !MatchesVariables(read.Arguments, filename)
                || id.Name != name.Name || objectName.Name != data.Name || !MatchesVariables(project.Arguments, input)
                || !IsWildcard(any) || !TryFoldSourceConstant(missing, out var absent) || reason.Name != error.Name
                || new[] { find, assemble, read, lookup, project }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }
            var tail = new List<Term>();
            foreach (var segment in segments.Items.Skip(1))
            {
                if (TryFoldSourceConstant(segment, out var value))
                {
                    tail.Add(value);
                }
                else if (segment is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Call
                    {
                        Function: AutoImportNames.AtomToList
                    } convert, Right: var end
                }
                    && owner.ResolvesErlangBif(convert) && MatchesVariables(convert.Arguments, name) && TryFoldSourceConstant(end, out var suffix))
                {
                    tail.Add(ErlangOperatorValues.Binary(
                        ErlangOperators.Append,
                        Term.String(symbol.Name),
                        suffix,
                        context: null
                    ));
                }
                else
                {
                    return false;
                }
            }
            int unavailable = Label();
            int rejected = Label();
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(symbol, 0);
            var at = EmitBranchCall(find, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Term.List(tail.ToArray()));
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(assemble, at);
            at = EmitBranchCall(read, at);
            owner.EmitRecordTest(
                rejected,
                XRegisterTag,
                0,
                success,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitNonemptyList(1, rejected);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitRecordTest(
                rejected,
                XRegisterTag,
                2,
                kind,
                3
            );
            owner.EmitNilTest(XRegisterTag, 1, rejected);
            owner.EmitTuplePart(2, 1, 1);
            owner.EmitAtomTest(1, symbol.Name, rejected);
            owner.EmitTuplePart(2, 2, 2);
            owner.EmitConstant(position.Value, 1);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(lookup, at);
            owner.EmitRecordTest(
                unavailable,
                XRegisterTag,
                0,
                matched,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitRecordTest(
                unavailable,
                XRegisterTag,
                0,
                field,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(project, at);
            EmitTaggedRegisterResult(ok);
            owner.EmitFrameReturn(0);
            Mark(unavailable);
            owner.EmitConstant(absent, 0);
            owner.EmitFrameReturn(0);
            Mark(rejected);
            EmitOwnedRecordHeap(6, 1);
            foreach (var tag in new[] { inner.Value, outer.Value })
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
            }
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
