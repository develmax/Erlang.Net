using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedClosureMap(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [MapPattern map], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                {
                                    Arguments: [Expr.Fun
                                    {
                                        SelfName: null, Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Variable item], Body: Expr.Call
                                            {
                                                DynamicRemote: false,
                                                Arguments: [Expr.Variable element, Expr.Variable captured]
                                            }
                                        }]
                                    } closure, Expr.Variable values]
                                } transform
                            },
                    Expr.Call { Arguments: [Expr.Variable rows, Expr.Call { Arguments: [Expr.Variable context, Expr.Variable key] } convert, ..] } tail]
                        }
                    }]
                || ReadAtomMapFields(map) is not { Length: 3 } fields || !DistinctBindings([result, .. fields.Select(pair => pair.Variable)])
                || item.Name != element.Name || IsWildcard(item) || captured.Name != key.Name || item.Name == captured.Name
                || result.Name != rows.Name || !new[] { transform, convert, tail }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            var order = new[] { values.Name, context.Name, key.Name };
            if (!fields.Select(pair => pair.Variable.Name).ToHashSet(StringComparer.Ordinal).SetEquals(order))
                return false;

            var suffix = new List<Term>();
            foreach (var expression in tail.Arguments.Skip(2))
            {
                if (!TryFoldSourceConstant(expression, out var value))
                    return false;

                suffix.Add(value);
            }

            EmitProjectionTest(IsMap, 0, failure);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                fields.Select(field =>
                (field.Key, XRegisterTag, 1 + Array.IndexOf(order, field.Variable.Name))).ToArray()
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(1, 4, 1);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(3, 1);
            EmitProjectedEnvironment(closure, [(captured.Name, XRegisterTag, 3)]);
            var at = EmitBranchCall(transform, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(convert, at);
            if (suffix.Count > 0)
                owner.EmitConstant(suffix[0], 2);

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            for (int i = 1; i < suffix.Count; i++)
                owner.EmitConstant(suffix[i], i + 2);

            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(tail, 1, at);

            return true;
        }

        private void EmitProjectedEnvironment(Expr.Fun closure, (string Name, int Tag, int Index)[] captures)
        {
            var prior = variables;
            var order = entryCaptureOrder;
            try
            {
                variables = captures.Where(item => item.Tag == YRegisterTag)
                    .ToDictionary(item => item.Name, item => item.Index, StringComparer.Ordinal);
                entryCaptureOrder = captures.Select((item, index) => (item.Name, index))
                    .ToDictionary(item => item.Name, item => item.index, StringComparer.Ordinal);
                var registers = captures.Where(item => item.Tag == XRegisterTag)
                    .ToDictionary(item => item.Name, item => item.Index, StringComparer.Ordinal);
                EmitGeneralClosure(closure, heapChecked: true, captureRegisters: registers);
            }
            finally
            {
                variables = prior;
                entryCaptureOrder = order;
            }
        }
    }
}
