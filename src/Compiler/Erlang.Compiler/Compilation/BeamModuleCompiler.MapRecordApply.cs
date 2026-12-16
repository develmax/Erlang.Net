using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasClosedMapSource(FunctionDefinition function, int index = 0)
        {
            if (owner.HasMapEntryFact((function.Name, function.Arity), index))
            {
                return true;
            }

            bool seed = false;

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (call.Arguments[index] is not Expr.Variable value)
                {
                    return false;
                }
                foreach (var clause in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(clause, call))
                    {
                        continue;
                    }

                    if (clause.Patterns.OfType<AliasPattern>().Any(alias =>
                        TryReadPatternAlias(alias, out var input, out var shape)
                        && shape is MapPattern && input.Name == value.Name))
                    {
                        seed = true;

                        return true;
                    }

                    return caller == function && clause.Patterns[index] is Erlang.Pattern.Variable parameter
                        && value.Name == parameter.Name;
                }

                return false;
            }
            ) && seed;
        }

        private sealed record ProjectedMethod(
            Expr.Call Invoke,
            Expr.RecordAccess Access,
            string Receiver,
            Atom Method,
            Expr.Apply Argument,
            string Callback
        );

        private ProjectedMethod? ReadProjectedMethod(Expr expression)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [
                        Expr.RecordAccess { Value: Expr.Variable record } read,
                        Expr.Literal { Value: Atom method },
                        Expr.List list
                    ]
                } invoke || !IsApplyBif(invoke))
            {
                return null;
            }

            var args = new List<Expr>();
            Expr? rest = list;
            while (rest is Expr.List cons)
            {
                args.AddRange(cons.Items);
                rest = cons.Tail;
            }

            return rest is null or Expr.Literal { Value: Nil }
                && args is [Expr.Variable receiver, Expr.Apply { Function: Expr.Variable fun } callback]
                && receiver.Name == record.Name && receiver.Name != fun.Name
                    ? new ProjectedMethod(
                        invoke,
                        read,
                        receiver.Name,
                        method,
                        callback,
                        fun.Name
                    ) : null;
        }

        private void EmitProjectedApply(ProjectedMethod call, int slot, int? tailFrame)
        {
            // The module field is pure after the record check. Delay only its
            // projection until after the callback, preserving both failure sites.
            owner.Op(CallFun, BeamWire.UnsignedTag, call.Argument.Arguments.Count);
            EmitSavedRecordField(slot, call.Access.Index, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(call.Method, 3);
            owner.MoveToX0(YRegisterTag, slot);
            if (tailFrame is int frame)
            {
                owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, frame);
            }
            else
            {
                EmitFrameInitialization(slot, slot + 1);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            }
        }

        private bool TryEmitMapRecordApply(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null } clause])
            {
                return false;
            }

            Expr.Match? read = null;
            Expr.Call? measure = null;
            Expr.Case choice;
            MapPattern pattern;
            string? state = null;
            string? payload = null;
            string? size = null;
            if (clause.Patterns is [MapPattern map] && clause.Body is Expr.Case direct)
            {
                choice = direct;
                pattern = map;
            }
            else if (clause.Patterns is [Erlang.Pattern.Variable input, Erlang.Pattern.Variable argument]
                && clause.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: MapPattern lookup, Value: Expr.Variable source } binding,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable total, Value: Expr.Call
                        {
                            Function: AutoImportNames.IolistSize, Arguments: [Expr.Variable item]
                        } count
                    },
                    Expr.Case measured
                ]
                } && DistinctBindings(input, argument, total) && source.Name == input.Name
                && item.Name == argument.Name && owner.ResolvesErlangBif(count))
            {
                choice = measured;
                pattern = lookup;
                state = input.Name;
                payload = argument.Name;
                size = total.Name;
                read = binding;
                measure = count;
            }
            else
            {
                return false;
            }

            if (ReadAtomMapFields(pattern) is not { } fields || fields.Length != function.Arity + 1
                || !DistinctBindings(fields.Select(pair => pair.Variable).ToArray())
                || fields.Any(pair => pair.Variable.Name == state || pair.Variable.Name == payload || pair.Variable.Name == size)
                || ReadProjectedMethod(choice.Value) is not { } call || call.Argument.SourceLine != call.Invoke.SourceLine
                || call.Access.SourceLine != call.Invoke.SourceLine
                || choice.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }], Body: var body },
                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable same }
                ] || IsWildcard(other) || other.Name != same.Name || other.Name == state || other.Name == size
                || other.Name == payload || fields.Any(pair => pair.Variable.Name == other.Name))
            {
                return false;
            }

            int receiver = Array.FindIndex(fields, pair => pair.Variable.Name == call.Receiver);
            int callback = Array.FindIndex(fields, pair => pair.Variable.Name == call.Callback);
            if (receiver < 0 || callback < 0)
            {
                return false;
            }

            void Lookup(int failure)
            {
                if (!HasClosedMapSource(function))
                {
                    EmitMapTypeTest(0, failure);
                }
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    failure,
                    fields.Select((pair, i) =>
                    (pair.Key, XRegisterTag, function.Arity + i)).ToArray()
                );
            }

            var tag = Term.A(call.Access.Name);
            var line = CallLocation(call.Invoke, location);
            if (read is null)
            {
                if (body is not Expr.Literal { Value: Atom returned } || !success.Equals(returned)
                    || call.Argument.Arguments.Count != 0)
                {
                    return false;
                }

                int info = owner.nextLabel - 2;
                int failed = Label();
                Lookup(info);
                owner.EmitRecordTest(
                    failed,
                    XRegisterTag,
                    receiver + 1,
                    tag,
                    call.Access.Arity
                );
                EmitFrameAllocation(3, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    receiver + 1,
                    YRegisterTag,
                    0
                );
                owner.MoveToX0(XRegisterTag, callback + 1);
                owner.EmitCallLine(call.Invoke, location);
                EmitProjectedApply(call, 0, 1);
                Mark(failed);
                owner.Op(BadRecord, XRegisterTag, receiver + 1);

                return true;
            }

            if (call.Argument.Arguments is not [Expr.Variable actual] || actual.Name != payload
                || body is not Expr.Tuple
                {
                    Items: [
                    Expr.Literal response,
                    Expr.Map
                    {
                        Base: Expr.Variable target, Fields: [
                            {
                                Exact: true, Key: Expr.Literal { Value: Atom changed },
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                                    Left: Expr.Variable prior, Right: Expr.Variable length
                                } adjustment
                            }
                    ]
                    }
                ]
                } || target.Name != state || length.Name != size
                || !fields.Any(pair => pair.Variable.Name == prior.Name && pair.Key.Equals(changed))
                || prior.Name == call.Callback || prior.Name == call.Receiver)
            {
                return false;
            }

            int counter = Array.FindIndex(fields, pair => pair.Variable.Name == prior.Name);
            int reject = Label();
            int badRecord = Label();
            int badMatch = Label();
            Lookup(badMatch);
            EmitFrameAllocation(5, 6);
            EmitFrameInitialization(0, 1);
            for (int index = 0; index < fields.Length; index++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    index + 2,
                    YRegisterTag,
                    index + 1
                );
            }
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                4
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                5
            );
            owner.MoveToX0(XRegisterTag, 1);
            EmitEntryCall(new EntryCall(
                measure!,
                ErlangModuleNames.Module,
                [],
                []
            ));
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitRecordTest(
                badRecord,
                YRegisterTag,
                receiver + 1,
                tag,
                call.Access.Arity
            );
            owner.MoveRegister(
                YRegisterTag,
                callback + 1,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 4);
            EmitFrameInitialization(4, 5, callback + 1);
            owner.EmitCallLine(call.Invoke, CallLocation(measure!, location));
            EmitProjectedApply(call, receiver + 1, null);
            owner.EmitAtomTest(0, success.Name, reject);
            var previous = line;
            owner.EmitArithmeticLine(adjustment.SourceLine, ref previous);
            EmitCheckedArithmetic(adjustment.Operator, 0);
            owner.Operand(YRegisterTag, counter + 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                lower: 0,
                registerTag: YRegisterTag
            );
            owner.Operand(XRegisterTag, 0);
            EmitMapInstruction(
                true,
                0,
                5,
                1,
                1,
                sourceTag: YRegisterTag
            );
            owner.LiteralOperand(changed);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(response.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(6);
            Mark(reject);
            owner.EmitFrameReturn(6);
            Mark(badRecord);
            if (previous != line)
            {
                owner.EmitLine(line);
            }
            owner.Op(BadRecord, YRegisterTag, receiver + 1);
            Mark(badMatch);
            if (read.SourceLine > 0 && read.SourceLine != line.Line)
            {
                owner.EmitLine(new BeamSourceLocation(read.PreprocessorFile, read.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
