namespace Erlang.Compiler;

internal static class BeamParseTransformForms
{
    // OTP compile:clean_parse_transforms removes a scalar parse-transform
    // attribute entirely, but preserves a list-valued attribute even if empty.
    // Keep expression term instances intact for the direct importer.
    internal static Term RemoveDeclarations(Term forms)
    {
        var cleaned = new List<Term>();
        foreach (Term form in Cons.Items(forms))
        {
            if (form is TupleTerm { Items: [Atom kind, var annotation, Atom option, var values] }
                && kind.Name == "attribute" && option.Name == ModuleAttributeNames.Compile)
            {
                if (IsDeclaration(values))
                {
                    continue;
                }

                if (values is Cons or Nil)
                {
                    var entries = Cons.Items(values).ToArray();
                    var kept = entries.Where(entry => !IsDeclaration(entry)).ToArray();
                    if (kept.Length != entries.Length)
                    {
                        cleaned.Add(Term.Tuple(
                            kind,
                            annotation,
                            option,
                            Cons.From(kept)
                        ));
                        continue;
                    }
                }
            }

            cleaned.Add(form);
        }

        return Cons.From(cleaned);
    }

    private static bool IsDeclaration(Term term) =>
        term is TupleTerm { Items: [Atom { Name: CompilerOptionNames.ParseTransform }, _] };
}
