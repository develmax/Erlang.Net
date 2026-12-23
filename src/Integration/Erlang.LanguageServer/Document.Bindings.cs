using Erlang.Compiler;

namespace Erlang.LanguageServer;

internal sealed partial class Document
{
    // A fun head introduces fresh bindings, even when the enclosing clause has
    // a variable with the same name. The body may capture the other outer names.
    private static List<Token> Bindings(List<Token> clause, Token selected, bool rename)
    {
        var scopes = new Stack<Dictionary<string, List<Token>>>();
        scopes.Push([]);
        List<Token>? target = null;
        bool head = false;
        bool unsafeScope = false;
        int level = 0;
        for (int i = 0; i < clause.Count; i++)
        {
            var t = clause[i];
            if (t.Kind == "keyword" && t.Text == "fun")
            {
                if (clause.ElementAtOrDefault(i + 1)?.Text != "(")
                {
                    unsafeScope = true;
                    continue;
                }
                scopes.Push([]);
                head = true;
                level = 0;
                continue;
            }
            if (t.Kind == "keyword" && t.Text == "end" && scopes.Count > 1)
            {
                scopes.Pop();
                continue;
            }
            if (head)
            {
                level += Nest(t);
                if (level == 0 && t.Text == ")") head = false;
                if (t.Text is "^" or "<<" or "{" or "[") unsafeScope = true;
            }
            if (t.Text is "||" or "?" or "receive" or "case" or "try" or "if" or "maybe" or ";")
                unsafeScope = true;
            if (t.Kind != "variable" || t.Text == "_") continue;
            var group = head ? scopes.Peek().GetValueOrDefault(t.Text)
                : scopes.Select(scope => scope.GetValueOrDefault(t.Text)).FirstOrDefault(x => x != null);
            if (group == null) scopes.Peek()[t.Text] = group = [];
            group.Add(t);
            if (t.Start == selected.Start) target = group;
        }
        if (rename && (unsafeScope || scopes.Count != 1 || target == null))
            throw new ArgumentException("Cannot safely resolve all variable bindings in this clause.");

        return target ?? [];
    }
}
