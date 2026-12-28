using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Application.Services;

public class AuditService(IAppDbContext db, ICurrentUser current)
{
    /// <summary>Adds an audit row to the change tracker (saved with the caller's SaveChanges).</summary>
    public void Record(string action, string entityType, string? entityId, object? details = null)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorId = current.UserId,
            ActorEmail = current.Email,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details == null ? null : JsonSerializer.Serialize(details),
            IpAddress = current.IpAddress
        });
    }

    public async Task<PagedResult<AuditLogDto>> QueryAsync(string? search, string? entityType, int page, int pageSize, CancellationToken ct)
    {
        var q = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(entityType)) q = q.Where(a => a.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = $"%{search.Trim()}%";
            q = q.Where(a => EF.Functions.ILike(a.Action, s) || EF.Functions.ILike(a.ActorEmail ?? "", s) || EF.Functions.ILike(a.EntityId ?? "", s) || EF.Functions.ILike(a.Details ?? "", s));
        }
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(a => a.CreatedAt).Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<AuditLogDto>(items.Select(a => a.ToDto()).ToList(), total, page, pageSize);
    }
}

public class SettingsService(IAppDbContext db, AuditService audit, IOptions<AppOptions> app)
{
    public static readonly Dictionary<string, string> Defaults = new()
    {
        ["BusinessName"] = "Annapurna Rice Mill",
        ["BusinessNameNepali"] = "अन्नपूर्ण राइस मिल",
        ["Tagline"] = "Fresh from the mill — retail 1 kg packs to wholesale quintals",
        ["Address"] = "Butwal-11, Rupandehi, Lumbini, Nepal",
        ["Phone"] = "+977-71-000000",
        ["Email"] = "info@ricemill.local",
        ["PanNumber"] = "000000000",
        ["LogoFileId"] = "",
        ["VatPercent"] = "0",
        ["DeliveryChargeFlat"] = "100",
        ["FreeDeliveryAboveKg"] = "50",
        ["BulkThresholdKg"] = "100",
        ["CurrencySymbol"] = "Rs."
    };

    public async Task<Dictionary<string, string>> GetAllAsync(CancellationToken ct = default)
    {
        var rows = await db.Settings.AsNoTracking().ToListAsync(ct);
        var dict = new Dictionary<string, string>(Defaults);
        foreach (var r in rows) dict[r.Key] = r.Value;
        dict["LogoUrl"] = string.IsNullOrEmpty(dict["LogoFileId"]) ? "" : $"/api/files/public/{dict["LogoFileId"]}";
        return dict;
    }

    public async Task<decimal> GetDecimalAsync(string key, CancellationToken ct = default)
    {
        var all = await GetAllAsync(ct);
        return decimal.TryParse(all.GetValueOrDefault(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    public async Task<BusinessInfo> GetBusinessInfoAsync(CancellationToken ct = default)
    {
        var s = await GetAllAsync(ct);
        string? logoKey = null;
        if (Guid.TryParse(s["LogoFileId"], out var logoId))
            logoKey = await db.Files.Where(f => f.Id == logoId).Select(f => f.StorageKey).FirstOrDefaultAsync(ct);
        decimal.TryParse(s["VatPercent"], NumberStyles.Number, CultureInfo.InvariantCulture, out var vat);
        return new BusinessInfo(s["BusinessName"], s["Address"], s["Phone"], s["Email"], s["PanNumber"], logoKey, vat, app.Value.FrontendUrl);
    }

    public async Task<Dictionary<string, string>> UpdateAsync(Dictionary<string, string> values, CancellationToken ct = default)
    {
        foreach (var (key, value) in values)
        {
            if (!Defaults.ContainsKey(key)) continue;
            var v = (value ?? "").Trim();
            if (v.Length > 500) throw new AppException($"Setting {key} is too long.");
            if (key is "VatPercent" or "DeliveryChargeFlat" or "FreeDeliveryAboveKg" or "BulkThresholdKg" &&
                (!decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) || d < 0))
                throw new AppException($"Setting {key} must be a non-negative number.");
            var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
            var old = row?.Value;
            if (row == null) db.Settings.Add(new SiteSetting { Key = key, Value = v }); else row.Value = v;
            if (old != v) audit.Record("SettingChanged", "Setting", key, new { old, @new = v });
        }
        await db.SaveChangesAsync(ct);
        return await GetAllAsync(ct);
    }
}
