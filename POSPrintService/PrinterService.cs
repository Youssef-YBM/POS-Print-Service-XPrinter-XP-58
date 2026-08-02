using ESCPOS_NET;
using ESCPOS_NET.Emitters;
using ESCPOS_NET.Utilities;
using System.Diagnostics;
using System.IO.Ports;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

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

    public object GetConfig()
    {
        var cfg = GetActiveConfig();
        return new
        {
            mode = cfg.Mode,
            portName = cfg.PortName,
            host = cfg.Host,
            port = cfg.Port,
            baudRate = cfg.BaudRate,
            simulateOutputDir = cfg.SimulateOutputDir,
            autoOpenBrowser = cfg.AutoOpenBrowser
        };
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

    public async Task PrintViaWindowsDriverAsync(PrintRequest req)
    {
        try
        {
            _logger.LogInformation($"🖨️ Impression via USB/Windows");

            // Construire les commandes ESC/POS
            var e = new EPSON();
            var chunks = new List<byte[]>();

            // 1. Initialisation
            chunks.Add(e.Initialize());
            
            // 2. Alignement centre pour l'en-tête
            chunks.Add(e.CenterAlign());
            chunks.Add(e.PrintLine(req.StoreName ?? "MON MAGASIN"));
            chunks.Add(e.PrintLine($"Reçu #: {req.ReceiptNo}"));
            chunks.Add(e.PrintLine($"Date: {DateTime.Now:dd/MM/yyyy HH:mm:ss}"));
            chunks.Add(e.PrintLine(new string('-', 32)));

            // 3. Alignement gauche pour les articles
            chunks.Add(e.LeftAlign());
            foreach (var item in req.Items)
            {
                var lineTotal = item.Qty * item.Price;
                chunks.Add(e.PrintLine($"{item.Name,-18} x{item.Qty,2}"));
                chunks.Add(e.PrintLine($"  {item.Price,8:F2} MAD  {lineTotal,8:F2} MAD"));
            }

            // 4. Séparateur
            chunks.Add(e.PrintLine(new string('-', 32)));

            // 5. Totaux
            chunks.Add(e.PrintLine($"TOTAL: {req.Total,22:F2} MAD"));

            if (req.Tax.HasValue && req.Tax.Value > 0)
                chunks.Add(e.PrintLine($"TVA: {req.Tax.Value,24:F2} MAD"));

            if (req.Discount.HasValue && req.Discount.Value > 0)
                chunks.Add(e.PrintLine($"Remise: -{req.Discount.Value,23:F2} MAD"));

            if (!string.IsNullOrEmpty(req.PaymentMethod))
                chunks.Add(e.PrintLine($"Paiement: {req.PaymentMethod,19}"));

            if (!string.IsNullOrEmpty(req.Note))
            {
                chunks.Add(e.PrintLine(""));
                chunks.Add(e.PrintLine($"Note: {req.Note}"));
            }

            // 6. Pied
            chunks.Add(e.PrintLine(""));
            chunks.Add(e.CenterAlign());
            chunks.Add(e.PrintLine("Merci pour votre visite !"));

            // 7. Coupe du papier
            chunks.Add(e.FeedLines(5));
            chunks.Add(e.FullCut());

            var data = ByteSplicer.Combine(chunks.ToArray());

            // ===== ENVOI VIA LE SPOOLER WINDOWS (imprimante USB nommée) =====
            _logger.LogInformation($"📤 Envoi de {data.Length} bytes");

            // Méthode 1: nom d'imprimante Windows configuré (ex: "XP-58")
            // ⚠️ NE PLUS écrire dans un fichier "USB001" : ça ne parle pas au spooler,
            // ça crée juste un fichier local et renvoie success sans rien imprimer.
            var cfgForName = GetActiveConfig();
            var windowsPrinterName = cfgForName.PortName ?? "XP-58";
            try
            {
                if (RawPrinterHelper.SendBytesToPrinter(windowsPrinterName, data))
                {
                    _logger.LogInformation($"✅ Données envoyées à l'imprimante '{windowsPrinterName}'");
                    return;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning($"⚠️ Spooler Windows ({windowsPrinterName}): {ex.Message}");
            }

            // Méthode 2: Tous les ports COM (imprimantes série, pas USB partagées)
            var comPorts = SerialPort.GetPortNames();
            foreach (var com in comPorts)
            {
                try
                {
                    _logger.LogInformation($"🔍 Test sur {com}...");
                    using var port = new SerialPort(com, 9600, Parity.None, 8, StopBits.One);
                    port.DtrEnable = true;
                    port.RtsEnable = true;
                    port.WriteTimeout = 2000;
                    port.ReadTimeout = 2000;
                    port.Open();
                    port.Write(data, 0, data.Length);
                    port.Close();
                    
                    _logger.LogInformation($"✅ Impression envoyée à {com}");
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning($"⚠️ {com}: {ex.Message}");
                }
            }

            // Méthode 3: Driver Windows
            try
            {
                _logger.LogInformation("🔍 Tentative via driver Windows...");
                var printerName = "XP-58 (copy 1)";
                var text = BuildTextReceipt(req);
                
                using var printDoc = new System.Drawing.Printing.PrintDocument();
                printDoc.PrinterSettings.PrinterName = printerName;
                printDoc.PrinterSettings.Copies = 1;
                
                printDoc.PrintPage += (sender, args) =>
                {
                    var font = new System.Drawing.Font("Courier New", 10);
                    var brush = new System.Drawing.SolidBrush(System.Drawing.Color.Black);
                    var rect = new System.Drawing.RectangleF(10, 10, args.MarginBounds.Width, args.MarginBounds.Height);
                    
                    args.Graphics.DrawString(text, font, brush, rect);
                };
                
                printDoc.Print();
                _logger.LogInformation($"✅ Impression via Windows réussie");
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning($"⚠️ Windows: {ex.Message}");
            }

            throw new Exception("Aucune méthode d'impression n'a fonctionné");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Échec de l'impression");
            throw;
        }
    }

    private string BuildTextReceipt(PrintRequest req)
    {
        var text = new StringBuilder();
        text.AppendLine($"\t\t{req.StoreName ?? "MON MAGASIN"}");
        text.AppendLine($"\t\tReçu #: {req.ReceiptNo}");
        text.AppendLine($"\t\tCaissier: {req.Cashier}");
        text.AppendLine($"\t\tDate: {DateTime.Now:dd/MM/yyyy HH:mm:ss}");
        text.AppendLine(new string('-', 32));
        text.AppendLine($"{"Article",-18} {"Qté",4} {"Prix",8}");
        text.AppendLine(new string('-', 32));

        foreach (var item in req.Items)
        {
            var lineTotal = item.Qty * item.Price;
            text.AppendLine($"{item.Name,-18} {item.Qty,4} {item.Price,8:F2}");
            text.AppendLine($"{"",18}  Total: {lineTotal,8:F2} MAD");
        }

        text.AppendLine(new string('-', 32));
        text.AppendLine($"{"TOTAL",-18} {req.Total,14:F2} MAD");

        if (req.Tax.HasValue && req.Tax.Value > 0)
            text.AppendLine($"{"TVA",-18} {req.Tax.Value,14:F2} MAD");

        if (req.Discount.HasValue && req.Discount.Value > 0)
            text.AppendLine($"{"Remise",-18} -{req.Discount.Value,13:F2} MAD");

        if (!string.IsNullOrEmpty(req.PaymentMethod))
            text.AppendLine($"{"Paiement",-18} {req.PaymentMethod,14}");

        if (!string.IsNullOrEmpty(req.Note))
        {
            text.AppendLine("");
            text.AppendLine($"Note: {req.Note}");
        }

        text.AppendLine("");
        text.AppendLine("\t\tMerci pour votre visite !");
        text.AppendLine("");
        text.AppendLine("");
        text.AppendLine("");
        text.AppendLine("");

        return text.ToString();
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
        try
        {
            _logger.LogInformation($"📤 Envoi des données à l'imprimante...");
            
            if (cfg.Mode == "usb" && !string.IsNullOrEmpty(cfg.PortName))
            {
                // cfg.PortName doit être le NOM Windows de l'imprimante (ex: "XP-58"),
                // pas un nom de port comme "USB001". On passe par le spooler, pas par
                // File.WriteAllBytesAsync qui ne fait que créer un fichier local.
                try
                {
                    if (RawPrinterHelper.SendBytesToPrinter(cfg.PortName, data))
                    {
                        _logger.LogInformation($"✅ Impression envoyée à '{cfg.PortName}' via le spooler Windows");
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning($"⚠️ Spooler Windows ({cfg.PortName}): {ex.Message}");
                }

                try
                {
                    var comPorts = SerialPort.GetPortNames();
                    foreach (var com in comPorts)
                    {
                        try
                        {
                            _logger.LogInformation($"🔍 Test du port: {com}");
                            using var testPort = new SerialPort(com, cfg.BaudRate ?? 9600, Parity.None, 8, StopBits.One);
                            testPort.ReadTimeout = 500;
                            testPort.WriteTimeout = 500;
                            testPort.Open();
                            testPort.Write(data, 0, data.Length);
                            testPort.Close();
                            
                            _logger.LogInformation($"✅ Impression envoyée à {com}");
                            return;
                        }
                        catch
                        {
                            // Ignorer
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning($"⚠️ Scan des ports COM échoué: {ex.Message}");
                }
            }
            
            if (cfg.Mode == "serial" && !string.IsNullOrEmpty(cfg.PortName))
            {
                using var serialPort = new SerialPort(cfg.PortName, cfg.BaudRate ?? 9600, Parity.None, 8, StopBits.One);
                serialPort.DtrEnable = true;
                serialPort.RtsEnable = true;
                serialPort.ReadTimeout = 1000;
                serialPort.WriteTimeout = 1000;
                
                serialPort.Open();
                serialPort.Write(data, 0, data.Length);
                serialPort.Close();
                
                _logger.LogInformation("✅ Impression série envoyée à {PortName}", cfg.PortName);
                return;
            }
            
            if (cfg.Mode == "network" && !string.IsNullOrEmpty(cfg.Host) && cfg.Port.HasValue)
            {
                using var client = new TcpClient();
                await client.ConnectAsync(cfg.Host, cfg.Port.Value);
                using var stream = client.GetStream();
                await stream.WriteAsync(data, 0, data.Length);
                await stream.FlushAsync();
                _logger.LogInformation("✅ Impression réseau envoyée à {Host}:{Port}", cfg.Host, cfg.Port);
                return;
            }
            
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var fallbackName = cfg.PortName ?? "XP-58";
                _logger.LogWarning($"⚠️ Mode non reconnu, tentative via le spooler sur '{fallbackName}'");
                RawPrinterHelper.SendBytesToPrinter(fallbackName, data);
            }
            else
            {
                var defaultPort = cfg.PortName ?? "/dev/usb/lp0";
                _logger.LogWarning($"⚠️ Mode non reconnu, tentative sur {defaultPort}");
                await File.WriteAllBytesAsync(defaultPort, data);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Erreur lors de l'envoi à l'imprimante");
            throw;
        }
    }

    public List<string> GetAvailablePorts()
    {
        var ports = new List<string>();

        try
        {
            ports.AddRange(SerialPort.GetPortNames());
        }
        catch { }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            ports.Add("USB001");
            ports.Add("USB002");
            ports.Add("USB003");
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            try
            {
                var usbDevices = Directory.GetFiles("/dev/", "ttyUSB*");
                ports.AddRange(usbDevices);
                ports.Add("/dev/usb/lp0");
                ports.Add("/dev/usb/lp1");
            }
            catch { }
        }

        return ports.Distinct().OrderBy(p => p).ToList();
    }

    public async Task<bool> TestPrinterConnectionAsync(string portName, int baudRate = 9600)
    {
        try
        {
            using var serialPort = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One);
            serialPort.ReadTimeout = 1000;
            serialPort.WriteTimeout = 1000;
            serialPort.Open();

            var e = new EPSON();
            var initData = e.Initialize();
            serialPort.Write(initData, 0, initData.Length);

            await Task.Delay(200);
            serialPort.Close();
            _logger.LogInformation("✅ Test réussi sur {PortName}", portName);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Test échoué sur {PortName}", portName);
            return false;
        }
    }

    private static byte[] BuildEscPosReceipt(PrintRequest req)
    {
        var e = new EPSON();
        var chunks = new List<byte[]>();

        chunks.Add(e.Initialize());
        chunks.Add(e.CenterAlign());
        chunks.Add(e.PrintLine(req.StoreName ?? "MON MAGASIN"));
        chunks.Add(e.PrintLine($"Reçu #: {req.ReceiptNo}"));
        chunks.Add(e.PrintLine($"Caissier: {req.Cashier}"));
        chunks.Add(e.PrintLine($"Date: {DateTime.Now:dd/MM/yyyy HH:mm:ss}"));
        chunks.Add(e.PrintLine("--------------------------------"));

        foreach (var item in req.Items)
        {
            var lineTotal = item.Qty * item.Price;
            chunks.Add(e.PrintLine($"{item.Name,-20} x{item.Qty,2}"));
            chunks.Add(e.PrintLine($"  {item.Price:F2} MAD  {lineTotal:F2} MAD"));
        }

        chunks.Add(e.PrintLine("--------------------------------"));
        chunks.Add(e.PrintLine($"TOTAL: {req.Total:F2} MAD"));

        if (req.Tax.HasValue && req.Tax.Value > 0)
            chunks.Add(e.PrintLine($"TVA: {req.Tax.Value:F2} MAD"));

        if (req.Discount.HasValue && req.Discount.Value > 0)
            chunks.Add(e.PrintLine($"Remise: -{req.Discount.Value:F2} MAD"));

        if (!string.IsNullOrEmpty(req.PaymentMethod))
            chunks.Add(e.PrintLine($"Paiement: {req.PaymentMethod}"));

        if (!string.IsNullOrEmpty(req.Note))
        {
            chunks.Add(e.PrintLine(""));
            chunks.Add(e.PrintLine($"Note: {req.Note}"));
        }

        chunks.Add(e.PrintLine(""));
        chunks.Add(e.CenterAlign());
        chunks.Add(e.PrintLine("Merci pour votre visite !"));
        chunks.Add(e.FeedLines(3));
        chunks.Add(e.FullCut());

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