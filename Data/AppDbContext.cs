using freakBurguer.Models;
using Microsoft.EntityFrameworkCore;

namespace freakBurguer.Data;

public class AppDbContext : DbContext
{
    public DbSet<Item> Items => Set<Item>();
    public DbSet<ItemVariant> ItemVariants => Set<ItemVariant>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        options.UseSqlite("Data Source=freakburguer.db");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Item>().Property(p => p.Price).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<Order>().Property(p => p.Total).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<OrderItem>().Property(p => p.UnitPrice).HasColumnType("decimal(10,2)");
        modelBuilder.Entity<ItemVariant>().Property(p => p.ExtraPrice).HasColumnType("decimal(10,2)");

        modelBuilder.Entity<ItemVariant>()
            .HasOne(v => v.Item)
            .WithMany(i => i.Variants)
            .HasForeignKey(v => v.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Item>().HasData(
            new Item { Id = 1, Name = "Hamburguesa Clásica", Price = 4500m, Category = "Hamburguesas" },
            new Item { Id = 2, Name = "Hamburguesa Doble",    Price = 5800m, Category = "Hamburguesas" },
            new Item { Id = 3, Name = "Hamburguesa Bacon",    Price = 6200m, Category = "Hamburguesas" },
            new Item { Id = 4, Name = "Hamburguesa Veggie",   Price = 5000m, Category = "Hamburguesas" },
            new Item { Id = 5, Name = "Papas Chicas",         Price = 1800m, Category = "Papas" },
            new Item { Id = 6, Name = "Papas Grandes",        Price = 2500m, Category = "Papas" },
            new Item { Id = 7, Name = "Papas con Cheddar",    Price = 3200m, Category = "Papas" },
            new Item { Id = 8, Name = "Coca-Cola 500ml",      Price = 1500m, Category = "Bebidas" },
            new Item { Id = 9, Name = "Agua Mineral",         Price = 1200m, Category = "Bebidas" },
            new Item { Id = 10, Name = "Cerveza Lata",        Price = 2200m, Category = "Bebidas" }
        );

        modelBuilder.Entity<ItemVariant>().HasData(
            new ItemVariant { Id = 1,  ItemId = 1, Name = "Sin queso"   },
            new ItemVariant { Id = 2,  ItemId = 1, Name = "Sin huevo"   },
            new ItemVariant { Id = 3,  ItemId = 1, Name = "Sin lechuga" },
            new ItemVariant { Id = 4,  ItemId = 1, Name = "Sin cebolla" },
            new ItemVariant { Id = 5,  ItemId = 1, Name = "Sin tomate"  },
            new ItemVariant { Id = 6,  ItemId = 1, Name = "Sin pickles" },
            new ItemVariant { Id = 7,  ItemId = 2, Name = "Sin queso"   },
            new ItemVariant { Id = 8,  ItemId = 2, Name = "Sin huevo"   },
            new ItemVariant { Id = 9,  ItemId = 2, Name = "Sin lechuga" },
            new ItemVariant { Id = 10, ItemId = 2, Name = "Sin cebolla" },
            new ItemVariant { Id = 11, ItemId = 2, Name = "Doble carne" },
            new ItemVariant { Id = 12, ItemId = 3, Name = "Sin queso"   },
            new ItemVariant { Id = 13, ItemId = 3, Name = "Sin cebolla" },
            new ItemVariant { Id = 14, ItemId = 3, Name = "Extra bacon" },
            new ItemVariant { Id = 15, ItemId = 4, Name = "Sin queso"   },
            new ItemVariant { Id = 16, ItemId = 4, Name = "Sin lechuga" }
        );
    }
}
