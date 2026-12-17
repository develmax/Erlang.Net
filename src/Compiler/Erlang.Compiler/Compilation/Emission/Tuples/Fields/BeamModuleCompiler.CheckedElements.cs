using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool MatchesTruth(Expr expression) =>
            expression is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } };

        private Integer? ReadAssertedInteger(Expr expression, Erlang.Pattern.Variable value)
        {
            if (expression is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso, Left: var test, Right: Expr.Binary
                    {
                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer bound }
                    } comparison
                } || tested.Name != value.Name || !IsUnaryBif(test, AutoImportNames.IsInteger, value))
            {
                return null;
            }

            return comparison.Operator switch
            {
                ErlangOperators.GreaterOrEqual => bound,
                ErlangOperators.Greater when bound.Value >= long.MinValue && bound.Value < long.MaxValue
                    => Term.I((long)bound.Value + 1),
                _ => null
            };
        }

        private void EmitAssertedInteger(int register, Integer lower, int reject)
        {
            EmitProjectionTest(IsInteger, register, reject);
            owner.Op(IsGreaterOrEqual, LabelTag, reject);
            owner.EmitTypedRegister(register, IntegerTypeBits);
            owner.LiteralOperand(lower);
        }

        private void EmitFalseMatch(int fail, Expr.Match assertion)
        {
            Mark(fail);
            owner.EmitLine(assertion.SourceLine == 0 ? location
                : new BeamSourceLocation(assertion.PreprocessorFile ?? location.File, assertion.SourceLine));
            owner.instructions.WriteByte(BadMatch);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False));
        }

        private bool ReadIntegerAssertion(Expr.Match match, Erlang.Pattern.Variable variable, out Integer lower)
        {
            lower = null!;
            if (match.Pattern is not Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                || IsWildcard(variable) || ReadAssertedInteger(match.Value, variable) is not { } bound)
            {
                return false;
            }

            lower = bound;

            return true;
        }

        private bool TryEmitCheckedElements(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var result },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable last], Tail: null }],
                    Body: Expr.Match singleton
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable value], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Sequence { Items: [Expr.Match assertion, Expr.Call { Module: null, DynamicRemote: false } recur] }
                }]
                || !IsEmptyListPattern(empty) || !MatchesTruth(result)
                || !ReadIntegerAssertion(singleton, last, out var endBound)
                || !ReadIntegerAssertion(assertion, value, out var lower)
                || !DistinctBindings(value, rest) || recur.Function != function.Name || !MatchesVariables(recur.Arguments, rest))
            {
                return false;
            }

            int more = Label();
            int nil = Label();
            int finish = Label();
            int badEnd = Label();
            int badHead = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitNilTest(XRegisterTag, 0, more);
            EmitAssertedInteger(1, endBound, badEnd);
            JumpTo(finish);
            Mark(more);
            EmitAssertedInteger(1, lower, badHead);
            EmitPreparedTail(recur, location);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            Mark(finish);
            owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.True));
            EmitFalseMatch(badEnd, singleton);
            EmitFalseMatch(badHead, assertion);

            return true;
        }
    }
}
