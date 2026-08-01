using ESCPOS_NET;
using ESCPOS_NET.Emitters;
using ESCPOS_NET.Utilities;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace POSPrintService;

public class PrinterService
{
    private readonly ILogger<PrinterService> _logger;
    private readonly IConfiguration _config;
    private PrinterConfig? _runtimeConfig;

    private string _lastStatus = "idle";
    private DateTime _lastPrintTime = DateTime.MinValue;
    private int _totalPrinted = 0;

    private static readonly string ConfigFilePath =
        Path.Combine(AppContext.BaseDirectory, "printer-config.json");

    public PrinterService(ILogger<PrinterService> logger, IConfiguration config)
    {
        _logger = logger;
        _config = config;
        LoadSavedConfig();
    }

    private void LoadSavedConfig()
    {
        if (!File.Exists(ConfigFilePath)) return;
        try
        {
            var json = File.ReadAllText(ConfigFilePath);
            _runtimeConfig = JsonSerializer.Deserialize<PrinterConfig>(json);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not load printer-config.json");
        }
    }

    public async Task ApplyConfigAsync(PrinterConfig cfg)
    {
        _runtimeConfig = cfg;
        var json = JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(ConfigFilePath, json);
    }

    public object GetStatus()
    {
        var cfg = GetActiveConfig();
        return new
        {
            status = _lastStatus,
            mode = cfg.Mode,
            lastPrintTime = _lastPrintTime == DateTime.MinValue ? null : _lastPrintTime.ToString("o"),
            totalPrinted = _totalPrinted,
            config = new { cfg.Mode, cfg.PortName, cfg.Host, cfg.Port }
        };
    }

    public async Task PrintReceiptAsync(PrintRequest req)
    {
        _lastStatus = "printing";
        try
        {
            var cfg = GetActiveConfig();

            if (cfg.Mode == "simulate")
            {
                await SimulatePrintAsync(req, cfg);
            }
            else
            {
                var bytes = BuildEscPosReceipt(req);
                await SendToPrinterAsync(bytes, cfg);
            }

            _lastStatus = "idle";
            _lastPrintTime = DateTime.Now;
            _totalPrinted++;
            _logger.LogInformation("✅ Printed receipt #{No} via {Mode}", req.ReceiptNo, cfg.Mode);
        }
        catch (Exception ex)
        {
            _lastStatus = "error";
            _logger.LogError(ex, "❌ Print failed #{No}", req.ReceiptNo);
            throw;
        }
    }

    public async Task PrintTestPageAsync()
    {
        await PrintReceiptAsync(new PrintRequest(
            ReceiptNo: "TEST-001",
            Cashier: "Demo User",
            StoreName: "POSPrint Demo Store",
            Total: 99.99m,
            Tax: 5.00m,
            Discount: null,
            PaymentMethod: "Test",
            Note: "Page de test — impression valide !",
            Items: new List<OrderItem>
            {
                new("Produit A", 2, 30.00m),
                new("Produit B", 1, 39.99m),
            }
        ));
    }

