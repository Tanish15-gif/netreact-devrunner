namespace NetReact.DevRunner.Infrastructure;

public static class ThresholdChecker
{
    public const double CpuThresholdPercent = 90.0;
    public const long MemoryThresholdBytes = 1024 * 1024 * 1024; // 1GB

    public static bool IsHighCpu(double cpuPercent, double? configuredThreshold = null) =>
        cpuPercent > (configuredThreshold ?? CpuThresholdPercent);
    public static bool IsHighMemory(long memoryBytes, long? configuredThreshold = null) =>
        memoryBytes > (configuredThreshold ?? MemoryThresholdBytes);
}
