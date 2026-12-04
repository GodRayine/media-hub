namespace MediaHub.Infrastructure;

// Persisted identities and containment follow the target filesystem, not UI sorting.
public static class FileSystemPaths {
    public static StringComparer Comparer => OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
    public static StringComparison Comparison => OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
}
