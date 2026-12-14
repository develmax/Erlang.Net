using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TaggedRead(
            Expr.Match Match,
            Expr.Call Call,
            Term Key,
            Term Position,
            string Source,
            Atom Outer,
            Atom Inner,
            bool Single,
            string Destination
        );

        private TaggedRead? ReadTaggedRead(Expr expression, HashSet<string> names)
        {
            if (expression is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom outer }, Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom inner }, var result]
                        }]
                    },
                    Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Literal position, Expr.Variable input] } call
                } match
                || !names.Contains(input.Name) || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }
            bool singleton = result is Erlang.Pattern.List;
            var binding = result is Erlang.Pattern.List { Items: [var item], Tail: null } ? item : result;
            if (binding is not Erlang.Pattern.Variable variable || IsWildcard(variable) || !names.Add(variable.Name))
            {
                return null;
            }

            return new(
                match,
                call,
                key.Value,
                position.Value,
                input.Name,
                outer,
                inner,
                singleton,
                variable.Name
            );
        }

        private bool TryEmitSharedTaggedReads(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable receiver], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable table, Value: Expr.Call invoke }, ..,
                        Expr.Tuple { Items: [Expr.Variable key, Expr.List output] }]
                    } sequence
                }]
                || !DistinctBindings(receiver, table) || sequence.Items.Count < 6 || key.Name != receiver.Name
                || ReadFixedApply(invoke) is not (Expr.Variable module, Expr.Literal { Value: Atom method }, [])
                || module.Name != receiver.Name)
            {
                return false;
            }
            var names = new HashSet<string>(StringComparer.Ordinal) { receiver.Name, table.Name };
            var reads = new List<TaggedRead>();
            foreach (var expression in sequence.Items.Skip(1).SkipLast(1))
            {
                if (ReadTaggedRead(expression, names) is not { } read)
                {
                    return false;
                }
                reads.Add(read);
            }

            if (reads[0].Single || !reads[1].Single || reads.Skip(2).Any(read => read.Single)
                || reads[0].Source != table.Name || reads[1].Source != reads[0].Destination || reads[2].Source != reads[0].Destination
                || reads[3].Source != table.Name || reads.Skip(4).Where((read, i) => read.Source != reads[i + 3].Destination).Any()
                || ReadNamedResults(output, [reads[1].Destination, reads[2].Destination, reads[^1].Destination]) is not { } keys
                || !keys[1].Equals(reads[2].Inner))
            {
                return false;
            }
            int[] invalid = reads.Select(_ => Label()).Reverse().ToArray();
            EmitFrameAllocation(1, 4);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(0, 3);
            owner.EmitConstant(method, 1);
            var at = EmitPreparedApply(
                invoke,
                0,
                null,
                location
            );
            SaveOutgoingX(0, 2);
            for (int i = 0; i < reads.Count; ++i)
            {
                var read = reads[i];
                owner.EmitConstant(read.Position, 1);
                switch (i)
                {
                    case 0:
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            2
                        );
                        break;
                    case 1:
                    case 2:
                        ReloadOutgoingY(1, 2);
                        if (i == 2)
                        {
                            owner.EmitSlotKills([1]);
                        }
                        break;
                    case 3:
                        ReloadOutgoingY(2, 2);
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            2
                        );
                        EmitRangeTrim(1, 3);
                        break;
                }
                owner.EmitConstant(read.Key, 0);
                at = EmitBranchCall(read.Call, at);
                owner.EmitRecordTest(
                    invalid[i],
                    XRegisterTag,
                    0,
                    read.Outer,
                    2
                );
                if (i == 2)
                {
                    EmitSavedTupleField(
                        XRegisterTag,
                        0,
                        1,
                        1
                    );
                    owner.EmitRecordTest(
                        invalid[i],
                        YRegisterTag,
                        1,
                        read.Inner,
                        2
                    );

                    continue;
                }
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitRecordTest(
                    invalid[i],
                    XRegisterTag,
                    1,
                    read.Inner,
                    2
                );
                if (i == 0)
                {
                    EmitSavedTupleField(
                        XRegisterTag,
                        1,
                        1,
                        1
                    );
                }
                else if (read.Single)
                {
                    owner.EmitTuplePart(1, 1, 1);
                    owner.EmitNonemptyList(1, invalid[i]);
                    owner.EmitListParts(
                        1,
                        YRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitNilTest(XRegisterTag, 1, invalid[i]);
                }
                else if (i + 1 < reads.Count)
                {
                    owner.EmitTuplePart(1, 1, 2);
                }
            }
            // Reuse the checked nested pair when its tag is also the output key.
            EmitOwnedRecordHeap(3 * ConsHeapWords + 3 * 3, 2);
            owner.EmitTuplePart(1, 1, 0);
            EmitNamedResult(
                keys[2],
                XRegisterTag,
                0,
                0,
                null,
                0
            );
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            EmitNamedResult(
                keys[0],
                YRegisterTag,
                1,
                1,
                0,
                0
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            for (int i = reads.Count - 1; i >= 0; --i)
            {
                var match = reads[i].Match;
                if (i == reads.Count - 1 && at.Line == match.SourceLine && (match.PreprocessorFile is null || match.PreprocessorFile == at.File))
                {
                    Mark(invalid[i]);
                    owner.Op(BadMatch, XRegisterTag, 0);
                }
                else
                {
                    EmitRowFailure(
                        invalid[i],
                        match,
                        XRegisterTag,
                        0
                    );
                }
            }

            return true;
        }
    }
}