    private async Task SimulatePrintAsync(PrintRequest req, ActiveConfig cfg)
    {
        var outputDir = cfg.SimulateOutputDir ?? "./receipts";
        Directory.CreateDirectory(outputDir);

        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var baseName = $"receipt_{req.ReceiptNo}_{timestamp}";

        var jsonPath = Path.Combine(outputDir, $"{baseName}.json");
        var jsonContent = JsonSerializer.Serialize(req, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(jsonPath, jsonContent);

        var htmlPath = Path.Combine(outputDir, $"{baseName}.html");
        var html = BuildHtmlReceipt(req);
        await File.WriteAllTextAsync(htmlPath, html, Encoding.UTF8);

        _logger.LogInformation("🖨️ [SIMULATE] Receipt saved: {Path}", Path.GetFullPath(htmlPath));

        if (cfg.AutoOpenBrowser)
        {
            OpenInBrowser(Path.GetFullPath(htmlPath));
        }
    }

    private static string BuildHtmlReceipt(PrintRequest req)
    {
        var now = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss");
        var rows = new StringBuilder();
        foreach (var item in req.Items)
        {
            var lineTotal = item.Qty * item.Price;
            rows.Append($@"
              <tr>
                <td>{System.Net.WebUtility.HtmlEncode(item.Name)}</td>
                <td style='text-align:center'>{item.Qty}</td>
                <td style='text-align:right'>{item.Price:F2} MAD</td>
                <td style='text-align:right'>{lineTotal:F2} MAD</td>
              </tr>");
        }

        return $@"<!DOCTYPE html>
<html lang='fr'>
<head>
  <meta charset='UTF-8' />
  <title>Reçu #{req.ReceiptNo}</title>
  <style>
    body {{ font-family: sans-serif; background: #0f172a; color: #f8fafc; display: flex; justify-content: center; padding: 40px; }}
    .card {{ background: #fff; color: #0f172a; padding: 24px; border-radius: 12px; width: 340px; box-shadow: 0 10px 30px rgba(0,0,0,0.5); }}
    .header {{ text-align: center; border-bottom: 2px dashed #e2e8f0; padding-bottom: 12px; margin-bottom: 12px; }}
    table {{ width: 100%; border-collapse: collapse; font-size: 13px; font-family: monospace; }}
    th, td {{ padding: 6px 0; }}
    .totals {{ border-top: 2px dashed #e2e8f0; margin-top: 12px; padding-top: 12px; font-weight: bold; text-align: right; }}
    .footer {{ text-align: center; font-size: 11px; color: #64748b; margin-top: 16px; }}
  </style>
</head>
<body>
  <div class='card'>
    <div class='header'>
      <h2>{System.Net.WebUtility.HtmlEncode(req.StoreName ?? "MON MAGASIN")}</h2>
      <small>Reçu #{req.ReceiptNo} - {now}</small>
    </div>
    <table>
      <thead>
        <tr style='border-bottom: 1px solid #cbd5e1; text-align: left;'>
          <th>Article</th>
          <th style='text-align:center'>Qté</th>
          <th style='text-align:right'>Prix</th>
          <th style='text-align:right'>Total</th>
        </tr>
      </thead>
      <tbody>{rows}</tbody>
    </table>
    <div class='totals'>
      TOTAL: {req.Total:F2} MAD
    </div>
    <div class='footer'>Merci pour votre visite ! (Simulation Service)</div>
  </div>
</body>
</html>";
    }

    private void OpenInBrowser(string filePath)
    {
        try
        {
            var url = $"file://{filePath.Replace('\\', '/')}";
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                Process.Start("xdg-open", url);
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                Process.Start("open", url);
        }
        catch { }
    }

    private async Task SendToPrinterAsync(byte[] data, ActiveConfig cfg)
    {
        var port = cfg.PortName ?? (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "USB001" : "/dev/usb/lp0");
        await File.WriteAllBytesAsync(port, data);
    }

    private static byte[] BuildEscPosReceipt(PrintRequest req)
    {
        var e = new EPSON();
        var chunks = new List<byte[]>();
        chunks.Add(e.Initialize());
        chunks.Add(e.CenterAlign());
        chunks.Add(e.PrintLine(req.StoreName ?? "MON MAGASIN"));
        chunks.Add(e.PrintLine($"Recu #: {req.ReceiptNo}"));
        chunks.Add(e.PrintLine($"Total : {req.Total:F2} MAD"));
        chunks.Add(e.FullCutAfterFeed(3));
        return ByteSplicer.Combine(chunks.ToArray());
    }

    private ActiveConfig GetActiveConfig()
    {
        if (_runtimeConfig != null)
            return new ActiveConfig(_runtimeConfig.Mode, _runtimeConfig.PortName, _runtimeConfig.Host, _runtimeConfig.Port, _runtimeConfig.BaudRate, _runtimeConfig.SimulateOutputDir ?? "./receipts", _runtimeConfig.AutoOpenBrowser ?? true);

        var s = _config.GetSection("Printer");
        return new ActiveConfig(s["Mode"] ?? "simulate", s["PortName"], s["Host"], s.GetValue<int?>("Port"), s.GetValue<int?>("BaudRate"), s["SimulateOutputDir"] ?? "./receipts", s.GetValue<bool>("AutoOpenBrowser", true));
    }

    private record ActiveConfig(string Mode, string? PortName, string? Host, int? Port, int? BaudRate, string? SimulateOutputDir, bool AutoOpenBrowser);
}
