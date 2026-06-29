namespace freakBurguer.Models;

public class ItemVariant
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal ExtraPrice { get; set; } = 0m;
}
