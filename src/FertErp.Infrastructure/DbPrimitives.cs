using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Infrastructure;

/// <summary>The few statements that must be atomic in SQL Server. Call them inside a transaction.</summary>
public interface IDbPrimitives
{
    Task<bool> LockShopAsync(FertDbContext db, int shopId);
    Task<bool> LockFarmerAsync(FertDbContext db, int farmerId);
    Task<int> TakeNumberAsync(FertDbContext db, int seriesId);
    Task<bool> TryRemoveStockAsync(FertDbContext db, int shopId, int godownId, int batchId, decimal quantity);
    Task AddStockAsync(FertDbContext db, int shopId, int godownId, int productId, int batchId, decimal quantity);
}

public sealed class SqlServerPrimitives : IDbPrimitives
{
    private static SqlParameter Int(string name, int v) => new(name, SqlDbType.Int) { Value = v };
    // An explicit scale matters: the default decimal parameter has 2 places and would round quantities.
    private static SqlParameter Qty(decimal v) => new("@qty", SqlDbType.Decimal) { Precision = 18, Scale = 3, Value = v };

    public async Task<bool> LockShopAsync(FertDbContext db, int shopId) => await db.Database.ExecuteSqlRawAsync(
        "UPDATE dbo.Shops SET LockCounter = LockCounter + 1 WHERE Id = @id", Int("@id", shopId)) == 1;

    public async Task<bool> LockFarmerAsync(FertDbContext db, int farmerId) => await db.Database.ExecuteSqlRawAsync(
        "UPDATE dbo.Farmers SET LockCounter = LockCounter + 1 WHERE Id = @id", Int("@id", farmerId)) == 1;

    public async Task<int> TakeNumberAsync(FertDbContext db, int seriesId)
    {
        var values = await db.Database.SqlQueryRaw<int>(
            "UPDATE dbo.NumberSeries SET NextNumber = NextNumber + 1 OUTPUT deleted.NextNumber AS [Value] WHERE Id = @id",
            Int("@id", seriesId)).ToListAsync();
        return values.Single();
    }

    public async Task<bool> TryRemoveStockAsync(FertDbContext db, int shopId, int godownId, int batchId, decimal quantity) =>
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE dbo.StockBalances SET Quantity = Quantity - @qty " +
            "WHERE ShopId = @shop AND GodownId = @godown AND BatchId = @batch AND Quantity >= @qty",
            Qty(quantity), Int("@shop", shopId), Int("@godown", godownId), Int("@batch", batchId)) == 1;

    public async Task AddStockAsync(FertDbContext db, int shopId, int godownId, int productId, int batchId, decimal quantity) =>
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE dbo.StockBalances WITH (UPDLOCK, SERIALIZABLE) SET Quantity = Quantity + @qty " +
            "WHERE ShopId = @shop AND GodownId = @godown AND BatchId = @batch; " +
            "IF @@ROWCOUNT = 0 INSERT dbo.StockBalances (ShopId, GodownId, ProductId, BatchId, Quantity) " +
            "VALUES (@shop, @godown, @product, @batch, @qty);",
            Qty(quantity), Int("@shop", shopId), Int("@godown", godownId), Int("@product", productId), Int("@batch", batchId));
}
