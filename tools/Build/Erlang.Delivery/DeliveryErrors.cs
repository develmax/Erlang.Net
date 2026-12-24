internal static class DeliveryErrors
{
    internal const string Usage = "Expected test, pack11 vX.Y.Z, build vX.Y.Z [--separate-examples] verify vX.Y.Z folder [package-id], standalone vX.Y.Z rid or collect vX.Y.Z";
    internal const string Version = "Invalid three-part release tag";
    internal const string Package = "Invalid package or symbol inventory";
    internal const string Dependency = "Unknown or cyclic release dependency";
    internal const string Extension = "Incorrect VSIX metadata or missing content";
    internal const string MissingIcon = "Missing icon ";
    internal const string UnexpectedIcon = "Unexpected icon ";
    internal const string Stamp = "Missing development version in ";
    internal const string Process = "Delivery command failed";
    internal const string Consumer = "Unexpected result from Orders";
    internal const string Dirty = "Use a clean checkout. Existing output at ";
    internal const string Test = "Release validation regression";
    internal const string Integrity = "File inventory or checksum mismatch";
}
