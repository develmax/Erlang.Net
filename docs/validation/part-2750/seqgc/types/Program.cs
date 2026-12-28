using Erlang;
using System.Reflection;
using System.Security.Cryptography;

var assembly = typeof(BeamModule).Assembly;
var importType = assembly.GetType("Erlang.BeamExternalImport", true)!;
var arg = assembly.GetType("Erlang.BeamListArgument", true)!;
var proof = assembly.GetType("Erlang.BeamListCallFailureProof", true)!;
var conflict = proof.GetMethod("Conflict", BindingFlags.Static | BindingFlags.NonPublic)!;
var classify = proof.GetMethod("Classify", BindingFlags.Static | BindingFlags.NonPublic)!;
var tuple = Term.Tuple(Term.A("a"), Term.A("b"));
var tags = new Dictionary<string, Term>
{
    ["empty"] = Nil.Value,
    ["proper"] = Term.List(Term.A("x")),
    ["pairs"] = Term.List(tuple),
    ["improper"] = new Cons(Term.A("x"), Term.A("tail")),
    ["integer"] = Term.I(3),
    ["unary"] = new FunctionTerm(1, (_, _) => throw new InvalidOperationException()),
    ["binaryfun"] = new FunctionTerm(2, (_, _) => throw new InvalidOperationException()),
    ["atom"] = Term.A("not_a_list"),
    ["tuple"] = tuple
}.ToDictionary(pair => pair.Key, pair => classify.Invoke(null, [pair.Value])!);
tags["unknown"] = Enum.Parse(arg, "Any");
var cases = new HashSet<string>();
var signatures = new HashSet<(string, int)>();
int agreements = 0, omitted = 0, unsafeAdmissions = 0;
using var details = new StreamWriter("projection.tsv");
foreach (string line in File.ReadLines("list-types.tsv"))
{
    var cells = line.Split('\t');
    int arity = int.Parse(cells[1]);
    if (arity is < 1 or > 3 || cells.Length != 3 + arity || cells[2] is not ("no" or "maybe") || !cases.Add(line))
        throw new InvalidDataException(line);
    var import = Activator.CreateInstance(importType, "lists", cells[0], arity)!;
    signatures.Add((cells[0], arity));
    var values = cells.Skip(3).Select(s => tags[s]).Concat(Enumerable.Repeat(tags["unknown"], 3)).Take(3).ToArray();
    bool actual = (bool)conflict.Invoke(null, [import, ..values])!;
    if (actual == (cells[2] == "no")) ++agreements;
    else if (actual) ++unsafeAdmissions;
    else ++omitted;
    details.WriteLine($"{(actual ? "no" : "maybe")}\t{line}");
}
Console.WriteLine($"Runtime {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location)))}");
Console.WriteLine($"signatures {signatures.Count} cases {cases.Count} agreements {agreements} conservative {omitted} unsupported-proof {unsafeAdmissions}");
if (signatures.Count != 30 || cases.Count != 8670 || unsafeAdmissions != 0 || omitted != 0) throw new InvalidDataException();
