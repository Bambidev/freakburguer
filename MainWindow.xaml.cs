using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using freakBurguer.Data;
using freakBurguer.Models;
using freakBurguer.Services;
using Microsoft.EntityFrameworkCore;

namespace freakBurguer;

public partial class MainWindow : Window
{
    private readonly AppDbContext _db = new();
    private readonly ObservableCollection<CartLine> _cart = new();
    private readonly ThermalPrinterService _printer = new();
    private bool _suppressNoteEvent;
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    // Cache de variantes por ItemId
    private Dictionary<int, List<ItemVariant>> _variantsByItem = new();

    // Admin
    private Item? _editingItem;
    private bool _isNewItem;
    private readonly ObservableCollection<VariantEntry> _adminVariants = new();

    public MainWindow()
    {
        InitializeComponent();
        CartGrid.ItemsSource = _cart;
        AdminVariantsList.ItemsSource = _adminVariants;
        _cart.CollectionChanged += (_, _) => UpdateTotal();
        _clockTimer.Tick += (_, _) => UpdateDateLabel();
        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        EnsureSchema();
        _db.Database.EnsureCreated();
        ReloadVariantsCache();
        LoadMenu();
        LoadHistory();
        UpdateDateLabel();
        _clockTimer.Start();
    }

    private void UpdateDateLabel()
    {
        DateText.Text = $"📅 {DateTime.Now:dddd dd/MM}  •  🕐 {DateTime.Now:HH:mm}";
    }

    // ---------------- SCHEMA MIGRATION ----------------

