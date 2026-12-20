using System.Text;

namespace Erlang.Compiler;

/// <summary>Keep large AST arrays out of the generated type initializer and bound JIT frame size.</summary>
internal sealed class ModuleArrayBuilders
{
    private const int InlineCharacters = 32768;
    private int sequence;
    internal StringBuilder Methods { get; } = new();

    internal string Emit(string type, IEnumerable<string> expressions)
    {
        var items = expressions.ToArray();
        if (items.Sum(item => item.Length) <= InlineCharacters)
            return "new " + type + "[]{" + string.Join(',', items) + "}";

        string name = "BuildArray" + sequence++;
        var body = new StringBuilder();
        body.Append("\nprivate static ").Append(type).Append("[] ").Append(name)
            .Append("(){var values=new ").Append(type).Append('[').Append(items.Length).Append("];");
        for (int start = 0; start < items.Length;)
        {
            string fill = name + "_" + start;
            body.Append(fill).Append("(values);");
            Methods.Append("\nprivate static void ").Append(fill).Append('(').Append(type).Append("[] values){");
            int length = 0;
            do
            {
                string item = items[start];
                Methods.Append("values[").Append(start++).Append("]=").Append(item).Append(";\n");
                length += item.Length;
            } while (start < items.Length && length < InlineCharacters);
            Methods.Append('}');
        }
        Methods.Append(body).Append("return values;}");

        return name + "()";
    }
}
