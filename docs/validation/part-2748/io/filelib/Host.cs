using System.Text;
using Erlang;
using Erlang.Tests;

internal static class Host
{
    public static async Task Run(string mode, byte[]? image)
    {
        var path = Path.GetFullPath("..");
        var expected = File.ReadAllBytes(Path.Combine(path,"host.etf"));
        var output = new List<Term>();
        int failures = 0;
        int errors = 0;
        var counts = new SortedDictionary<string,int>();
        var collect = new FunctionTerm(2, (_, args) => ValueTask.FromResult<Term>(new Cons(args[0],args[1])));
        foreach (var batch in Cons.Items(ExternalTermFormat.Decode(expected)).Cast<TupleTerm>().Chunk(64))
        {
            await FilelibContract.Run(image, async context =>
            {
                FilelibContract.Require(LocalApplicationHost.Attach(context.Runtime) is not null);
                foreach (TupleTerm test in batch)
                {
                    string module = ((Atom)test.Items[0]).Name;
                    string function = ((Atom)test.Items[1]).Name;
                    var args = Cons.Items(test.Items[2]).ToArray();
                    var mfa = $"{module}:{function}/{args.Length}";
                    counts[mfa] = counts.GetValueOrDefault(mfa) + 1;
                    if ((module,function) is not (("filelib", "wildcard" or "is_file" or "is_dir" or "is_regular" or "file_size"
                            or "last_modified" or "fold_files" or "find_file" or "find_source" or "safe_relative_path"
                            or "ensure_dir" or "ensure_path")
                        or ("file" or "prim_file","list_dir" or "list_dir_all" or "read_link" or "read_link_all" or "make_dir")
                        or ("erl_prim_loader","list_dir" or "read_file_info" or "read_link_info")))
                        throw new InvalidDataException("Unexpected host operation");
                    if (function is "ensure_dir" or "ensure_path" or "make_dir")
                    {
                        string target = args[0] is BitString bytes ? Encoding.UTF8.GetString(bytes.ToArray()) : Term.Text(args[0]);
                        if (target is not ("changes/a/b/file" or "changes/c/d" or "changes/c/d/e" or "changes/a" or "changes/f"
                                or "changes/plain" or "changes/plain/child" or "changes/plain/data")
                            || File.GetAttributes("changes").HasFlag(FileAttributes.ReparsePoint))
                            throw new InvalidDataException("Unexpected write path");
                    }
                    if (function == "fold_files" && args[3] is Atom { Name:"collect" })
                        args[3] = collect;
                    Term observed;
                    try
                    {
                        var value = await context.Runtime.Modules.Call(context,module,function,args);
                        observed = Term.Tuple(Term.A("ok"),value);
                    }
                    catch(ErlangException error)
                    {
                        errors++;
                        observed = Term.Tuple(Term.A(error.ExceptionClass),error.Reason,error.StackTraceTerm);
                    }
                    output.Add(Term.Tuple(test.Items[0],test.Items[1],test.Items[2],observed));
                    if (!observed.Equals(test.Items[3]))
                    {
                        failures++;
                        Console.WriteLine($"{mode} mismatch {output.Count} {module}:{function}/{args.Length}");
                    }
                }
            },create:true);
        }
        var actual = ExternalTermFormat.Encode(Cons.From(output));
        Console.WriteLine($"{mode} {output.Count} live observations, {failures} mismatches");
        File.WriteAllBytes(Path.Combine(path,mode+"-host.etf"),actual);
        FilelibContract.Require(failures == 0 && actual.SequenceEqual(expected));
        File.WriteAllText(Path.Combine(path,mode+"-host.json"),
            System.Text.Json.JsonSerializer.Serialize(new {total=output.Count,errors,failures,counts}));
    }
}
