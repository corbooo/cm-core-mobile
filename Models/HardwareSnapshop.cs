namespace CMCore.Mobile.Models;

public record HardwareSnapshot(
    double CpuPercent,
    double? CpuTemp,
    double MemoryPercent,
    double MemoryUsedGiB,
    double MemoryTotalGiB,
    double StoragePercent,
    double StorageUsedGiB,
    double StorageTotalGiB,
    double? GpuPercent,
    double? GpuTemp);