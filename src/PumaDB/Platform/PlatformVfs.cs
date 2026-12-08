namespace PumaDB.Platform;

/// <summary>The host's disk VFS. Explicit adapters and memory databases remain available.</summary>
public static class PlatformVfs
{
    public static IVfs Default { get; } = OperatingSystem.IsWindows() ? new WindowsVfs()
        : OperatingSystem.IsMacOS() ? new MacOsVfs()
        : OperatingSystem.IsLinux() ? new LinuxVfs()
        : throw new PlatformNotSupportedException("Disk storage supports macOS, Windows and Linux.");
}
