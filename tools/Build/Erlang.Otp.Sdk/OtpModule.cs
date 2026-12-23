internal sealed record OtpModule(
    string App,
    string[] Imports,
    string[]? Managed,
    string? ClrType = null
);
