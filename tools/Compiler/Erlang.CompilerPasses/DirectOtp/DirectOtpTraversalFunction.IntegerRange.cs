using N = DirectOtpNames;
using S = DirectOtpServiceNames;
using T = DirectOtpTraversalNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalFunction
{
    // OTP 29 is_integer/3 is inclusive at both ends. This lowering is only
    // valid in a guard, where badarg from a noninteger bound means failure.
    private string IntegerRange(object[] value, object lower, object upper)
    {
        if (!ConstantBound(lower, out long minimum))
            throw Unsupported(lower);
        calls.Add(DirectOtpDataNames.IntegerRange);
        string number = Fresh();
        string check = "(" + Operand(value) + " is Integer " + number + " && "
            + number + ".Value >= " + Number(minimum) + "L && ";
        if (ConstantBound(upper, out long maximum))
            return check + number + ".Value <= " + Number(maximum) + "L)";

        if (graph.Module == DirectOtpCallTypeNames.Module)
            throw Unsupported(upper);

        // Radix-dependent alphabet endpoints use a variable plus a fixed
        // offset. Keep the variable in its full Erlang integer range.
        if (upper is not object[] expression || expression is not [T.Operator, _, S.Add, object[] origin, var delta]
            || origin is not [N.Variable, _, _] || !ConstantBound(delta, out long offset))
            throw Unsupported(upper);
        calls.Add(DirectOtpLibraryNames.AddCall);
        string radix = Fresh();

        return check + Operand(origin) + " is Integer " + radix + " && "
            + number + ".Value <= " + radix + ".Value + (" + Number(offset) + "L))";
    }

    private static bool ConstantPower(object[] fields, out long value)
    {
        value = 0;
        if (fields is not [T.Operator, _, DirectOtpLibraryNames.LeftShift, object[] initial, object[] width]
            || initial is not [N.Integer, _, 1L] || width is not [N.Integer, _, long bits]
            || bits < 0 || bits >= sizeof(long) * 8 - 1)
            return false;
        value = 1L << (int)bits;

        return true;
    }

    private bool ConstantBound(object node, out long value)
    {
        value = 0;
        if (node is not object[] fields)
            return false;
        if (fields is [N.Integer or T.Character, _, long literal])
        {
            value = literal;

            return true;
        }
        if (graph.Module == DirectOtpCallTypeNames.Module && ConstantPower(fields, out value))
            return true;
        if (fields is not [T.Operator, _, S.Add or S.Subtract, var a, var b]
            || !ConstantBound(a, out long left) || !ConstantBound(b, out long right))
            return false;
        try
        {
            value = fields[2] is S.Add ? checked(left + right) : checked(left - right);

            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}
