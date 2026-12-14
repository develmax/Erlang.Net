using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAtomPrefixProjection(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.Literal { Value: Atom kind },
                            Erlang.Pattern.List { Items: [var entry], Tail: { } ignored }
                        ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.AtomToList } convert,
                        Clauses: [
                            {
                                Guard: null,
                                Patterns: [Erlang.Pattern.List { Items: { Count: > 0 } prefix, Tail: Erlang.Pattern.Variable suffix }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Match { Pattern: var response, Value: Expr.Call process } match,
                                        Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                                        {
                                            Value: Expr.Variable arguments, Clauses: [
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.List
                                                {
                                                    Tail: null, Items: [
                                                        Erlang.Pattern.Variable first, ..]
                                                } exact], Body: Expr.Variable head
                                            },
                                            { Guard: null, Patterns: [var skip], Body: var fallback }
                                                ]
                                        }
                                    },
                                        Expr.Tuple { Items: [Expr.Variable value, Expr.Variable projected, var description] }
                                    ]
                                }
                            }]
                    } choice
                }
                ]
                || !IsEffectWildcard(ignored) || !IsEffectWildcard(skip) || exact.Items.Skip(1).Any(item => !IsEffectWildcard(item))
                || ReadActionShape(entry) is not
                {
                    Alias: null, Members: [
                    { Shape: Erlang.Pattern.Variable input } source, { Shape: Erlang.Pattern.Variable data } saved]
                } tuple
                || !MatchesVariables(convert.Arguments, [input])
                || convert.Module is null && entries.ContainsKey((convert.Function, 1))
                || (convert.Module ?? owner.ResolveExternalModule(convert.Function, 1)) != ErlangModuleNames.Module
                || prefix.Any(item => item is not Erlang.Pattern.Literal { Value: Integer code }
                    || code.Value < 0 || code.Value > ProperListEntryFacts.MaximumAtomCharacter)
                || !MatchesVariables(process.Arguments, [suffix]) || !BindActionCall(ref process)
                || ReadActionShape(response) is not
                {
                    Alias: null, Members: [
                    { Shape: Erlang.Pattern.List { Items: [var element], Tail: null } } list]
                } result
                || ReadActionShape(element) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable field } column] } itemRecord
                || !DistinctBindings(
                    input,
                    data,
                    suffix,
                    field,
                    selected,
                    first
                )
                || head.Name != first.Name || arguments.Name != data.Name || value.Name != field.Name || projected.Name != selected.Name
                || !TryFoldSourceConstant(fallback, out var missing) || !TryFoldSourceConstant(description, out var constant))
            {
                return false;
            }

            int other = Label();
            int badResult = Label();
            int badPrefix = Label();
            owner.EmitAtomTest(0, kind.Name, failure);
            owner.EmitNonemptyList(1, failure);
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            tuple.Check(this, 2, failure);
            EmitFrameAllocation(3, 1);
            owner.EmitTuplePart(2, source.Index, 0);
            SaveRequestField(2, saved.Index, 0);
            var at = EmitBranchCall(convert with
            {
                Module = ErlangModuleNames.Module
            }, location);
            // Preserve the complete source in X0 for case_end. A successful
            // atom_to_list/1 proves a bounded integer at each nonempty head.
            int current = 0;
            foreach (Erlang.Pattern.Literal character in prefix)
            {
                owner.EmitNonemptyList(current, badPrefix);
                owner.EmitListParts(
                    current,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.Op(ExactEqualTest, LabelTag, badPrefix);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    0,
                    ProperListEntryFacts.MaximumAtomCharacter
                );
                owner.LiteralOperand(character.Value);
                current = 2;
            }

            owner.MoveToX0(XRegisterTag, current);
            at = EmitBranchCall(process, at);
            result.Check(this, 0, badResult);
            owner.EmitTuplePart(0, list.Index, 1);
            owner.EmitNonemptyList(1, badResult);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            itemRecord.Check(this, 2, badResult);
            owner.EmitNilTest(XRegisterTag, 1, badResult);
            owner.EmitTuplePart(2, column.Index, 0);

            owner.Op(IsNonemptyList, LabelTag, other);
            owner.Operand(YRegisterTag, 0);
            owner.Op(GetList, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            for (int i = 1; i < exact.Items.Count; i++)
            {
                owner.EmitNonemptyList(2, other);
                owner.Op(GetTail, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 2);
            }

            owner.EmitNilTest(XRegisterTag, 2, other);
            ReturnTuple(true);
            Mark(other);
            ReturnTuple(false);

            Mark(badResult);
            if (match.SourceLine > 0 && (match.SourceLine != at.Line || (match.PreprocessorFile ?? location.File) != at.File))
            {
                owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
            }

            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(badPrefix);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            void ReturnTuple(bool found)
            {
                EmitOwnedRecordHeap(4, found ? 2 : 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 0);
                if (found)
                {
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    owner.LiteralOperand(missing);
                }

                owner.LiteralOperand(constant);
                owner.EmitFrameReturn(1);
            }
        }
    }
}
