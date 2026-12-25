namespace CovertiArch.Core.Services;

public static class TargetSizeOptimizer
{
    /// <summary>
    /// Given that <paramref name="minQualityBytes"/> (encoded at <paramref name="minQuality"/>) already fits
    /// within <paramref name="maxBytes"/>, binary-searches for the highest quality in [minQuality, 100] that fits.
    /// </summary>
    public static (byte[] Bytes, int Quality) FindHighestFittingQuality(
        byte[] minQualityBytes,
        int minQuality,
        long maxBytes,
        Func<int, byte[]> encode)
    {
        int low = minQuality;
        int high = 100;
        int bestQuality = minQuality;
        byte[] bestBytes = minQualityBytes;

        while (low <= high)
        {
            int mid = low + (high - low) / 2;
            byte[] candidate = encode(mid);
            if (candidate.Length <= maxBytes)
            {
                bestQuality = mid;
                bestBytes = candidate;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return (bestBytes, bestQuality);
    }
}
