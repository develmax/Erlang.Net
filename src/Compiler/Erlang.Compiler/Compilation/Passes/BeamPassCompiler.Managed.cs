using System.Text;
using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Compiler.Passes;

internal sealed partial class BeamPassCompiler
{
    // CompileModuleFile is the C# backend. It shares the EPP, transform
    // and lint stages with bytecode emission, then consumes source forms.
    internal static ModuleDefinition ReadManagedModule(
        string path,
        BeamIncludeResolver resolver,
        BeamReleaseBuildProfile? buildProfile
    ) => OnWorkerAsync(() =>
    {
        var profile = buildProfile ?? DefaultProfile(path);
        var (metadata, _) = ReadSource(
            path,
            null,
            resolver,
            profile
        );
        Term forms = metadata.AbstractForms ?? throw new NotSupportedException(PassDiagnostics.MissingForms);

        return ManagedForms(ToValue(forms), profile);
    }).GetAwaiter().GetResult();

    // The string parser deliberately does not run the preprocessor. Read
    // Erlang forms directly, so a transform cannot implicitly enable EPP.
    internal static ModuleDefinition TransformSource(string source, string path) => OnWorkerAsync(() =>
    {
        var input = PassSourceFiles.Input.FromText(source, path);
        var forms = new List<object>();
        object location = new object[] { 1L, 1L };
        while (true)
        {
            object scanned = input.Scan(location, Empty);
            if (scanned is object[] { Length: 2 } end && end[0] is PassEof)
            {
                forms.Add(end);
                break;
            }

            if (scanned is not object[] { Length: 3 } tokens || tokens[0] is not PassOk)
            {
                throw PassDiagnostics.ParseFailed(Show(scanned), input.Offset(location));
            }

            object parsed = Pass_erl_parse.Run_parse_form_1(tokens[1]);
            if (parsed is not object[] { Length: 2 } form || form[0] is not PassOk)
            {
                throw PassDiagnostics.ParseFailed(Show(parsed), input.Offset(location));
            }

            forms.Add(form[1]);
            location = tokens[2];
        }

        return ManagedForms(From(forms), DefaultProfile(path));
    }).GetAwaiter().GetResult();

    private static ModuleDefinition ManagedForms(object forms, BeamReleaseBuildProfile profile)
    {
        var pipeline = new BeamPassCompiler(forms, ExpandOptions(profile));
        pipeline.Transform(null, null);
        pipeline.Lint(profile, false);

        // The C# syntax tree is distinct from Erlang abstract format.
        // Project the actual transformed forms through OTP's pretty printer.
        var source = new StringBuilder();
        foreach (object form in Each(pipeline.code))
        {
            if (form is object[] { Length: 2 } marker && marker[0] is PassEof or PassWarning
                || form is object[] { Length: 4 } attribute && attribute[0] is PassAttribute && attribute[2] is PassFile)
            {
                continue;
            }

            object text = Pass_erl_pp.ManagedForm(form, Empty);
            source.Append(Chars(Builtin(PassLists, PassFlatten, [text])));
        }

        return Parser.ParseTransformedForms(source.ToString());
    }
}
