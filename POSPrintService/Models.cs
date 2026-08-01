namespace POSPrintService;

public record PrintRequest(
    string ReceiptNo,
    string Cashier,
    string StoreName,
    decimal Total,
    decimal? Tax,
    decimal? Discount,
    string? PaymentMethod,
    string? Note,
    List<OrderItem> Items
);

public record OrderItem(
    string Name,
    int Qty,
    decimal Price
);

public record PrinterConfig(
    string Mode,
    string? PortName,
    string? Host,
    int? Port,
    int? BaudRate,
    string? SimulateOutputDir,
    bool? AutoOpenBrowser
);
