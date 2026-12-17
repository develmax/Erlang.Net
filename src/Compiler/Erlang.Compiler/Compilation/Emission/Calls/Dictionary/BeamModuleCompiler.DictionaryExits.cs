using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDictionaryContinuation(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts())
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var lookup }, Expr.Fun { SelfName: null } delayed]
                    }
                }]
                && !IsWildcard(bound) && ReadStaticDictionaryKey(lookup) is { } captured
                && HasClosureInputs(delayed, [bound], bound))
            {
                owner.EmitClosureAllocation(1, 0, 1);
                owner.EmitDictionaryLookup(0, captured);
                EmitGeneralClosure(delayed, heapChecked: true, captureRegisters: new Dictionary<string, int> { [bound.Name] = 0 });
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: var inputs, Body: Expr.Case
                    {
                        Value: var key,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal check], Body: Expr.Literal fallback },
                        { Guard: null, Patterns: [var other], Body: var work }]
                    }
                }] && IsWildcard(other) && ReadStaticDictionaryKey(key) is { } source)
            {
                if (inputs is [Erlang.Pattern.Variable arg] && !IsWildcard(arg)
                    && work is Expr.Call
                    {
                        Function: AutoImportNames.Put, Arguments: [Expr.Literal target,
                        Expr.Call { Arguments: [Expr.Variable initial, var next] } apply]
                    } put
                    && owner.ResolvesErlangBif(put) && initial.Name == arg.Name && ReadStaticDictionaryKey(next) is { } saved
                    && TryResolveOrdinaryCallTarget(apply, out _))
                {
                    int use = Label();
                    owner.EmitDictionaryLookup(1, source);
                    owner.Op(ExactEqualTest, LabelTag, use);
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(check.Value);
                    owner.EmitLiteralReturn(fallback.Value);
                    Mark(use);
                    EmitFrameAllocation(1, 0);
                    owner.EmitDictionaryLookup(1, saved);
                    var line = EmitBranchCall(apply, location);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(target.Value, 0);
                    EmitBranchTail(put, 0, line);

                    return true;
                }

                if (inputs.Count == 0 && work is Expr.Case
                    {
                        Value: var inner, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: Erlang.Pattern.Variable tail }],
                            Body: Expr.Call { Function: AutoImportNames.Put, Arguments: [Expr.Literal name, Expr.Variable rest] } update
                        },
                        { Guard: null, Patterns: [var nil], Body: Expr.Literal empty }]
                    } decision
                    && IndependentVariables([h, tail]) && !IsWildcard(tail) && tail.Name == rest.Name
                    && IsEmptyListPattern(nil) && empty.Value.Equals(fallback.Value)
                    && owner.ResolvesErlangBif(update) && ReadStaticDictionaryKey(inner) is { } listKey)
                {
                    int checkNil = Label();
                    int done = Label();
                    int invalid = Label();
                    owner.EmitDictionaryLookup(0, source);
                    owner.Op(ExactNotEqualTest, LabelTag, done);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(check.Value);
                    owner.EmitDictionaryLookup(0, listKey);
                    owner.EmitNonemptyList(0, checkNil);
                    owner.Op(GetTail, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitConstant(name.Value, 0);
                    EmitPreparedTail(update, location);
                    Mark(checkNil);
                    owner.EmitNilTest(XRegisterTag, 0, invalid);
                    Mark(done);
                    owner.EmitLiteralReturn(fallback.Value);
                    Mark(invalid);
                    owner.EmitLine(decision.SourceLine == 0 ? location : new BeamSourceLocation(decision.PreprocessorFile ?? location.File, decision.SourceLine));
                    owner.Op(CaseEnd, XRegisterTag, 0);

                    return true;
                }
            }

            return false;
        }

        private Term? ReadStaticDictionaryKey(Expr expression) =>
            expression is Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup
                && owner.ResolvesErlangBif(lookup) ? key.Value : null;
    }
}
