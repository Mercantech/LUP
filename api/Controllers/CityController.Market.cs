using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts.City;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Controllers;

public sealed partial class CityController
{
    [HttpGet("market")]
    public async Task<IActionResult> Market(CancellationToken ct, [FromQuery] int offset = 0)
    {
        if (Subject is not Guid sub) return Unauthorized();
        if (offset < 0) return Invalid("Ugyldig side.");
        var mine = await MyId(sub, ct);
        var rows = await (from lot in db.CityLots.AsNoTracking()
            where lot.ClosedAtUtc == null
            join seller in Directory() on lot.SellerId equals seller.Id
            orderby lot.SellerId == mine descending, lot.CreatedAtUtc descending, lot.Id
            select new { Lot = lot, seller.Name }).Skip(offset).Take(100).ToListAsync(ct);
        return Ok(rows.Select(row => new CityListing(row.Lot.Id, row.Lot.SellerId,
            Display(row.Name, row.Lot.SellerId), row.Lot.ItemId, row.Lot.Quantity,
            row.Lot.Price, row.Lot.SellerId == mine, new DateTimeOffset(row.Lot.CreatedAtUtc, TimeSpan.Zero))).ToArray());
    }

    private async Task<IActionResult?> MarketChange(CityMarketRequest command, Guid mine, CityState buyer,
        CityProfile? seller, DateTimeOffset now, CancellationToken ct)
    {
        if (command.Kind == "list")
        {
            var id = command.ItemId;
            if (!CityRules.IsItem(id) || command.Quantity is < 1 or > CityLimits.MaxLot ||
                command.Price is < 1 or > CityLimits.MaxPrice)
                return Invalid("Vælg en gyldig vare, mængde og samlet pris.");
            if (buyer.Inventory[id] < command.Quantity) return Invalid("Du har ikke nok varer på lager.");
            if (await db.CityLots.CountAsync(l => l.SellerId == mine && l.ClosedAtUtc == null, ct) >= CityLimits.MaxListings)
                return Invalid($"Du kan højst have {CityLimits.MaxListings} åbne opslag.");
            buyer.Inventory[id] -= command.Quantity;
            buyer.Reserved[id] += command.Quantity;
            db.CityLots.Add(new CityLot
            {
                Id = Guid.NewGuid(), SellerId = mine, ItemId = id, Quantity = command.Quantity,
                Price = command.Price, CreatedAtUtc = now.UtcDateTime
            });
            return null;
        }
        if (command.Kind is not ("buy" or "cancel") || command.ListingId == Guid.Empty)
            return Invalid("Vælg et gyldigt opslag.");

        // The seller's city lock protects this reread from a competing purchase or cancellation.
        var lot = await db.CityLots.SingleOrDefaultAsync(l => l.Id == command.ListingId && l.ClosedAtUtc == null, ct);
        if (lot is null) return Conflict(new CityError("lot_closed", "Partiet er ikke længere til salg."));
        if (command.Kind == "cancel")
        {
            if (lot.SellerId != mine)
                return StatusCode(403, new CityError("not_seller", "Du kan kun trække dine egne opslag tilbage."));
            if (buyer.Reserved[lot.ItemId] < lot.Quantity) return Invalid("Varerne er ikke reserveret.");
            buyer.Reserved[lot.ItemId] -= lot.Quantity;
            buyer.Inventory[lot.ItemId] += lot.Quantity;
        }
        else
        {
            if (mine == lot.SellerId) return Invalid("Du kan ikke købe dine egne varer.");
            if (seller?.Id != lot.SellerId || command.Price != lot.Price)
                return Conflict(new CityError("lot_changed", "Kontrollér opslaget og prisen igen."));
            if (buyer.Coins < lot.Price) return Invalid("Du har ikke bymønter nok.");
            if (!CityRules.CanReceive(buyer, lot.ItemId, lot.Quantity))
                return Invalid("Dit lager kan ikke modtage hele partiet.");
            var vendor = Read(seller, now);
            if (vendor.Reserved[lot.ItemId] < lot.Quantity || vendor.Coins > long.MaxValue - lot.Price)
                return Invalid("Sælgeren kan ikke gennemføre handlen.");
            vendor.Reserved[lot.ItemId] -= lot.Quantity;
            vendor.Coins += lot.Price;
            buyer.Inventory[lot.ItemId] += lot.Quantity;
            buyer.Coins -= lot.Price;
            lot.BuyerId = mine;
            Write(seller, vendor);
        }
        lot.ClosedAtUtc = now.UtcDateTime;
        return null;
    }
}
