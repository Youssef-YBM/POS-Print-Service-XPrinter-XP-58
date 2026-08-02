using System.Runtime.InteropServices;

namespace POSPrintService;

// Envoie des octets bruts (ESC/POS) directement au spooler d'impression Windows.
// C'est la SEULE façon fiable d'atteindre une imprimante USB/partagée nommée
// (ex: "XP-58"). Écrire dans un fichier nommé "USB001" via File.WriteAllBytes
// ne parle PAS au spooler : ça crée juste un fichier local.
public static class RawPrinterHelper
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public class DOCINFOA
    {
        [MarshalAs(UnmanagedType.LPStr)] public string pDocName = "Reçu POS";
        [MarshalAs(UnmanagedType.LPStr)] public string? pOutputFile;
        [MarshalAs(UnmanagedType.LPStr)] public string pDataType = "RAW";
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterA", SetLastError = true, CharSet = CharSet.Ansi)]
    static extern bool OpenPrinter(string szPrinter, out IntPtr hPrinter, IntPtr pd);

    [DllImport("winspool.drv", EntryPoint = "ClosePrinter", SetLastError = true)]
    static extern bool ClosePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", EntryPoint = "StartDocPrinterA", SetLastError = true, CharSet = CharSet.Ansi)]
    static extern bool StartDocPrinter(IntPtr hPrinter, int level, [In] DOCINFOA di);

    [DllImport("winspool.drv", EntryPoint = "EndDocPrinter", SetLastError = true)]
    static extern bool EndDocPrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", EntryPoint = "StartPagePrinter", SetLastError = true)]
    static extern bool StartPagePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", EntryPoint = "EndPagePrinter", SetLastError = true)]
    static extern bool EndPagePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", EntryPoint = "WritePrinter", SetLastError = true)]
    static extern bool WritePrinter(IntPtr hPrinter, IntPtr pBytes, int dwCount, out int dwWritten);

    /// <summary>
    /// Envoie des octets bruts à une imprimante Windows par son NOM (celui affiché
    /// dans "Imprimantes et scanners", ex: "XP-58"), pas par un nom de port comme "USB001".
    /// </summary>
    public static bool SendBytesToPrinter(string printerName, byte[] bytes)
    {
        if (string.IsNullOrWhiteSpace(printerName))
            throw new ArgumentException("Le nom de l'imprimante Windows est vide. " +
                "Va dans 'Imprimantes et scanners' et copie le nom exact (ex: 'XP-58').");

        if (!OpenPrinter(printerName, out IntPtr hPrinter, IntPtr.Zero))
            throw new Exception($"OpenPrinter a échoué pour '{printerName}' (code Win32: {Marshal.GetLastWin32Error()}). " +
                "Vérifie que le nom correspond EXACTEMENT à celui dans Windows.");

        IntPtr pUnmanagedBytes = IntPtr.Zero;
        try
        {
            var di = new DOCINFOA { pDocName = "Reçu POS", pDataType = "RAW" };

            if (!StartDocPrinter(hPrinter, 1, di))
                throw new Exception($"StartDocPrinter a échoué (code Win32: {Marshal.GetLastWin32Error()})");

            if (!StartPagePrinter(hPrinter))
                throw new Exception($"StartPagePrinter a échoué (code Win32: {Marshal.GetLastWin32Error()})");

            pUnmanagedBytes = Marshal.AllocCoTaskMem(bytes.Length);
            Marshal.Copy(bytes, 0, pUnmanagedBytes, bytes.Length);

            bool success = WritePrinter(hPrinter, pUnmanagedBytes, bytes.Length, out int written);
            if (!success || written != bytes.Length)
                throw new Exception($"WritePrinter incomplet ({written}/{bytes.Length} octets écrits, " +
                    $"code Win32: {Marshal.GetLastWin32Error()})");

            EndPagePrinter(hPrinter);
            EndDocPrinter(hPrinter);
            return true;
        }
        finally
        {
            if (pUnmanagedBytes != IntPtr.Zero) Marshal.FreeCoTaskMem(pUnmanagedBytes);
            ClosePrinter(hPrinter);
        }
    }
}