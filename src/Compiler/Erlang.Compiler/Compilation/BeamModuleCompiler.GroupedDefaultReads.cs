using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DefaultedRead(
            string Bound,
            Expr.Call Call,
            Term Key,
            Term Fallback
        );

        // Read options in source order; the calls need not be pure or
        // interchangeable. A completed batch replaces its oldest temporary.
        // The input dies at the final call, allowing the last saved value
        // to move into its slot before trimming the frame.
        private bool TryEmitGroupedDefaultReads(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source],
                    Body: Expr.Sequence
                    {
                        Items: [
                            ..,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                            },
                            Value: Expr.Call { Arguments.Count: 0 } fallback
                        } check,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable latest,
                            Value: Expr.Call { Arguments: [var name, Expr.Variable input, Expr.Variable dynamicDefault] } final
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable combined, Value: Expr.List suffix },
                            Expr.Tuple terminal]
                    } body
                }]
                || !DistinctBindings(
                    source,
                    value,
                    latest,
                    combined
                ) || !BindColumnCall(ref fallback)
                || !BindColumnCall(ref final) || !TryFoldSourceConstant(name, out var key)
                || input.Name != source.Name || dynamicDefault.Name != value.Name)
            {
                return false;
            }

            var names = new HashSet<string>([source.Name, value.Name, latest.Name, combined.Name], StringComparer.Ordinal);
            var before = new List<DefaultedRead>();
            var after = new List<DefaultedRead>();
            string? kept = null;
            Expr.List? prefix = null;
            foreach (var statement in body.Items.SkipLast(4))
            {
                if (statement is not Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var rhs }
                    || IsWildcard(bound) || !names.Add(bound.Name))
                {
                    return false;
                }

                if (prefix is null && rhs is Expr.List list)
                {
                    kept = bound.Name;
                    prefix = list;
                    continue;
                }

                if (rhs is not Expr.Call { Arguments: [var lookup, Expr.Variable options, var initial] } read
                    || options.Name != source.Name || !BindColumnCall(ref read)
                    || !TryFoldSourceConstant(lookup, out var option) || !TryFoldSourceConstant(initial, out var defaultValue))
                {
                    return false;
                }

                (prefix is null ? before : after).Add(new(
                    bound.Name,
                    read,
                    option,
                    defaultValue
                ));
            }

            int frame = after.Count + 2;
            if (prefix is null || kept is null || before.Count < 2 || after.Count == 0
                || before.Count > frame || frame >= FirstReservedXRegister
                || new Expr[] { prefix, suffix, terminal }.SelectMany(LocalFunctionEntries.Walk)
                    .Any(e => e is not (Expr.Literal or Expr.Variable or Expr.List or Expr.Tuple))
                || terminal.Items.Count(e => e is Expr.Variable selected && selected.Name == combined.Name) != 1)
            {
                return false;
            }

            var saved = before.SkipLast(1).Select((read, i) => (read.Bound, Slot: frame - 2 - i))
                .ToDictionary(pair => pair.Bound, pair => pair.Slot, StringComparer.Ordinal);
            if (ReadCallArgumentConstructions(
                [prefix],
                -1,
                saved,
                inputs: new Dictionary<string, int> { [before[^1].Bound] = 0 }
            ) is not { Live: 1, Moves.Count: 0, Loads.Count: 0, Constants.Count: 0 } first
                || first.Constructions[^1] is not
                {
                    Register: 0, IsTuple: false, MapLive: null,
                    Operands: [{ Literal: null } head, { Literal: null } tail]
                })
            {
                return false;
            }

            saved.Clear();
            saved.Add(kept, frame - 3);
            for (int i = 0; i < after.Count; i++)
            {
                saved.Add(after[i].Bound, i == after.Count - 1 ? frame - 2 : after.Count - 2 - i);
            }

            if (ReadCallArgumentConstructions(
                [terminal],
                -1,
                saved,
                inputs: new Dictionary<string, int> { [latest.Name] = 0 },
                bindings: [(combined.Name, suffix)]
            ) is not { Live: 1 } product)
            {
                return false;
            }

            int failure = Label();
            EmitFrameAllocation(1, frame);
            EmitFrameInitialization(0, frame - 1);
            SaveOutgoingX(0, frame - 1);
            var previous = location;
            for (int i = 0; i < before.Count; i++)
            {
                EmitRead(before[i], initial: i == 0, clear: false);
                if (i + 1 < before.Count)
                {
                    SaveOutgoingX(0, frame - 2 - i);
                }
            }

            EmitOwnedRecordHeap(first.Constructions.Sum(item => item.HeapWords), first.Live);
            EmitCallArgumentConstructions(
                first with
                {
                    Constructions = first.Constructions.SkipLast(1).ToList()
                },
                -1,
                heapChecked: true
            );
            EmitFormatCons(
                head.Tag,
                head.Register,
                tail.Tag,
                tail.Register,
                frame - 2,
                YRegisterTag
            );

            for (int i = 0; i < after.Count; i++)
            {
                EmitRead(after[i], initial: false, clear: i == 0);
                SaveOutgoingX(0, after.Count - 1 - i);
            }

            previous = EmitBranchCall(fallback, previous);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(frame - 1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                frame - 1
            );
            EmitRangeTrim(1, frame - 1);
            owner.EmitConstant(key, 0);
            EmitBranchCall(final, previous);
            EmitCallArgumentConstructions(product, -1);
            owner.EmitFrameReturn(frame - 1);
            EmitColumnMatchFailure(
                failure,
                check,
                XRegisterTag,
                0
            );

            return true;

            void EmitRead(DefaultedRead read, bool initial, bool clear)
            {
                if (initial)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }
                else
                {
                    ReloadOutgoingY(frame - 1, 1);
                }

                owner.EmitConstant(read.Fallback, 2);
                if (clear && before.Count > 2)
                {
                    EmitFrameInitialization(frame - before.Count, frame - 2);
                }

                owner.EmitConstant(read.Key, 0);
                previous = EmitBranchCall(read.Call, previous);
            }
        }
    }
}
