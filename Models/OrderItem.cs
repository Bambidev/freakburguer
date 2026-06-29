namespace freakBurguer.Models;

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string Variants { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public decimal Subtotal => Quantity * UnitPrice;
}
