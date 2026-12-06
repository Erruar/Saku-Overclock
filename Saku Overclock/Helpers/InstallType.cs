using Microsoft.Win32;

namespace Saku_Overclock.Helpers;

/// <summary>
///     How the app was installed, used to pick the matching update installer
/// </summary>
public enum InstallType
{
    /// <summary>Unpackaged setup.exe (WiX Burn bundle)</summary>
    Installer,

    /// <summary>Standalone OEM .msi</summary>
    OemMsi,

    /// <summary>Packaged MSIX</summary>
    Msix,

    /// <summary>Not detected (dev run, portable, old install without flag)</summary>
    Unknown
}

public static class InstallTypeHelper
{
    private const string RegistryKeyPath = @"Software\SakuLabs\SakuOverclock";
    private const string RegistryValueName = "InstallType";

    /// <summary>
    ///     Detects install type: MSIX runtime flag, then the flag written
    ///     by the installer (see Setup/SakuMsi/SakuMsi.wxs)
    /// </summary>
    public static InstallType GetInstallType()
    {
        if (RuntimeHelper.IsMsix) return InstallType.Msix;

        var value = Registry.LocalMachine.OpenSubKey(RegistryKeyPath)?.GetValue(RegistryValueName) as string;
        return value switch
        {
            nameof(InstallType.Installer) => InstallType.Installer,
            nameof(InstallType.OemMsi) => InstallType.OemMsi,
            _ => InstallType.Unknown
        };
    }
}
