using System.Runtime.InteropServices;
using Windows.Storage;

namespace Halo.App.Platform;

/// <summary>What is different about running from a Microsoft Store (MSIX) package.</summary>
internal static partial class StorePackage
{
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

    /// <summary>False when a Store build is started straight from its build folder.</summary>
    public static bool IsPackaged { get; } = FullName() is not null;

    /// <summary>
    /// Where a folder in %APPDATA% really is, for other programs such as File Explorer. Windows keeps a
    /// packaged app's new folders there in a private place; a folder that already existed (from the
    /// edition on GitHub) stays where it is and is shared.
    /// </summary>
    public static string RealPath(string roamingPath)
    {
        if (!IsPackaged) return roamingPath;
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var real = Path.Combine(ApplicationData.Current.LocalCacheFolder.Path, "Roaming", Path.GetRelativePath(roaming, roamingPath));
        return Directory.Exists(real) ? real : roamingPath;
    }

    public static bool HasPrivateFiles(string roamingPath) => RealPath(roamingPath) != roamingPath;

    private static string? FullName()
    {
        var length = 0;
        if (GetCurrentPackageFullName(ref length, null) == APPMODEL_ERROR_NO_PACKAGE) return null;
        var name = new char[length];
        return GetCurrentPackageFullName(ref length, name) == 0 ? new string(name, 0, length - 1) : null;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetCurrentPackageFullName(ref int length, [Out] char[]? fullName);
}
