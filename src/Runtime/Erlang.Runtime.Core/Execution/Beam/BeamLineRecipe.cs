using System.Runtime.CompilerServices;
using System.Text;

namespace Erlang;

// Only a decoded Line entry can carry a recipe. The weak identity key
// never keeps code alive. Neither a structurally equal guest list nor a
// foreign owned value can select this path.
internal sealed class BeamLineRecipe
{
    private static readonly ConditionalWeakTable<Term, BeamLineRecipe> entries = new();
    private readonly Term fileKey = Term.A(ErlangSourceLocationNames.File);
    private readonly Term lineKey = Term.A(ErlangSourceLocationNames.Line);
    private readonly Term[] characters;
    private readonly Term line;

    private BeamLineRecipe(string file, int number)
    {
        characters = file.EnumerateRunes().Select(rune => (Term)Term.I(rune.Value)).ToArray();
        line = Term.I(number);
    }

    internal static Term Decode(string file, int number)
    {
        var recipe = new BeamLineRecipe(file, number);
        var entry = Term.List(
            Term.Tuple(recipe.fileKey, Cons.From(recipe.characters)),
            Term.Tuple(recipe.lineKey, recipe.line)
        );
        entries.Add(entry, recipe);

        return entry;
    }

    internal static BeamLineRecipe? Find(Term entry)
        => entries.TryGetValue(entry, out var recipe) ? recipe : null;

    // Called under the destination heap gate. Every child is an immediate
    // created by this decoder or a newly allocated node in this exact heap.
    internal Term Materialize(ProcessTermHeap heap)
    {
        Term file = Nil.Value;
        for (int index = characters.Length - 1; index >= 0; index--)
            file = heap.CreateCons(characters[index], file);
        Term filePair = heap.CreateTuple([fileKey, file]);
        Term linePair = heap.CreateTuple([lineKey, line]);

        return heap.CreateCons(filePair, heap.CreateCons(linePair, Nil.Value));
    }
}
