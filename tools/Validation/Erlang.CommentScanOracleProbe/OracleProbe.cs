using Erlang;
using System.Text;
const string MalformedFixture = "Malformed oracle fixture: ";

try
{
    string dir = args[0];
    bool scanFiles = args.Length > 1;
    var choices = new List<RuntimeModuleSelection> {
    RuntimeModuleSelection.Managed("erlang"),
    RuntimeModuleSelection.Managed("lists"),
    RuntimeModuleSelection.Managed("unicode_util"),
    RuntimeModuleSelection.Managed("unicode", ["lists","unicode_util"]),
    RuntimeModuleSelection.Managed("string", ["erlang","lists","unicode","unicode_util"]),
    RuntimeModuleSelection.Managed("erl_comment_scan", ["string"]),
};
    if (scanFiles)
    {



    }
    var selection = new RuntimeLibrarySelection(choices);
    await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
        selection,
        new RuntimeLibraryStartupOptions(RuntimeNativePrimitives.InternalScalars413, bootstrapFileSystem: scanFiles),
        default
    );
    runtime.Modules.Register(
        "file",
        "read_file",
        1,
        (ctx, values) =>
    {
        string path = string.Concat(Cons.Items(values[0]).Cast<Integer>().Select(x => char.ConvertFromUtf32((int)x.Value)));
        Term result;
        try
        {
            if (Directory.Exists(path)) result = Term.Tuple(Term.A("error"), Term.A("eisdir"));
            else if (path.Length == 0) result = Term.Tuple(Term.A("error"), Term.A("enoent"));
            else result = Term.Tuple(Term.A("ok"), new BitString(File.ReadAllBytes(path)));
        }
        catch (FileNotFoundException)
        {
            result = Term.Tuple(Term.A("error"), Term.A("enoent"));
        }
        catch (DirectoryNotFoundException)
        {
            result = Term.Tuple(Term.A("error"), Term.A("enoent"));
        }

        return ValueTask.FromResult(result);
    }
    );
    runtime.Modules.Register(
        "error_logger",
        "error_msg",
        2,
        (ctx, values) =>
        ValueTask.FromResult<Term>(Term.A("ok"))
    );
    var finished = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
    runtime.Spawn(async context =>
    {
        try
        {
            int total = 0;
            int passed = 0;
            var corpus = ExternalTermFormat.Decode(File.ReadAllBytes(Path.Combine(dir, "erl_comment_scan_expected.etf")));
            foreach (Term test in Cons.Items(corpus))
            {
                if (test is not TupleTerm { Items: [Atom name, Atom function, var input, var expected] })
                    throw new Exception(MalformedFixture + test);
                if (scanFiles != function.Name.StartsWith("file", StringComparison.Ordinal)) continue;
                string fn = function.Name;
                if (fn == "file_binary_filename")
                {
                    fn = "file";
                    input = new BitString(Encoding.UTF8.GetBytes(Path.Combine(dir, name.Name + ".erl")));
                }
                else if (fn == "file" && name.Name == "missing")
                    input = Term.String(Path.Combine(dir, "absent-do-not-create.erl"));
                else if (fn == "file" && name.Name == "directory")
                    input = Term.String(dir);
                else if (input is BitString && fn == "file")
                {
                    input = Term.String(Path.Combine(dir, name.Name + ".erl"));
                }
                Term actual;
                try
                {
                    var result = await runtime.Modules.Call(
                        context,
                        "erl_comment_scan",
                        fn,
                        input
                    );
                    actual = Term.Tuple(Term.A("ok"), result);
                }
                catch (ErlangException e)
                {
                    actual = Term.Tuple(Term.A(e.ExceptionClass), e.Reason);
                }
                total++;
                if (actual.Equals(expected)) passed++;
                else Console.WriteLine($"{name}/{function}: expected {expected}, got {actual}");
            }
            Console.WriteLine($"Matched {passed}/{total} native OTP cases");
            finished.SetResult(total == passed ? 0 : 1);
        }
        catch (Exception e)
        {
            finished.SetException(e);
        }

        return Nil.Value;
    });

    return await finished.Task.WaitAsync(TimeSpan.FromSeconds(45));




}
catch (Exception failure)
{
    Console.Error.WriteLine(failure);

    return 2;
}
