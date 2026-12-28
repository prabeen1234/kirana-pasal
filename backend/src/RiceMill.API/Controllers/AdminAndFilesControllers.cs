using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RiceMill.Application.Common;
using RiceMill.Application.Services;
using RiceMill.Domain;

namespace RiceMill.API.Controllers;

[ApiController, Route("api/files")]
public class FilesController(FileService files) : ControllerBase
{
    [HttpGet("public/{id:guid}")]
    public async Task<IActionResult> GetPublic(Guid id, CancellationToken ct)
    {
        var (f, stream) = await files.OpenAsync(id, true, ct);
        return File(stream, f.ContentType, f.OriginalName);
    }

    [HttpGet("{id:guid}"), Authorize]
    public async Task<IActionResult> GetPrivate(Guid id, CancellationToken ct)
    {
        var (f, stream) = await files.OpenAsync(id, false, ct);
        return File(stream, f.ContentType, f.OriginalName);
    }

    [HttpPost("upload"), Authorize]
    public async Task<ActionResult<FileDto>> Upload(IFormFile file, [FromForm] FileCategory category, [FromForm] Guid? orderId,
        [FromForm] Guid? paymentId, [FromForm] string? note, CancellationToken ct)
    {
        if (category is FileCategory.Logo or FileCategory.ProductImage && !User.IsInRole("Admin"))
            return Forbid();
        await using var s = file.OpenReadStream();
        var stored = await files.UploadAsync(s, file.FileName, file.ContentType, file.Length, category, orderId, paymentId, note, ct);
        return Ok(stored.ToDto());
    }
}

