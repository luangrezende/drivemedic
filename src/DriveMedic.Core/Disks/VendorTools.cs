namespace DriveMedic.Core.Disks;

/// <summary>Official vendor app, the only safe way to update SSD/HDD firmware.</summary>
/// <param name="WingetId">winget package (null: website only).</param>
/// <param name="WingetSource">"winget" or "msstore".</param>
/// <param name="StartMenuName">Part of the Start menu shortcut name, used to open it once installed.</param>
public sealed record VendorTool(string Vendor, string Name, string? WingetId, string WingetSource, string Url, string StartMenuName);

public static class VendorTools
{
    private static readonly VendorTool Kingston = new("Kingston", "Kingston SSD Manager", "Kingston.SSDManager", "winget",
        "https://www.kingston.com/br/support/technical/ssdmanager", "Kingston SSD Manager");

    private static readonly VendorTool Samsung = new("Samsung", "Samsung Magician", "XPDDT99J9GKB5C", "msstore",
        "https://semiconductor.samsung.com/consumer-storage/magician/", "Samsung Magician");

    private static readonly VendorTool Crucial = new("Crucial", "Crucial Storage Executive", "Crucial.StorageExecutive", "winget",
        "https://www.crucial.com/support/storage-executive", "Storage Executive");

    private static readonly VendorTool WesternDigital = new("WD / SanDisk", "WD Dashboard", null, "winget",
        "https://support-en.wd.com/app/products/product-detailweb/p/126", "Dashboard");

    private static readonly VendorTool Solidigm = new("Solidigm / Intel", "Solidigm Storage Tool", "Solidigm.StorageTool", "winget",
        "https://www.solidigm.com/support-page/drivers-downloads/ka-00085.html", "Solidigm");

    private static readonly VendorTool Seagate = new("Seagate", "SeaTools", "Seagate.SeaTools", "winget",
        "https://www.seagate.com/support/downloads/seatools/", "SeaTools");

    private static readonly VendorTool Adata = new("ADATA / XPG", "ADATA SSD ToolBox", "ADATA.SSDToolbox", "winget",
        "https://www.adata.com/br/ss/software-5/", "SSD ToolBox");

    private static readonly VendorTool Kioxia = new("Kioxia / Toshiba", "KIOXIA SSD Utility", null, "winget",
        "https://personal.kioxia.com/en-jp/support/download/ssd-utility.html", "SSD Utility");

    /// <summary>Vendor by the model name the disk reports. Null when there is no known app.</summary>
    public static VendorTool? For(string model)
    {
        var m = model.Trim().ToUpperInvariant();
        if (m.Length == 0)
        {
            return null;
        }
        if (m.StartsWith("KINGSTON", StringComparison.Ordinal) || StartsWithAny(m, "SNV", "SA400", "SKC", "SFYR", "SNVS", "SA2000", "SEDC"))
        {
            return Kingston;
        }
        if (m.Contains("SAMSUNG", StringComparison.Ordinal) || m.StartsWith("MZ", StringComparison.Ordinal))
        {
            return Samsung;
        }
        if (m.Contains("CRUCIAL", StringComparison.Ordinal) || m.StartsWith("CT", StringComparison.Ordinal) && m.Length > 4 && char.IsDigit(m[2])
            || m.StartsWith("MICRON", StringComparison.Ordinal) || m.StartsWith("MTFD", StringComparison.Ordinal))
        {
            return Crucial;
        }
        if (StartsWithAny(m, "WDC", "WD ", "WD_", "WDS", "WD BLACK", "WD BLUE", "WD GREEN", "WD RED") || m.Contains("SANDISK", StringComparison.Ordinal))
        {
            return WesternDigital;
        }
        if (m.Contains("SOLIDIGM", StringComparison.Ordinal) || m.StartsWith("INTEL", StringComparison.Ordinal) || m.StartsWith("SSDPE", StringComparison.Ordinal))
        {
            return Solidigm;
        }
        if (m.Contains("SEAGATE", StringComparison.Ordinal) || m.StartsWith("ST", StringComparison.Ordinal) && m.Length > 3 && char.IsDigit(m[2]))
        {
            return Seagate;
        }
        if (StartsWithAny(m, "ADATA", "XPG", "SX8", "SX6", "LEGEND"))
        {
            return Adata;
        }
        if (StartsWithAny(m, "KIOXIA", "TOSHIBA", "KBG", "KXG", "EXCERIA"))
        {
            return Kioxia;
        }
        return null;
    }

    private static bool StartsWithAny(string s, params string[] prefixes) =>
        prefixes.Any(p => s.StartsWith(p, StringComparison.Ordinal));
}
