using System.Globalization;
using System.Text;

namespace Erlang;

// erts_stack_dump prints code and stack addresses. Use the corresponding
// guest offsets in bytes. No native or CLR pointer is a guest code address.
internal sealed class ProcessStackDump(ProcessRuntime runtime)
{
    private const string Address = "x16";
    private const string Hex = "0x";
    private const string Program = "Program counter: ";
    private const string Return = " Return addr ";
    private const string Handler = "Catch ";
    private const string Open = " (";
    private const string Plus = " + ";
    private const string Normal = "<terminate process normally>";
    private const string Unknown = "unknown function";
    private const string Register = "y(";
    private const int SlotWidth = 9;

    private readonly StringBuilder text = new();
    private long words;
    private int y;

    internal void Function(
        string module,
        string function,
        int arity,
        int offset = 0,
        int displacement = 0,
        bool handler = false
    )
    {
        if (handler)
        {
            StartSlot();
            text.Append(Handler);
        }
        else
            StartAddress();
        Pointer(offset);
        text.Append(Open);
        Print(Term.A(module));
        text.Append(':');
        Print(Term.A(function));
        text.Append('/').Append(arity.ToString(CultureInfo.InvariantCulture))
            .Append(Plus).Append(displacement.ToString(CultureInfo.InvariantCulture))
            .Append(')').Append('\n');
    }

    internal void Slot(Term term)
    {
        StartSlot();
        Print(term);
        text.Append('\n');
    }

    internal Term Finish()
    {
        if (text.Length == 0) Internal(Unknown);
        Internal(Normal);

        return BitString.FromOwnedBytes(Encoding.UTF8.GetBytes(text.ToString()));
    }

    private void Internal(string name)
    {
        StartAddress();
        Pointer(0);
        text.Append(Open).Append(name).Append(')').Append('\n');
    }

    private void StartAddress()
    {
        if (text.Length == 0)
        {
            text.Append(Program);

            return;
        }
        text.Append('\n');
        Pointer(checked(words++ * sizeof(ulong)));
        text.Append(Return);
        y = 0;
    }

    private void Pointer(long offset)
        => text.Append(Hex).Append(offset.ToString(Address, CultureInfo.InvariantCulture));

    private void StartSlot()
    {
        words++;
        string name = Register + (y++).ToString(CultureInfo.InvariantCulture) + ')';
        text.Append(name.PadRight(SlotWidth));
    }

    private void Print(Term value)
    {
        byte[] bytes = new TermDisplayWriter(runtime).WritePrintf791(value, long.MaxValue, CancellationToken.None);
        text.Append(Encoding.UTF8.GetString(bytes));
    }
}
