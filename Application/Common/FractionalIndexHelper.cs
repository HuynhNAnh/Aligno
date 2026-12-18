namespace Aligno.Application.Common;

public static class FractionalIndexHelper
{
    public const decimal Step = 1000.000000m;
    public const decimal MinGap = 0.000100m;

    public static (decimal NewOrder, bool NeedsRebalance) ComputePosition(decimal? prevOrder, decimal? nextOrder)
    {
        if (prevOrder is null && nextOrder is null)
            return (Step, false);

        if (prevOrder is null)
        {
            var val = Math.Round(nextOrder!.Value / 2m, 6);
            return (val, val < MinGap);
        }

        if (nextOrder is null)
            return (prevOrder.Value + Step, false);

        var gap = nextOrder.Value - prevOrder.Value;
        var mid = Math.Round((prevOrder.Value + nextOrder.Value) / 2m, 6);
        return (mid, gap < MinGap);
    }

    public static string ToBase64RowVersion(byte[]? rowVersion) =>
        rowVersion is { Length: > 0 } ? Convert.ToBase64String(rowVersion) : string.Empty;

    public static byte[]? FromBase64RowVersion(string? rowVersion)
    {
        if (string.IsNullOrWhiteSpace(rowVersion)) return null;
        try
        {
            return Convert.FromBase64String(rowVersion);
        }
        catch
        {
            return null;
        }
    }
}
