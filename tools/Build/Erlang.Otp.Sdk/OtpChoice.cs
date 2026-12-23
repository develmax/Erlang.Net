internal sealed record OtpChoice(
    string Backend,
    string Package,
    string[] Dependencies,
    string RequestedBy
);