[ApiController, Route("api/admin"), Authorize(Roles = "Admin")]
public class AdminController(
    AnalyticsService analytics, CatalogService catalog, OrderService orders, PaymentService payments,
    LedgerService ledger, UserAdminService users, AuditService audit, SettingsService settings,
    FileService files, AccountService account, IPdfService pdf,
    IValidator<ProductUpsertRequest> prodVal, IValidator<RestockRequest> stockVal,
    IValidator<ManualPaymentRequest> payVal, IValidator<LedgerAdjustmentRequest> adjVal,
    IValidator<CreditSettingsRequest> creditVal) : ControllerBase
{
    [HttpGet("analytics")]
    public async Task<ActionResult<AnalyticsDto>> Analytics(CancellationToken ct) => Ok(await analytics.GetAsync(ct));

    // Products & Stock
    [HttpGet("products")]
    public async Task<ActionResult<List<ProductDto>>> Products([FromQuery] string? search, CancellationToken ct)
        => Ok(await catalog.ListAsync(true, search, ct));

    [HttpPost("products")]
    public async Task<ActionResult<ProductDto>> CreateProduct(ProductUpsertRequest r, CancellationToken ct)
    {
        await prodVal.ValidateAndThrowAsync(r, ct);
        return Ok(await catalog.CreateAsync(r, ct));
    }

    [HttpPut("products/{id:guid}")]
    public async Task<ActionResult<ProductDto>> UpdateProduct(Guid id, ProductUpsertRequest r, CancellationToken ct)
    {
        await prodVal.ValidateAndThrowAsync(r, ct);
        return Ok(await catalog.UpdateAsync(id, r, ct));
    }

    [HttpDelete("products/{id:guid}")]
    public async Task<IActionResult> DeactivateProduct(Guid id, CancellationToken ct)
    {
        await catalog.DeactivateAsync(id, ct);
        return NoContent();
    }

    [HttpPost("products/{id:guid}/image")]
    public async Task<ActionResult<ProductDto>> UploadProductImage(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var s = file.OpenReadStream();
        var stored = await files.UploadAsync(s, file.FileName, file.ContentType, file.Length, FileCategory.ProductImage, ct: ct);
        return Ok(await catalog.SetImageAsync(id, stored.ToDto().Url, ct));
    }

    [HttpPost("products/{id:guid}/restock")]
    public async Task<ActionResult<ProductDto>> Restock(Guid id, RestockRequest r, CancellationToken ct)
    {
        await stockVal.ValidateAndThrowAsync(r, ct);
        return Ok(await catalog.RestockAsync(id, r, ct));
    }

    [HttpGet("products/{id:guid}/movements")]
    public async Task<ActionResult<List<StockMovementDto>>> Movements(Guid id, CancellationToken ct)
        => Ok(await catalog.MovementsAsync(id, ct));

    // Orders & Dispatch
    [HttpGet("orders")]
    public async Task<ActionResult<PagedResult<OrderDto>>> Orders([FromQuery] OrderQuery q, CancellationToken ct)
        => Ok(await orders.QueryAsync(q, ct));

    [HttpGet("orders/{id:guid}")]
    public async Task<ActionResult<OrderDto>> Order(Guid id, CancellationToken ct)
        => Ok(await orders.GetAsync(id, null, ct));

    [HttpPut("orders/{id:guid}/status")]
    public async Task<ActionResult<OrderDto>> UpdateStatus(Guid id, UpdateOrderStatusRequest r, CancellationToken ct)
        => Ok(await orders.UpdateStatusAsync(id, r, ct));

    [HttpPost("orders/{id:guid}/dispatch")]
    public async Task<ActionResult<OrderDto>> Dispatch(Guid id, DispatchRequest r, CancellationToken ct)
        => Ok(await orders.AssignDispatchAsync(id, r, ct));

    [HttpPost("orders/{id:guid}/collect-cash")]
    public async Task<ActionResult<PaymentDto>> CollectCash(Guid id, CollectCashRequest r, CancellationToken ct)
        => Ok(await payments.CollectCashAsync(id, r, ct));

    [HttpGet("orders/{id:guid}/gate-pass")]
    public async Task<IActionResult> GatePass(Guid id, CancellationToken ct)
    {
        var o = await orders.LoadAsync(id, ct);
        var bytes = pdf.GatePass(o, o.User!, await settings.GetBusinessInfoAsync(ct));
        return File(bytes, "application/pdf", $"GatePass-{o.OrderNumber}.pdf");
    }

    // Payments & Ledger
    [HttpGet("payments")]
    public async Task<ActionResult<PagedResult<PaymentDto>>> Payments([FromQuery] string? search, [FromQuery] PaymentMethod? method,
        [FromQuery] PaymentTxnStatus? status, [FromQuery] Guid? userId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default)
        => Ok(await payments.QueryAsync(search, method, status, userId, page, pageSize, ct));

    [HttpPost("payments/manual")]
    public async Task<ActionResult<PaymentDto>> RecordManualPayment(ManualPaymentRequest r, CancellationToken ct)
    {
        await payVal.ValidateAndThrowAsync(r, ct);
        return Ok(await payments.RecordManualAsync(r, ct));
    }

    [HttpGet("ledger/clients")]
    public async Task<ActionResult<PagedResult<LedgerSummaryDto>>> LedgerClients([FromQuery] string? search, [FromQuery] bool onlyDue = false,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default)
        => Ok(await ledger.ClientsAsync(search, onlyDue, page, pageSize, ct));

    [HttpGet("ledger/clients/{userId:guid}")]
    public async Task<ActionResult<LedgerSummaryDto>> ClientSummary(Guid userId, CancellationToken ct)
        => Ok(await ledger.SummaryAsync(userId, ct));

    [HttpGet("ledger/clients/{userId:guid}/entries")]
    public async Task<ActionResult<PagedResult<LedgerEntryDto>>> ClientEntries(Guid userId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
        => Ok(await ledger.EntriesAsync(userId, page, pageSize, ct));

    [HttpPut("ledger/clients/{userId:guid}/credit")]
    public async Task<ActionResult<LedgerSummaryDto>> UpdateCredit(Guid userId, CreditSettingsRequest r, CancellationToken ct)
    {
        await creditVal.ValidateAndThrowAsync(r, ct);
        return Ok(await ledger.UpdateCreditAsync(userId, r, ct));
    }

    [HttpPost("ledger/adjust")]
    public async Task<ActionResult<LedgerSummaryDto>> AdjustLedger(LedgerAdjustmentRequest r, CancellationToken ct)
    {
        await adjVal.ValidateAndThrowAsync(r, ct);
        return Ok(await ledger.AdjustAsync(r, ct));
    }

    [HttpGet("ledger/clients/{userId:guid}/pdf")]
    public async Task<IActionResult> ClientPdf(Guid userId, CancellationToken ct)
    {
        var buyer = await account.GetAsync(userId, ct);
        var entries = await ledger.AllEntriesAsync(userId, ct);
        var summary = await ledger.SummaryAsync(userId, ct);
        return File(pdf.LedgerStatement(buyer, entries, summary, await settings.GetBusinessInfoAsync(ct)), "application/pdf", $"Khata-{buyer.FullName}.pdf");
    }

    [HttpGet("ledger/clients/{userId:guid}/csv")]
    public async Task<IActionResult> ClientCsv(Guid userId, CancellationToken ct)
        => File(System.Text.Encoding.UTF8.GetBytes(await ledger.StatementCsvAsync(userId, ct)), "text/csv", "Khata.csv");

    // Users & Audit & Settings
    [HttpGet("users")]
    public async Task<ActionResult<PagedResult<UserDto>>> Users([FromQuery] string? search, [FromQuery] UserRole? role,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default)
        => Ok(await users.ListAsync(search, role, page, pageSize, ct));

    [HttpPut("users/{id:guid}/blocked")]
    public async Task<ActionResult<UserDto>> SetBlocked(Guid id, SetBlockedRequest r, CancellationToken ct)
        => Ok(await users.SetBlockedAsync(id, r.Blocked, ct));

    [HttpPut("users/{id:guid}/role")]
    public async Task<ActionResult<UserDto>> SetRole(Guid id, SetRoleRequest r, CancellationToken ct)
        => Ok(await users.SetRoleAsync(id, r, ct));

    [HttpGet("audit-logs")]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> AuditLogs([FromQuery] string? search, [FromQuery] string? entityType,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
        => Ok(await audit.QueryAsync(search, entityType, page, pageSize, ct));

    [HttpGet("settings")]
    public async Task<ActionResult<Dictionary<string, string>>> Settings(CancellationToken ct)
        => Ok(await settings.GetAllAsync(ct));

    [HttpPut("settings")]
    public async Task<ActionResult<Dictionary<string, string>>> UpdateSettings(Dictionary<string, string> values, CancellationToken ct)
        => Ok(await settings.UpdateAsync(values, ct));

    [HttpPost("settings/logo")]
    public async Task<ActionResult<Dictionary<string, string>>> UploadLogo(IFormFile file, CancellationToken ct)
    {
        await using var s = file.OpenReadStream();
        var stored = await files.UploadAsync(s, file.FileName, file.ContentType, file.Length, FileCategory.Logo, ct: ct);
        return Ok(await settings.UpdateAsync(new Dictionary<string, string> { ["LogoFileId"] = stored.Id.ToString() }, ct));
    }
}
