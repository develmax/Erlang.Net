using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // An alias from the enclosing function head dominates the creation
        // of a direct fun. Resolve it by expression identity. Stop at scope
        // boundaries (nested funs, generators and named recursive closures).
        private EventRecord? ReadLexicalRecordCapture(FunctionDefinition function, string name)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || owner.OnLoadFunction is not null
                || recursiveClosure is not { SelfName: null, GuardFailure: null, LexicalOwner: { } parent } closure
                || function.Clauses is not [{ Guard: null, Body: var body } lifted]
                || !lifted.Patterns.TakeLast(closure.CaptureCount).OfType<Erlang.Pattern.Variable>()
                    .Any(parameter => parameter.Name == name))
            {
                return null;
            }

            foreach (var row in parent.Clauses)
            {
                var record = row.Patterns.Select(ReadEventRecord).FirstOrDefault(candidate => candidate?.Alias?.Name == name);
                if (record is not null && Creates(row.Body))
                {
                    return record;
                }
            }

            return null;

            bool Creates(Expr current) => current switch
            {
                Expr.Fun { SelfName: null, Clauses: [{ Guard: null } source] } =>
                    ReferenceEquals(source.Body, body) && source.Patterns.Count + closure.CaptureCount == function.Arity
                    && !source.Patterns.SelectMany(Semantics.Variables).Contains(name),
                Expr.Match match => Creates(match.Value),
                Expr.Call { DynamicRemote: false } invoke => invoke.Arguments.Any(Creates),
                Expr.Sequence sequence => sequence.Items.Any(Creates),
                Expr.Case choice => choice.Clauses.Any(branch => Creates(branch.Body)),
                _ => false
            };
        }

        private static bool ReadsCapturedRecord(Expr.RecordAccess access, EventRecord record) =>
            record.Alias is { } state && access.Value is Expr.Variable input && input.Name == state.Name
            && access.Name == record.Tag.Name && access.Arity == record.Count && access.Index > 0 && access.Index < access.Arity;

        private bool TryEmitCapturedReceiverScope(FunctionDefinition function)
        {
            if (recursiveClosure is null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable state, Erlang.Pattern.Variable source, Erlang.Pattern.Variable argument],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call open,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable receiver, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable input, Expr.RecordAccess read, var option]
                            } make
                        }, _, ..]
                    } sequence
                }]
                || !DistinctBindings(
                    state,
                    source,
                    argument,
                    receiver
                ) || !MatchesVariables(open.Arguments, source)
                || !TryResolveOrdinaryCallTarget(open, out _) || !TryResolveOrdinaryCallTarget(make, out _)
                || ReadLexicalRecordCapture(function, state.Name) is not { } record || !ReadsCapturedRecord(read, record)
                || input.Name != argument.Name || !TryFoldSourceConstant(option, out var key))
            {
                return false;
            }

            var uses = new List<(Expr.Call Call, List<(int, Term)> Constants)>();
            foreach (var item in sequence.Items.Skip(2))
            {
                if (item is not Expr.Call { Arguments: [Expr.Variable first, ..] } call
                    || first.Name != receiver.Name || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                var constants = new List<(int, Term)>();
                for (int i = 1; i < call.Arguments.Count; i++)
                {
                    if (!TryFoldSourceConstant(call.Arguments[i], out var constant))
                    {
                        return false;
                    }

                    constants.Add((i, constant));
                }

                uses.Add((call, constants));
            }

            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(open, location);
            EmitSavedRecordField(1, read.Index, 1);
            owner.EmitConstant(key, 2);
            ReloadOutgoingY(0, 0);
            ClearDetailSlots(1);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(make, at);
            SaveOutgoingX(0, 0);
            for (int i = 0; i < uses.Count; i++)
            {
                var stage = uses[i];
                owner.EmitOrderedTailMoves([], stage.Constants, i == 0 ? [] : [(0, 0)]);
                if (i == uses.Count - 1)
                {
                    EmitProtectedProjectionTail(stage.Call, 1, at);
                }
                else
                {
                    at = EmitBranchCall(stage.Call, at);
                }
            }

            return true;
        }

        private bool TryEmitCapturedProjectionChain(FunctionDefinition function)
        {
            if (recursiveClosure is null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable state, ..], Body: Expr.Sequence sequence
                } row]
                || !HasUnconditionalParameters(row) || row.Patterns.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || ReadLexicalRecordCapture(function, state.Name) is not { } record
                || sequence.Items is not [.., Expr.Call { Arguments: [var target, var source] } prepare,
                    Expr.Call { Arguments: [Expr.Variable objectName, var supplied] } attach,
                    Expr.Call
                {
                    Arguments: [Expr.Variable root, Expr.Tuple
                    {
                        Items: [
                        Expr.Variable left, Expr.Variable right]
                    }, var extra, ..]
                } finish]
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(attach, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || objectName.Name != receiver.Name || root.Name != receiver.Name)
            {
                return false;
            }

            var names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(item => item.Name).ToArray();
            int x = Array.IndexOf(names, left.Name);
            int y = Array.IndexOf(names, right.Name);
            if (x < 2 || y < 2 || x == y)
            {
                return false;
            }

            int field = -1;
            int before = -1;
            int after = -1;
            Expr.Call? prefix = null;
            Term? value = null;
            (Expr.Call Call, List<(int, Term)> Constants)? tail = null;
            var suffix = new List<(int, Term)>();
            if (target is Expr.RecordAccess read && supplied is Expr.RecordAccess again
                && ReadsCapturedRecord(read, record) && ReadsCapturedRecord(again, record)
                && read.Index == again.Index && names.Length == 4 && sequence.Items.Count == 3)
            {
                field = read.Index;
                if (ReadClosed(extra) is not { } computed)
                {
                    return false;
                }

                tail = computed;
                for (int i = 3; i < finish.Arguments.Count; i++)
                {
                    if (!TryFoldSourceConstant(finish.Arguments[i], out var constant))
                    {
                        return false;
                    }

                    suffix.Add((i, constant));
                }
            }
            else if (target is Expr.Variable input && supplied is Expr.Variable repeat && input.Name == repeat.Name
                && names.Length == 6 && sequence.Items is [Expr.Call
                {
                    Arguments: [
                    Expr.Variable initial, Expr.Variable first]
                } start, _, _, _] && initial.Name == receiver.Name
                && TryResolveOrdinaryCallTarget(start, out _) && extra is Expr.RecordAccess access
                && ReadsCapturedRecord(access, record) && finish.Arguments.Count == 3)
            {
                before = Array.IndexOf(names, first.Name);
                after = Array.IndexOf(names, input.Name);
                if (before < 2 || after < 2 || new HashSet<int> { x, y, before, after }.Count != 4)
                {
                    return false;
                }

                prefix = start;
                field = access.Index;
            }
            else
            {
                return false;
            }

            var sourceCall = ReadClosed(source);
            if (sourceCall is null && (prefix is not null || !TryFoldSourceConstant(source, out value)))
            {
                return false;
            }

            int spill = prefix is null ? 0 : 1;
            int frame = 4 + spill;
            EmitFrameAllocation(names.Length, frame);
            if (prefix is not null)
            {
                SaveOutgoingX(after, 0);
            }

            SaveOutgoingX(x, spill);
            SaveOutgoingX(y, spill + 1);
            SaveOutgoingX(0, spill + 2);
            SaveOutgoingX(1, spill + 3);
            var at = location;
            if (prefix is not null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    before,
                    XRegisterTag,
                    1
                );
                at = EmitBranchCall(prefix, at);
            }

            if (sourceCall is { } nested)
            {
                owner.EmitOrderedTailMoves([], nested.Constants);
                at = EmitBranchCall(nested.Call, at);
                if (prefix is not null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                }
                else
                {
                    EmitSavedRecordField(3, field, 1);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }
            }
            else
            {
                owner.EmitTuplePart(1, field, 0);
                owner.EmitConstant(value!, 1);
            }

            at = EmitBranchCall(prepare, at);
            if (prefix is not null)
            {
                ReloadOutgoingY(0, 1);
            }
            else
            {
                EmitSavedRecordField(3, field, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    3
                );
            }

            // The target's last use retires its slot. The closure result
            // still needs both tuple inputs and the original receiver.
            EmitRangeTrim(1, --frame);
            ReloadOutgoingY(frame - 2, 0);
            at = EmitBranchCall(attach, at);
            if (tail is { } make)
            {
                owner.EmitOrderedTailMoves([], make.Constants);
                at = EmitBranchCall(make.Call, at);
            }

            EmitOwnedRecordHeap(3, tail is null ? 0 : 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, prefix is null ? 2 : 0);
            owner.Operand(YRegisterTag, prefix is null ? 0 : 1);
            if (tail is null)
            {
                EmitSavedRecordField(frame - 1, field, 2);
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitOrderedTailMoves([], suffix);
            }

            ReloadOutgoingY(frame - 2, 0);
            EmitProtectedProjectionTail(finish, frame, at);

            return true;

            (Expr.Call Call, List<(int, Term)> Constants)? ReadClosed(Expr expression)
            {
                if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return null;
                }

                var constants = new List<(int, Term)>();
                for (int i = 0; i < call.Arguments.Count; i++)
                {
                    if (!TryFoldSourceConstant(call.Arguments[i], out var literal))
                    {
                        return null;
                    }

                    constants.Add((i, literal));
                }

                return (call, constants);
            }
        }
    }
}
