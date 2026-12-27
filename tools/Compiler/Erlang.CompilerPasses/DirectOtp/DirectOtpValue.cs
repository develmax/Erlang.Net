internal sealed record DirectOtpValue(string Code, params DirectOtpValue[] Children)
{
    internal string Format(int indentation)
    {
        bool collection = Code == "[";
        if (Children.Length == 0)
            return collection ? "[]" : Code;
        string opening = collection ? Code : Code + "(";
        string closing = collection ? "]" : ")";
        string[] values = Children.Select(item => item.Format(indentation + 4)).ToArray();
        string terms = string.Join(", ", values);
        if (values.Length < 4 && terms.Length <= 105 && !terms.Contains('\n'))
            return opening + terms + closing;

        string indent = new(' ', indentation);
        string next = "\n" + indent + "    ";

        return opening + next + string.Join("," + next, values) + "\n" + indent + closing;
    }
}