    private void EnsureSchema()
    {
        var conn = _db.Database.GetDbConnection();
        var wasOpen = conn.State == ConnectionState.Open;
        if (!wasOpen) conn.Open();

        try
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='ItemVariants'";
                var hasTable = Convert.ToInt64(cmd.ExecuteScalar() ?? 0L) > 0;

                if (!hasTable)
                {
                    cmd.CommandText = @"CREATE TABLE ItemVariants (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        ItemId INTEGER NOT NULL,
                        Name TEXT NOT NULL,
                        ExtraPrice TEXT NOT NULL DEFAULT '0',
                        FOREIGN KEY (ItemId) REFERENCES Items(Id) ON DELETE CASCADE
                    )";
                    cmd.ExecuteNonQuery();

                    var seed = new Dictionary<int, string[]>
                    {
                        { 1, new[] { "Sin queso", "Sin huevo", "Sin lechuga", "Sin cebolla", "Sin tomate", "Sin pickles" } },
                        { 2, new[] { "Sin queso", "Sin huevo", "Sin lechuga", "Sin cebolla", "Doble carne" } },
                        { 3, new[] { "Sin queso", "Sin cebolla", "Extra bacon" } },
                        { 4, new[] { "Sin queso", "Sin lechuga" } }
                    };
                    foreach (var (itemId, names) in seed)
                    {
                        foreach (var name in names)
                        {
                            cmd.CommandText = "INSERT INTO ItemVariants (ItemId, Name) VALUES ($i, $n)";
                            cmd.Parameters.Clear();
                            var p1 = cmd.CreateParameter(); p1.ParameterName = "$i"; p1.Value = itemId;
                            var p2 = cmd.CreateParameter(); p2.ParameterName = "$n"; p2.Value = name;
                            cmd.Parameters.Add(p1);
                            cmd.Parameters.Add(p2);
                            cmd.ExecuteNonQuery();
                        }
                    }
                }
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('OrderItems') WHERE name='Variants'";
                var hasCol = Convert.ToInt64(cmd.ExecuteScalar() ?? 0L) > 0;
                if (!hasCol)
                {
                    cmd.CommandText = "ALTER TABLE OrderItems ADD COLUMN Variants TEXT NOT NULL DEFAULT ''";
                    cmd.ExecuteNonQuery();
                }
            }
        }
        finally
        {
            if (!wasOpen) conn.Close();
        }
    }

    private void ReloadVariantsCache()
    {
        _variantsByItem = _db.ItemVariants
            .AsNoTracking()
            .GroupBy(v => v.ItemId)
            .ToDictionary(g => g.Key, g => g.OrderBy(v => v.Id).ToList());
    }

    // ---------------- MENU ----------------

    private void LoadMenu()
    {
        var items = _db.Items.OrderBy(i => i.Category).ThenBy(i => i.Name).ToList();
        var view = new CollectionViewSource { Source = items };
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Item.Category)));
        MenuItems.ItemsSource = view.View;
    }

    private void MenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int itemId) return;
        var item = _db.Items.Find(itemId);
        if (item == null) return;

        // Cada click crea una línea nueva para que cada item con distinta
        // configuración (variantes / nota) quede diferenciado en el carrito.
        _cart.Add(new CartLine
        {
            ItemId = item.Id,
            ItemName = item.Name,
            UnitPrice = item.Price,
            Quantity = 1
        });
        UpdateTotal();
        CartGrid.SelectedIndex = _cart.Count - 1;
        CartGrid.ScrollIntoView(CartGrid.SelectedItem);
    }

    // ---------------- CART ----------------

    private CartLine? SelectedLine => CartGrid.SelectedItem as CartLine;

    private void AddQty_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLine == null) { Flash("Seleccioná un item del carrito."); return; }
        SelectedLine.Quantity++;
        UpdateTotal();
    }

    private void SubQty_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLine == null) { Flash("Seleccioná un item del carrito."); return; }
        if (SelectedLine.Quantity > 1) SelectedLine.Quantity--;
        else _cart.Remove(SelectedLine);
        UpdateTotal();
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLine == null) { Flash("Seleccioná un item del carrito."); return; }
        _cart.Remove(SelectedLine);
        UpdateTotal();
    }

    private void CartGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _suppressNoteEvent = true;
        NoteBox.Text = SelectedLine?.Note ?? string.Empty;
        _suppressNoteEvent = false;
        LoadVariantsForSelectedLine();
    }

    private void LoadVariantsForSelectedLine()
    {
        if (SelectedLine == null)
        {
            VariantsList.ItemsSource = null;
            return;
        }
        var variants = _variantsByItem.GetValueOrDefault(SelectedLine.ItemId, new());
        VariantsList.ItemsSource = variants.Select(v => new VariantOption
        {
            Id = v.Id,
            Name = v.Name,
            IsSelected = SelectedLine.SelectedVariantIds.Contains(v.Id)
        }).ToList();
    }

    private void NoteBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressNoteEvent) return;
        if (SelectedLine != null) SelectedLine.Note = NoteBox.Text;
    }

    private void Variant_Changed(object sender, RoutedEventArgs e)
    {
        if (SelectedLine == null) return;
        if (sender is CheckBox cb && cb.DataContext is VariantOption opt)
        {
            if (opt.IsSelected) SelectedLine.SelectedVariantIds.Add(opt.Id);
            else SelectedLine.SelectedVariantIds.Remove(opt.Id);

            var variants = _variantsByItem.GetValueOrDefault(SelectedLine.ItemId, new());
            SelectedLine.VariantsText = string.Join(", ",
                variants.Where(v => SelectedLine.SelectedVariantIds.Contains(v.Id)).Select(v => v.Name));
        }
    }

    private void UpdateTotal()
    {
        var total = _cart.Sum(c => c.Subtotal);
        TotalText.Text = $"TOTAL: ${total,8:N0}";
    }

    // ---------------- GENERATE ORDER ----------------

    private void GenerateOrder_Click(object sender, RoutedEventArgs e)
    {
        if (_cart.Count == 0) { Flash("El carrito está vacío."); return; }
        if (string.IsNullOrWhiteSpace(CustomerNameBox.Text))
        {
            Flash("Ingresá el nombre del cliente.");
            CustomerNameBox.Focus();
            return;
        }

        var order = new Order
        {
            CustomerName = CustomerNameBox.Text.Trim(),
            Total = _cart.Sum(c => c.Subtotal),
            CreatedAt = DateTime.Now,
            OrderItems = _cart.Select(c => new OrderItem
            {
                ItemId = c.ItemId,
                ItemName = c.ItemName,
                Quantity = c.Quantity,
                UnitPrice = c.UnitPrice,
                Variants = GetVariantsText(c.ItemId, c.SelectedVariantIds),
                Note = c.Note ?? string.Empty
            }).ToList()
        };

        order.OrderNumber = GenerateOrderNumber();
        _db.Orders.Add(order);
        _db.SaveChanges();

        bool printed = TryPrint(order);

        var icon = printed ? "✅" : "⚠️";
        var msg = printed
            ? $"Pedido {order.OrderNumber} guardado e impreso."
            : $"Pedido {order.OrderNumber} guardado. No se pudo imprimir.";
        ShowToast($"{icon}  {msg}\nCliente: {order.CustomerName}  •  Total: ${order.Total,8:N0}");

        _cart.Clear();
        CustomerNameBox.Clear();
        NoteBox.Clear();
        LoadHistory();
    }

    private string GetVariantsText(int itemId, HashSet<int> ids)
    {
        if (ids.Count == 0) return string.Empty;
        var list = _variantsByItem.GetValueOrDefault(itemId, new());
        return string.Join(", ", list.Where(v => ids.Contains(v.Id)).Select(v => v.Name));
    }

    private bool TryPrint(Order order)
    {
        try
        {
            _printer.PrintKitchenTicket(order);
            _printer.PrintCustomerTicket(order);
            return true;
        }
        catch (Exception ex)
        {
            try
            {
                File.AppendAllText("print_errors.log",
                    $"[{DateTime.Now}] {ex.GetType().Name}: {ex.Message}{Environment.NewLine}");
            }
            catch { /* ignore */ }
            return false;
        }
    }

    private string GenerateOrderNumber()
    {
        var today = DateTime.Today;
        var countToday = _db.Orders.Count(o => o.CreatedAt.Date == today);
        return $"P-{today:yyMMdd}-{(countToday + 1):0000}";
    }

    // ---------------- HISTORY ----------------

    private void LoadHistory()
    {
        var today = DateTime.Today;
        var orders = _db.Orders
            .Include(o => o.OrderItems)
            .Where(o => o.CreatedAt.Date == today)
            .OrderByDescending(o => o.CreatedAt)
            .ToList();

        var rows = orders.Select(o => new OrderRow
        {
            Id = o.Id,
            OrderNumber = o.OrderNumber,
            CustomerName = o.CustomerName,
            Total = o.Total,
            CreatedAt = o.CreatedAt,
            ItemCount = o.OrderItems.Sum(i => i.Quantity),
            Items = o.OrderItems.ToList()
        }).ToList();

        HistoryGrid.ItemsSource = rows;
        var totalFacturado = rows.Sum(r => r.Total);
        HistorySummary.Text = $"Pedidos de hoy: {rows.Count}  |  Total facturado: ${totalFacturado,8:N0}";
    }

    private void ShowHistory_Click(object sender, RoutedEventArgs e)
    {
        LoadHistory();
        HistoryOverlay.Visibility = Visibility.Visible;
    }

    private void CloseHistory_Click(object sender, RoutedEventArgs e)
    {
        HistoryOverlay.Visibility = Visibility.Collapsed;
    }

    private void RefreshHistory_Click(object sender, RoutedEventArgs e)
    {
        LoadHistory();
    }

    private void HistoryGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        HistoryDetail.ItemsSource = (HistoryGrid.SelectedItem as OrderRow)?.Items;
    }

    // ---------------- ADMIN ----------------

    private void ShowAdmin_Click(object sender, RoutedEventArgs e)
    {
        LoadAdminItems();
        AdminOverlay.Visibility = Visibility.Visible;
        ResetForm();
    }

    private void CloseAdmin_Click(object sender, RoutedEventArgs e)
    {
        AdminOverlay.Visibility = Visibility.Collapsed;
        ResetForm();
    }

    private void LoadAdminItems()
    {
        var items = _db.Items.OrderBy(i => i.Category).ThenBy(i => i.Name).ToList();
        var rows = items.Select(i => new AdminItemRow
        {
            Id = i.Id,
            Name = i.Name,
            Price = i.Price,
            Category = i.Category,
            CategoryIcon = CategoryIconFor(i.Category),
            VariantCount = _variantsByItem.GetValueOrDefault(i.Id, new()).Count
        }).ToList();
        AdminItemsList.ItemsSource = rows;
    }

    private static string CategoryIconFor(string category) => category switch
    {
        "Hamburguesas" => "🍔",
        "Papas"        => "🍟",
        "Bebidas"      => "🥤",
        "Postres"      => "🍰",
        "Extras"       => "➕",
        _              => "🍽️"
    };

    private void NewItem_Click(object sender, RoutedEventArgs e)
    {
        _isNewItem = true;
        _editingItem = null;
        FormTitle.Text = "Nuevo Item";
        ItemNameBox.Text = string.Empty;
        ItemCategoryBox.Text = string.Empty;
        ItemPriceBox.Text = string.Empty;
        _adminVariants.Clear();
        VariantsEditor.Visibility = Visibility.Visible;
        AdminItemsList.SelectedItem = null;
    }

    private void AdminItemsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AdminItemsList.SelectedItem is not AdminItemRow row) return;
        BeginEdit(row.Id);
    }

    private void EditItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is int id) BeginEdit(id);
    }

    private void BeginEdit(int id)
    {
        _isNewItem = false;
        _editingItem = _db.Items.Find(id);
        if (_editingItem == null) return;

        FormTitle.Text = $"Editar: {_editingItem.Name}";
        ItemNameBox.Text = _editingItem.Name;
        ItemCategoryBox.Text = _editingItem.Category;
        ItemPriceBox.Text = _editingItem.Price.ToString("0.##");

        _adminVariants.Clear();
        var variants = _variantsByItem.GetValueOrDefault(id, new());
        foreach (var v in variants)
            _adminVariants.Add(new VariantEntry { Id = v.Id, Name = v.Name });
        VariantsEditor.Visibility = Visibility.Visible;
    }

    private void DeleteItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        var item = _db.Items.Include(i => i.Variants).FirstOrDefault(i => i.Id == id);
        if (item == null) return;

        var confirm = MessageBox.Show(
            $"¿Eliminar \"{item.Name}\" y sus {item.Variants.Count} variantes?",
            "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        _db.ItemVariants.RemoveRange(item.Variants);
        _db.Items.Remove(item);
        _db.SaveChanges();
        ReloadVariantsCache();
        LoadAdminItems();
        LoadMenu();
        Flash($"Item \"{item.Name}\" eliminado.");
    }

    private void CancelForm_Click(object sender, RoutedEventArgs e)
    {
        ResetForm();
    }

    private void ResetForm()
    {
        _editingItem = null;
        _isNewItem = false;
        FormTitle.Text = "Nuevo Item";
        ItemNameBox.Text = string.Empty;
        ItemCategoryBox.Text = string.Empty;
        ItemPriceBox.Text = string.Empty;
        NewVariantBox.Text = string.Empty;
        _adminVariants.Clear();
        VariantsEditor.Visibility = Visibility.Visible;
        AdminItemsList.SelectedItem = null;
    }

    private void SaveItem_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ItemNameBox.Text)) { Flash("Ingresá un nombre."); return; }
        if (string.IsNullOrWhiteSpace(ItemCategoryBox.Text)) { Flash("Ingresá una categoría."); return; }
        if (!decimal.TryParse(ItemPriceBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var price) || price < 0)
        { Flash("Precio inválido."); return; }

        if (_isNewItem || _editingItem == null)
        {
            var newItem = new Item
            {
                Name = ItemNameBox.Text.Trim(),
                Category = ItemCategoryBox.Text.Trim(),
                Price = price
            };
            _db.Items.Add(newItem);
            _db.SaveChanges();

            // Guardar las variantes que el usuario tipeó en el form
            foreach (var entry in _adminVariants.Where(v => v.Id == null))
            {
                _db.ItemVariants.Add(new ItemVariant { ItemId = newItem.Id, Name = entry.Name });
            }
            if (_adminVariants.Any(v => v.Id == null)) _db.SaveChanges();

            Flash($"Item \"{newItem.Name}\" creado con {_adminVariants.Count(v => v.Id == null)} variantes.");
        }
        else
        {
            _editingItem.Name = ItemNameBox.Text.Trim();
            _editingItem.Category = ItemCategoryBox.Text.Trim();
            _editingItem.Price = price;
            _db.SaveChanges();
            Flash($"Item \"{_editingItem.Name}\" actualizado.");
        }

        ReloadVariantsCache();
        LoadAdminItems();
        LoadMenu();
        ResetForm();
    }

    private void NewVariantBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            AddVariant_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void AddVariant_Click(object sender, RoutedEventArgs e)
    {
        var name = NewVariantBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;

        if (_isNewItem || _editingItem == null)
        {
            // Item nuevo: se guarda en la lista pendiente, se persiste al hacer Guardar
            _adminVariants.Add(new VariantEntry { Id = null, Name = name });
        }
        else
        {
            // Item existente: persistir de una
            var variant = new ItemVariant { ItemId = _editingItem.Id, Name = name };
            _db.ItemVariants.Add(variant);
            _db.SaveChanges();
            _adminVariants.Add(new VariantEntry { Id = variant.Id, Name = name });
            ReloadVariantsCache();
            LoadAdminItems();
        }

        NewVariantBox.Clear();
        NewVariantBox.Focus();
    }

    private void DeleteVariant_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not VariantEntry entry) return;
        _adminVariants.Remove(entry);

        if (entry.Id.HasValue)
        {
            var variant = _db.ItemVariants.Find(entry.Id.Value);
            if (variant != null)
            {
                _db.ItemVariants.Remove(variant);
                _db.SaveChanges();
                ReloadVariantsCache();
                LoadAdminItems();
            }
        }
    }

    // ---------------- UX helpers ----------------

    private void Flash(string message) => ShowToast($"⚠️  {message}");

    private void ShowToast(string message)
    {
        var toast = new Border
        {
            Background = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1F1F1F")),
            BorderBrush = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF8F00")),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(20, 14, 20, 14),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 20, 0, 0),
            Child = new TextBlock
            {
                Text = message,
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold
            }
        };
        Grid.SetRowSpan(toast, 2);

        var host = (Grid)Content;
        host.Children.Add(toast);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            host.Children.Remove(toast);
        };
        timer.Start();
    }
}

