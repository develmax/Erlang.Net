// SPDX-License-Identifier: Apache-2.0
// The pinned compile:preprocess_asm_forms/1 collects the functions and annotations.
// Keep file-level diagnostics before running the same post-codegen passes as Erlang source.
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Compiler.Passes;

internal sealed partial class BeamPassCompiler
{
    internal static byte[] CompileAssembly(
        string assemblyPath,
        BeamReleaseBuildProfile profile,
        string? companionPath,
        BeamIncludeResolver? companionResolver
    ) => OnWorker(() =>
    {
        string name = Path.GetFileNameWithoutExtension(assemblyPath);
        var forms = ConsultAssembly(assemblyPath, profile);
        if (forms is not
            [
                TupleTerm { Items: [Atom { Name: PassModule }, Atom module] },
                TupleTerm { Items: [Atom { Name: ExportsAttribute }, var exportList] },
                TupleTerm { Items: [Atom { Name: PassAttributes }, var attributeList] },
                TupleTerm { Items: [Atom { Name: PassLabels }, Integer labelCount] },
                ..
            ] || labelCount.Value < 2 || labelCount.Value > int.MaxValue)
        {
            throw BeamAssemblyDiagnostics.InvalidHeader;
        }

        if (module.Name != name)
        {
            throw BeamAssemblyDiagnostics.InvalidModule;
        }

        var pendingExports = new HashSet<(string Name, int Arity)>();
        foreach (Term exported in ReadAssemblyList(exportList))
        {
            if (exported is not TupleTerm { Items: [Atom function, Integer arity] }
                || !IsAssemblyArity(arity) || !pendingExports.Add((function.Name, (int)arity.Value)))
            {
                throw BeamAssemblyDiagnostics.InvalidHeader;
            }
        }

        var attributes = new List<ModuleAttribute>();
        foreach (Term attribute in ReadAssemblyList(attributeList))
        {
            if (attribute is not TupleTerm { Items: [Atom key, var value] })
            {
                throw BeamAssemblyDiagnostics.InvalidHeader;
            }

            attributes.Add(new(key.Name, value));
        }

        int labelsCount = (int)labelCount.Value;
        var labels = new HashSet<int>();
        var functions = new HashSet<(string Name, int Arity)>();
        var entries = new HashSet<int>();
        for (int index = 4; index < forms.Count; index++)
        {
            Term term = forms[index];
            if (term is TupleTerm { Items: [Atom { Name: PassFunction }, Atom function, Integer arity, Integer entry] })
            {
                if (!IsAssemblyArity(arity) || entry.Value < 1 || entry.Value >= labelsCount
                    || !functions.Add((function.Name, (int)arity.Value)) || !entries.Add((int)entry.Value))
                {
                    throw BeamAssemblyDiagnostics.InvalidFunctions;
                }

                pendingExports.Remove((function.Name, (int)arity.Value));
                continue;
            }

            if (functions.Count == 0)
            {
                throw BeamAssemblyDiagnostics.InvalidFunctions;
            }

            if (term is TupleTerm { Items: [Atom { Name: PassLabel }, Integer label] }
                && (label.Value < 1 || label.Value >= labelsCount || !labels.Add((int)label.Value)))
            {
                throw BeamAssemblyDiagnostics.InvalidFunctions;
            }

            if (term is Atom op && !BeamOpcodeCatalog.All.Any(item =>
                item.Name == op.Name && item.Arity == 0 && !item.Obsolete && item.Opcode != BeamEmissionFormat.EndCode))
            {
                throw BeamAssemblyDiagnostics.Instruction(op.Name, 0);
            }

        }

        if (pendingExports.Count != 0 || entries.Count == 0 || !entries.IsSubsetOf(labels))
        {
            throw BeamAssemblyDiagnostics.InvalidFunctions;
        }

        Term? companion = null;
        if (companionPath is not null)
        {
            var (metadataForSource, _) = ReadSource(
                companionPath,
                null,
                companionResolver,
                profile with { RecordedSourceFile = Path.GetFileName(companionPath) }
            );
            companion = metadataForSource.AbstractForms;
            if (companion is null || !Cons.Items(companion).Any(form => form is TupleTerm
                {
                    Items: [Atom { Name: PassAttribute }, _, Atom { Name: PassModule }, Atom declared]
                } && declared.Name == name))
            {
                throw BeamAssemblyDiagnostics.InvalidModule;
            }
        }

        BeamModuleMetadata metadata = BeamReleaseMetadataWriter.BuildAssembly(attributes, profile, companion);
        try
        {
            object pair = Pass_compile.Run_preprocess_asm_forms_1(ToValue(Cons.From(forms)));
            var pipeline = new BeamPassCompiler(Element(pair, 2), ExpandOptions(profile));
            pipeline.AssembleInstructions();
            byte[] image = pipeline.Write(false, metadata, profile.CompilerVersion);
            _ = BeamModule.Prepare(image);

            return image;
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or Fault)
        {
            throw BeamAssemblyDiagnostics.InvalidImage(error.Message);
        }
    });

    // compile:consult_asm reads literal Erlang terms as file:consult/1
    // would. erl_parse:parse_term rejects executable expressions.
    private static IReadOnlyList<Term> ConsultAssembly(string path, BeamReleaseBuildProfile profile)
    {
        Current!.Files = new PassSourceFiles(
            path,
            null,
            null,
            profile
        );
        var input = new PassSourceFiles.Input(
            path,
            Path.GetFileName(path),
            File.ReadAllBytes(path),
            false
        );
        _ = Pass_epp.Run_set_encoding_2(input, PassUtf8);
        var forms = new List<Term>();
        object location = 1L;
        while (true)
        {
            object scanned = input.Scan(location, Empty);
            if (scanned is object[] { Length: 2 } end && end[0] is PassEof)
            {
                return forms;
            }

            if (scanned is not object[] { Length: 3 } tokens || tokens[0] is not PassOk
                || Pass_erl_parse.Run_parse_term_1(tokens[1]) is not object[] { Length: 2 } term
                || term[0] is not PassOk)
            {
                throw BeamAssemblyDiagnostics.InvalidTerm(Int(location));
            }

            forms.Add(ToTerm(term[1]));
            location = tokens[2];
        }
    }

    private static bool IsAssemblyArity(Integer arity) => arity.Value >= 0 && arity.Value <= BeamWire.MaximumArity;

    private static Term[] ReadAssemblyList(Term items)
    {
        var result = new List<Term>();
        while (items is Cons cons)
        {
            result.Add(cons.Head);
            items = cons.Tail;
        }

        return items is Nil ? result.ToArray() : throw BeamAssemblyDiagnostics.Operand(items);
    }
}
