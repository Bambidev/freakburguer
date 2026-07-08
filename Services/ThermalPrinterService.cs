using ESC_POS_USB_NET.Printer;
using freakBurguer.Models;

namespace freakBurguer.Services;

public static class PrinterSettings
{
    public const string PrinterName = "XP-76C";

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

        p.AlignCenter();
        p.DoubleWidth2();
        p.Append(PrinterSettings.ShopName);
        p.NormalWidth();
        p.NewLines(1);

        p.AlignCenter();
        p.DoubleWidth3();
        p.Append(order.OrderNumber);
        p.NormalWidth();
        p.NewLines(1);

        p.AlignLeft();
        p.Append($"Cliente: {order.CustomerName}");
        p.Append($"Fecha:   {order.CreatedAt:dd/MM/yyyy HH:mm}");
        p.NewLines(1);
        p.Separator();

        foreach (var item in order.OrderItems)
        {
            p.Append($"{item.Quantity} x {item.ItemName}");
            if (!string.IsNullOrWhiteSpace(item.Variants))
                p.Append($"   > {item.Variants}");
            if (!string.IsNullOrWhiteSpace(item.Note))
                p.Append($"   > {item.Note}");
            p.AlignRight();
            p.Append($"${item.Subtotal,8:N2}");
            p.AlignLeft();
        }
        p.Separator();

        p.AlignRight();
        p.DoubleWidth2();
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

        p.AlignCenter();
        p.DoubleWidth2();
        p.Append(PrinterSettings.ShopName);
        p.NormalWidth();
        p.NewLines(1);

        p.AlignCenter();
        p.DoubleWidth3();
        p.Append($"#{order.OrderNumber}");
        p.NormalWidth();
        p.NewLines(1);

        p.AlignLeft();
        p.Append($"Cliente: {order.CustomerName}");
        p.Append($"Hora:    {order.CreatedAt:HH:mm}");
        p.NewLines(1);
        p.Separator();

        foreach (var item in order.OrderItems)
        {
            p.Append($"{item.Quantity} x {item.ItemName}");
            if (!string.IsNullOrWhiteSpace(item.Variants))
                p.Append($"   > {item.Variants}");
            if (!string.IsNullOrWhiteSpace(item.Note))
                p.Append($"   > {item.Note}");
        }
        p.Separator();
        p.NewLines(1);
        p.AlignLeft();
        p.Append("Nota: _____________________________");
        p.NewLines(3);
        p.FullPaperCut();

        p.PrintDocument();
    }
}