// ---------- ViewModels y converters ----------

public class CategoryIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value?.ToString() switch
        {
            "Hamburguesas" => "🍔",
            "Papas"        => "🍟",
            "Bebidas"      => "🥤",
            "Postres"      => "🍰",
            "Extras"       => "➕",
            _              => "🍽️"
        };
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b && b ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility v && v == Visibility.Visible;
}

public class CartLine : INotifyPropertyChanged
{
    public int ItemId { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public HashSet<int> SelectedVariantIds { get; set; } = new();

    private int _quantity = 1;
    public int Quantity
    {
        get => _quantity;
        set
        {
            if (value < 1) value = 1;
            _quantity = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Subtotal));
        }
    }

    private string _note = string.Empty;
    public string Note
    {
        get => _note;
        set { _note = value ?? string.Empty; OnPropertyChanged(); OnPropertyChanged(nameof(HasNote)); }
    }
    public bool HasNote => !string.IsNullOrWhiteSpace(_note);

    private string _variantsText = string.Empty;
    public string VariantsText
    {
        get => _variantsText;
        set { _variantsText = value ?? string.Empty; OnPropertyChanged(); OnPropertyChanged(nameof(HasVariants)); }
    }
    public bool HasVariants => !string.IsNullOrWhiteSpace(_variantsText);

    public decimal Subtotal => Quantity * UnitPrice;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class VariantOption : INotifyPropertyChanged
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class OrderRow
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public DateTime CreatedAt { get; set; }
    public int ItemCount { get; set; }
    public string ItemCountText => $"{ItemCount} items";
    public List<OrderItem> Items { get; set; } = new();
}

public class AdminItemRow
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Category { get; set; } = string.Empty;
    public string CategoryIcon { get; set; } = "🍽️";
    public int VariantCount { get; set; }
}

public class VariantEntry
{
    public int? Id { get; set; }
    public string Name { get; set; } = string.Empty;
}
