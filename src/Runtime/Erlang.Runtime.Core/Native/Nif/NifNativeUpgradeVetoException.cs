using System.Globalization;

namespace Erlang;

internal sealed class NifNativeUpgradeVetoException(int returnCode)
    : InvalidOperationException(NifNativeUpgradeNames.Veto)
{
    internal int ReturnCode544 { get; } = returnCode;
    internal string Category544 => NifNativeDefaultLoaderNames.Upgrade;
    internal string Reason544 => NifNativeUpgradeNames.VetoPrefix
        + ReturnCode544.ToString(CultureInfo.InvariantCulture) + NifNativeUpgradeNames.VetoSuffix;
}
