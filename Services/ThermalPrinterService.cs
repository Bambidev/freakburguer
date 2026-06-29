using ESC_POS_USB_NET.Printer;
using freakBurguer.Models;

namespace freakBurguer.Services;

public static class PrinterSettings
{
    // Nombre EXACTO de la impresora tal como aparece en:
    // Panel de control > Hardware y sonido > Dispositivos e impresoras
    // (clic derecho en la impresora > Propiedades > "Nombre de la impresora")
    public const string PrinterName = "POS58 Printer";

    public const string ShopName = "FREAK BURGUER";
}

public class ThermalPrinterService
{
    private readonly string _printerName;

    public ThermalPrinterService(string? printerName = null)
    {
        _printerName = string.IsNullOrWhiteSpace(printerName)
            ? PrinterSettings.PrinterName
            : printerName;
    }

    public void PrintCustomerTicket(Order order)
    {
        var p = new Printer(_printerName);

        // Encabezado
        p.AlignCenter();
        p.DoubleWidth2();
        p.Append(PrinterSettings.ShopName);
        p.NormalWidth();
        p.Append("TICKET CLIENTE");
        p.NewLines(1);

        // Datos del pedido
        p.AlignLeft();
        p.Append($"Pedido:  {order.OrderNumber}");
        p.Append($"Cliente: {order.CustomerName}");
        p.Append($"Fecha:   {order.CreatedAt:dd/MM/yyyy HH:mm}");
        p.NewLines(1);
        p.Separator();

        // Detalle de items
        foreach (var item in order.OrderItems)
        {
            p.Append($"{item.Quantity} x {item.ItemName}");
            p.AlignRight();
            p.Append($"${item.UnitPrice,8:N2}  Sub: ${item.Subtotal,8:N2}");
            p.AlignLeft();
            if (!string.IsNullOrWhiteSpace(item.Note))
                p.Append($"   > {item.Note}");
        }
        p.Separator();

        // Total destacado
        p.AlignRight();
        p.DoubleWidth3();
        p.BoldMode($"TOTAL: ${order.Total,8:N2}");
        p.NormalWidth();
        p.AlignLeft();
        p.NewLines(1);

        p.AlignCenter();
        p.Append("Gracias por su compra!");
        p.NewLines(3);
        p.FullPaperCut();

        p.PrintDocument();
    }

    public void PrintKitchenTicket(Order order)
    {
        var p = new Printer(_printerName);

        // Encabezado cocina
        p.AlignCenter();
        p.BoldMode("COCINA");
        p.NewLines(1);
        p.DoubleWidth3();
        p.BoldMode($"#{order.OrderNumber}");
        p.NormalWidth();
        p.NewLines(1);

        p.AlignLeft();
        p.BoldMode($"Cliente: {order.CustomerName}");
        p.Append($"Hora:    {order.CreatedAt:HH:mm}");
        p.NewLines(1);
        p.Separator();

        // Items bien grandes con variantes y notas bien visibles
        foreach (var item in order.OrderItems)
        {
            p.DoubleWidth2();
            p.BoldMode($"{item.Quantity} x {item.ItemName}");
            p.NormalWidth();
            p.NewLines(1);

            if (!string.IsNullOrWhiteSpace(item.Variants))
            {
                p.BoldMode($">> VARIANTES: {item.Variants}");
            }
            if (!string.IsNullOrWhiteSpace(item.Note))
            {
                p.BoldMode($">> NOTA: {item.Note}");
            }
            p.NewLines(1);
        }

        p.Separator();
        p.NewLines(3);
        p.FullPaperCut();

        p.PrintDocument();
    }
}
