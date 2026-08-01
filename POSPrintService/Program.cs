using POSPrintService;
using System.IO.Ports;
using System.Runtime.InteropServices;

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

app.MapGet("/status", (PrinterService printer) => Results.Ok(printer.GetStatus()));

app.MapGet("/ports", () =>
{
    var ports = new List<object>();

    foreach (var p in SerialPort.GetPortNames())
        ports.Add(new { name = p, type = "serial", label = $"Serial: {p}" });

    if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
    {
        foreach (var dev in new[] { "/dev/usb/lp0", "/dev/usb/lp1", "/dev/lp0" })
            if (File.Exists(dev)) ports.Add(new { name = dev, type = "usb", label = $"USB: {dev}" });
    }

    if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
    {
        foreach (var p in new[] { "USB001", "USB002", "LPT1" })
            ports.Add(new { name = p, type = "usb", label = $"USB: {p}" });
    }

    return Results.Ok(new { ports });
});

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

await app.RunAsync();
