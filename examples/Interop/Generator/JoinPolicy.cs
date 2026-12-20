internal static class JoinPolicy
{
    public static string Source(bool? forced)
    {
        const string signature = "internal static bool __UseIndex(long outer, long inner, int keys)";
        if (forced.HasValue)
            return signature + (forced.Value ? " => true;" : " => false;");

        // Costs in units of a scanned pair. See measure-plans.py for the calibration procedure.
        return signature + """
            {
                long build = keys == 1 ? 6 : 9;
                long probe = keys == 1 ? 3 : 7;
                return outer > 0 && inner > 0 && outer * inner >= build * inner + probe * outer;
            }
            """;
    }
}
