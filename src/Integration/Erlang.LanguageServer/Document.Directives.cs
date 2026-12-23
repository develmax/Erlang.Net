using Erlang.Compiler;

namespace Erlang.LanguageServer;

internal sealed partial class Document
{
    internal record Declaration(
        string Path,
        Token Name,
        string Detail,
        string[] Fields
    );
    public string FilePath { get; }
    public HashSet<string> Headers { get; } = [];
    public bool MissingHeader { get; private set; }
    public Dictionary<string, Declaration> Declarations { get; } = [];
    public HashSet<Function> Exports { get; } = [];
    public Dictionary<(string Name, int Arity), string> Imports { get; } = [];
    public List<Token> Tokens { get; private set; } = [];
    public HashSet<int> Inactive { get; } = [];
    private readonly Dictionary<string, string> aliases = [];
    private readonly HashSet<string> defined = ["MODULE", "LINE", "FILE", "OTP_RELEASE", "FUNCTION_NAME", "FUNCTION_ARITY"];
    private int includeCount;

    private List<Token> Process(
        Workspace workspace,
        string path,
        string text,
        int depth
    )
    {
        var tokens = Lexer.Scan(text);
        if (depth == 0) Tokens = tokens;
        var active = new List<Token>();
        var branches = new Stack<(bool Parent, bool Taken)>();
        bool enabled = true;
        int start = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind is not ("dot" or "eof")) continue;
            var form = tokens.GetRange(start, i - start + 1);
            start = i + 1;
            string directive = form.Count > 2 && form[0].Text == "-" ? form[1].Text : "";
            var arg = form.ElementAtOrDefault(3);
            string name = arg?.Text ?? "";
            if (directive is "ifdef" or "ifndef" or "if")
            {
                bool test = directive switch
                {
                    "ifdef" => defined.Contains(name),
                    "ifndef" => !defined.Contains(name),
                    _ => Condition(form)
                };
                branches.Push((enabled, test));
                enabled &= test;
                continue;
            }
            if (directive == "elif" && branches.TryPop(out var previous))
            {
                bool next = !previous.Taken && Condition(form);
                branches.Push((previous.Parent, previous.Taken || next));
                enabled = previous.Parent && next;
                continue;
            }
            if (directive == "else" && branches.TryPeek(out var branch))
            {
                enabled = branch.Parent && !branch.Taken;
                continue;
            }
            if (directive == "endif" && branches.TryPop(out branch))
            {
                enabled = branch.Parent;
                continue;
            }
            if (!(depth == 0 && directive is not ("define" or "undef" or "include" or "include_lib") ? Active(form, enabled) : enabled))
            {
                if (depth == 0) foreach (var token in form) Inactive.Add(token.Start);
                continue;
            }
            if (depth == 0) active.AddRange(form);
            if (arg == null) continue;
            switch (directive)
            {
                case "module" when depth == 0:
                    Module = name;
                    aliases["MODULE"] = name;
                    break;
                case "include":
                case "include_lib":
                    if (arg.Kind != "string" || depth >= 24 || ++includeCount > 128)
                    {
                        MissingHeader = true;
                        break;
                    }
                    if (workspace.Include(path, name, directive == "include_lib") is { } header)
                    {
                        Headers.Add(header.Path);
                        try
                        {
                            Process(
                                workspace,
                                header.Path,
                                header.Text,
                                depth + 1
                            );
                        }
                        catch (CompileException)
                        {
                            MissingHeader = true;
                        }
                    }
                    else MissingHeader = true;
                    break;
                case "undef":
                    defined.Remove(name);
                    aliases.Remove(name);
                    Declarations.Remove("?" + name);
                    break;
                case "define":
                    defined.Add(name);
                    Declarations["?" + name] = new(
                        path,
                        arg,
                        text[form[0].Start..form[^1].End],
                        []
                    );
                    if (form.Count == 8 && form[5].Kind is "atom" or "quoted_atom" or "integer") aliases[name] = form[5].Text;
                    break;
                case "record":
                    var fields = new List<string>();
                    int level = 0;
                    for (int j = 5; j < form.Count; j++)
                    {
                        if (form[j].Text is "{" or "(" or "[" or "<<") level++;
                        else if (form[j].Text is "}" or ")" or "]" or ">>") level--;
                        else if (level == 1 && form[j - 1].Text is "{" or "," && form[j].Kind == "atom") fields.Add(form[j].Text);
                    }
                    Declarations["#" + name] = new(
                        path,
                        arg,
                        text[form[0].Start..form[^1].End],
                        fields.ToArray()
                    );
                    break;
                case "export":
                case "import":
                case "spec":
                case "compile":
                    for (int j = 3; j + 2 < form.Count; j++)
                    {
                        if (form[j + 1].Text != "/" || !int.TryParse(form[j + 2].Text, out int arity)) continue;
                        var fn = form[j];
                        var key = new Function(directive == "import" ? name : Module, fn.Text, arity);
                        if (directive == "export") Exports.Add(key);
                        if (directive == "import") Imports[(fn.Text, arity)] = name;
                        if (depth == 0) Symbols.Add(new(
                            key,
                            false,
                            fn.Start,
                            fn.End
                        ));
                    }
                    break;
            }
        }

        return active;
    }

    public string Resolve(string module) => module.StartsWith('?') ? aliases.GetValueOrDefault(module[1..], module) : module;

    private bool Condition(List<Token> form)
    {
        var expression = form.Skip(3).Take(form.Count - 5).Select(t => t.Text).ToArray();
        if (expression is ["defined", "(", var symbol, ")"]) return defined.Contains(symbol);
        if (expression is ["not", "defined", "(", var absent, ")"]) return !defined.Contains(absent);
        if (expression is [var value]) return value == "true";
        if (expression is not ["?", var name, ..]) return false;
        string? left = name == "OTP_RELEASE" ? "29" : aliases.GetValueOrDefault(name);
        if (expression.Length == 2) return left == "true";
        if (expression.Length != 4 || left == null) return false;
        string right = expression[3];
        if (expression[2] is "=:=" or "==") return left == right;
        if (expression[2] is "=/=" or "/=") return left != right;
        if (!int.TryParse(left, out int a) || !int.TryParse(right, out int b)) return false;

        return expression[2] switch
        {
            ">=" => a >= b,
            "=<" => a <= b,
            ">" => a > b,
            "<" => a < b,
            _ => false
        };
    }

    public int TokenAt(int offset)
    {
        int low = 0, high = Tokens.Count - 1;
        while (low <= high)
        {
            int mid = low + (high - low) / 2;
            var t = Tokens[mid];
            if (offset < t.Start) high = mid - 1;
            else if (offset >= t.End) low = mid + 1;
            else return mid;
        }

        return -1;
    }

    public string? DeclarationKey(int index)
    {
        if (index < 1) return null;
        string prefix = Tokens[index - 1].Text;
        if (prefix is "?" or "#") return prefix + Tokens[index].Text;
        if (index >= 3 && Tokens[index - 3].Text == "-")
        {
            if (Tokens[index - 2].Text == "define") return "?" + Tokens[index].Text;
            if (Tokens[index - 2].Text == "record") return "#" + Tokens[index].Text;
        }

        return null;
    }
}
