using POSPrintService;
using System.IO.Ports;
using System.Runtime.InteropServices;
using Microsoft.Win32;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseWindowsService();
builder.Host.UseSystemd();

builder.Services.AddHostedService<PrintWorker>();
builder.Services.AddSingleton<PrinterService>();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

builder.WebHost.UseUrls("http://0.0.0.0:5000");

var app = builder.Build();
app.UseCors();

app.MapGet("/", () => Results.Ok(new
{
    status = "POSPrintService running",
    version = "1.0.0",
    os = RuntimeInformation.OSDescription
}));

app.MapPost("/print", async (PrintRequest request, PrinterService printer) =>
{
    try
    {
        await printer.PrintReceiptAsync(request);
        return Results.Ok(new { success = true, message = "Printed successfully" });
    }
    catch (Exception ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: 500);
    }
});

// Endpoint pour l'impression via Windows Driver
app.MapPost("/print-windows", async (PrintRequest request, PrinterService printer) =>
{
    try
    {
        await printer.PrintViaWindowsDriverAsync(request);
        return Results.Ok(new { success = true, message = "Printed via Windows driver" });
    }
    catch (Exception ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: 500);
    }
});

app.MapGet("/status", (PrinterService printer) => Results.Ok(printer.GetStatus()));

app.MapGet("/ports", () =>
{
    var ports = new List<object>();

    try
    {
        var comPorts = SerialPort.GetPortNames();
        foreach (var p in comPorts)
        {
            if (!string.IsNullOrEmpty(p))
            {
                ports.Add(new
                {
                    name = p,
                    type = "serial",
                    label = $"🔌 {p}"
                });
            }
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            ports.Add(new { name = "USB001", type = "usb", label = "🔌 USB001" });
            ports.Add(new { name = "USB002", type = "usb", label = "🔌 USB002" });
        }

        ports.Add(new
        {
            name = "simulate",
            type = "simulate",
            label = "🖥️ Mode Simulation (HTML/JSON)"
        });

        return Results.Ok(new { ports });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Erreur générale: {ex.Message}");
        return Results.Ok(new { ports = new List<object>() });
    }
});

app.MapGet("/config", (PrinterService printer) => Results.Ok(printer.GetConfig()));

app.MapPost("/config", async (PrinterConfig cfg, PrinterService printer) =>
{
    try
    {
        await printer.ApplyConfigAsync(cfg);
        return Results.Ok(new { success = true, message = "Config saved" });
    }
    catch (Exception ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: 500);
    }
});

app.MapPost("/test-print", async (PrinterService printer) =>
{
    try
    {
        await printer.PrintTestPageAsync();
        return Results.Ok(new { success = true, message = "Test printed" });
    }
    catch (Exception ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: 500);
    }
});

app.MapPost("/test-connection", async (string portName, PrinterService printer) =>
{
    try
    {
        var result = await printer.TestPrinterConnectionAsync(portName);
        return Results.Ok(new { success = result, message = result ? "Connexion OK" : "Échec de connexion" });
    }
    catch (Exception ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: 500);
    }
});

app.MapPost("/scan-ports", () =>
{
    var results = new List<object>();

    foreach (var port in SerialPort.GetPortNames())
    {
        try
        {
            using var p = new SerialPort(port, 9600, Parity.None, 8, StopBits.One);
            p.ReadTimeout = 500;
            p.WriteTimeout = 500;
            p.Open();

            var e = new ESCPOS_NET.Emitters.EPSON();
            var initData = e.Initialize();
            p.Write(initData, 0, initData.Length);
            p.Close();

            results.Add(new
            {
                port,
                status = "✅ Imprimante trouvée !",
                type = "Printer detected"
            });
        }
        catch (UnauthorizedAccessException)
        {
            results.Add(new
            {
                port,
                status = "⚠️ Port occupé",
                type = "Busy"
            });
        }
        catch
        {
            results.Add(new
            {
                port,
                status = "❌ Aucune imprimante",
                type = "No printer"
            });
        }
    }

    return Results.Ok(new { scan = results });
});

app.MapPost("/print-escpos", async (PrintRequest request, PrinterService printer) =>
{
    try
    {
        await printer.PrintViaWindowsDriverAsync(request);
        return Results.Ok(new { success = true, message = "ESC/POS printed" });
    }
    catch (Exception ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: 500);
    }
});

app.MapPost("/print-raw", async (PrintRequest request, PrinterService printer) =>
{
    try
    {
        await printer.PrintViaWindowsDriverAsync(request);
        return Results.Ok(new { success = true, message = "Raw printed" });
    }
    catch (Exception ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: 500);
    }
});

app.MapPost("/print-windows-driver", async (PrintRequest request) =>
{
    try
    {
        // Utiliser le driver Windows directement
        var printerName = "XP-58 (copy 1)"; // Utilisez le nom exact de votre imprimante
        
        var text = $@"
{request.StoreName ?? "MON MAGASIN"}
========================
Reçu #: {request.ReceiptNo}
Caissier: {request.Cashier}
Date: {DateTime.Now:dd/MM/yyyy HH:mm:ss}
------------------------
";

        foreach (var item in request.Items)
        {
            var lineTotal = item.Qty * item.Price;
            text += $"{item.Name,-18} x{item.Qty,2}\n";
            text += $"  {item.Price,8:F2} MAD  {lineTotal,8:F2} MAD\n";
        }

        text += $@"------------------------
TOTAL: {request.Total,22:F2} MAD
";

        if (request.Tax.HasValue && request.Tax.Value > 0)
            text += $"TVA: {request.Tax.Value,24:F2} MAD\n";

        if (!string.IsNullOrEmpty(request.PaymentMethod))
            text += $"Paiement: {request.PaymentMethod,19}\n";

        text += $@"
Merci pour votre visite !

";

        // Impression via le driver Windows
        using var printDoc = new System.Drawing.Printing.PrintDocument();
        printDoc.PrinterSettings.PrinterName = printerName;
        printDoc.PrinterSettings.Copies = 1;
        
        printDoc.PrintPage += (sender, e) =>
        {
            var font = new System.Drawing.Font("Courier New", 10, System.Drawing.FontStyle.Regular);
            var brush = new System.Drawing.SolidBrush(System.Drawing.Color.Black);
            var rect = new System.Drawing.RectangleF(10, 10, e.MarginBounds.Width, e.MarginBounds.Height);
            
            e.Graphics.DrawString(text, font, brush, rect);
        };
        
        printDoc.Print();
        
        return Results.Ok(new { success = true, message = "Printed via Windows driver" });
    }
    catch (Exception ex)
    {
        return Results.Json(new { success = false, error = ex.Message }, statusCode: 500);
    }
});



await app.RunAsync();