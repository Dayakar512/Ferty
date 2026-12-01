using FertErp.Application;
using FertErp.Infrastructure;
using FertErp.Infrastructure.Services;
using FertErp.Web.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FertErp.Web.Controllers;

/// <summary>JSON API used by the billing screen, and the starting point for a later mobile app.</summary>
[ApiController, Route("api/lookup"), Can(Perm.Sale)]
public class LookupController(FertDbContext db, StockService stock, PostingContext posting, WebCurrentUser user) : ControllerBase
{
    [HttpGet("products")]
    public async Task<IActionResult> Products(string q)
    {
        var term = (q ?? "").Trim();
        if (term.Length < 1) return Ok(Array.Empty<object>());
        var exact = await db.Products.AsNoTracking().Where(p => p.IsActive && (p.Barcode == term || p.Code == term)).ToListAsync();
        var list = exact.Count > 0 ? exact
            : await db.Products.AsNoTracking().Where(p => p.IsActive && p.Name.Contains(term)).OrderBy(p => p.Name).Take(15).ToListAsync();
        return Ok(list.Select(p => new { p.Id, p.Code, p.Name, p.BaseUnit, subsidised = p.IsSubsidised, exact = exact.Count == 1 }));
    }

    /// <summary>Batches in first-expiry-first-out order, with the price ceiling for each.</summary>
    [HttpGet("sell/{productId:int}")]
    public async Task<IActionResult> Sell(int productId)
    {
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId);
        if (product is null) return NotFound();
        var today = posting.Today;
        var prices = await db.PriceHistory.AsNoTracking().Where(x => x.ProductId == productId).ToListAsync();
        var price = EffectiveDated.On(prices, today, x => x.EffectiveFrom);
        if (price is null) return BadRequest(new { error = $"{product.Name}: no price is set." });
        var rates = await db.TaxRates.AsNoTracking().Where(x => x.ProductId == productId).ToListAsync();
        var available = await stock.SellableAsync(user.ActiveShop.Id, productId);
        var ids = available.Select(a => a.BatchId).ToList();
        var mrps = await db.Batches.AsNoTracking().Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Mrp);
        var units = await db.UnitConversions.AsNoTracking().Where(u => u.ProductId == productId).ToListAsync();
        return Ok(new
        {
            product.Id, product.Name, product.BaseUnit, subsidised = product.IsSubsidised, loose = product.AllowLooseSale,
            taxRate = EffectiveDated.On(rates, today, x => x.EffectiveFrom)?.RatePercent,
            units = new[] { new { name = product.BaseUnit, perBase = 1m } }.Concat(units.Select(u => new { name = u.UnitName, perBase = u.UnitsPerBase })),
            batches = available.Select(a =>
            {
                var max = PriceRules.MaxBasePrice(price, mrps[a.BatchId]);
                return new { a.BatchId, a.GodownId, a.BatchNo, expiry = a.ExpiryDate, a.Available, maxPrice = max, price = Math.Min(price.SellingRate, max) };
            })
        });
    }

    [HttpGet("farmers")]
    public async Task<IActionResult> Farmers(string q)
    {
        var term = (q ?? "").Trim();
        if (term.Length < 2) return Ok(Array.Empty<object>());
        var list = await db.Farmers.AsNoTracking().Where(f => f.IsActive && (f.Mobile.StartsWith(term) || f.Name.StartsWith(term) || f.Village.StartsWith(term)))
            .OrderBy(f => f.Name).Take(15).ToListAsync();
        var showPii = user.Has(Perm.ViewPii);
        return Ok(list.Select(f => new { f.Id, f.Name, f.Village, mobile = showPii ? f.Mobile : Privacy.MaskMobile(f.Mobile) }));
    }

    [HttpGet("farmers/{id:int}")]
    public async Task<IActionResult> Farmer(int id)
    {
        var farmer = await db.Farmers.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);
        if (farmer is null) return NotFound();
        var open = await posting.OpenItemsAsync(id);
        var shopId = user.ActiveShop.Id;
        var now = posting.Now;
        var bookings = await db.FertilizerBookings.AsNoTracking()
            .Where(b => b.ShopId == shopId && b.FarmerId == id && b.SalesInvoiceId == null && b.ExpiresAtUtc > now).ToListAsync();
        return Ok(new
        {
            farmer.Id, farmer.Name, farmer.Village, farmer.CreditLimit, balance = await posting.FarmerBalanceAsync(id),
            overdue = open.Where(o => o.Due < posting.Today).Sum(o => o.Open),
            bookings = bookings.Select(b => new { b.BookingRef, expires = IndiaTime.Local(b.ExpiresAtUtc).ToString("dd-MM HH:mm") })
        });
    }
}
