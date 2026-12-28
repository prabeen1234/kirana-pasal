using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RiceMill.Application.Common;
using RiceMill.Application.Services;
using RiceMill.Domain;

namespace RiceMill.API.Controllers;

[ApiController, Route("api/catalog")]
public class CatalogController(CatalogService catalog, SettingsService settings) : ControllerBase
{
    [HttpGet("products")]
    public async Task<ActionResult<List<ProductDto>>> Products([FromQuery] string? search, CancellationToken ct)
        => Ok(await catalog.ListAsync(false, search, ct));

    [HttpGet("products/{idOrSlug}")]
    public async Task<ActionResult<ProductDto>> Product(string idOrSlug, CancellationToken ct)
        => Ok(await catalog.GetAsync(idOrSlug, false, ct));

    [HttpGet("settings")]
    public async Task<ActionResult<Dictionary<string, string>>> PublicSettings(CancellationToken ct)
        => Ok(await settings.GetAllAsync(ct));
}

[ApiController, Route("api/orders"), Authorize]
public class OrdersController(OrderService orders, IPdfService pdf, SettingsService settings, ICurrentUser current,
    IValidator<CreateOrderRequest> createVal) : ControllerBase
{
    private Guid UserId => current.UserId ?? throw new UnauthorizedException("Sign in required.");

    [HttpPost("quote")]
    public async Task<ActionResult<QuoteDto>> Quote(PriceQuoteRequest r, CancellationToken ct)
        => Ok(await orders.QuoteAsync(r, ct));

    [HttpPost]
    public async Task<ActionResult<OrderDto>> Create(CreateOrderRequest r, CancellationToken ct)
    {
        await createVal.ValidateAndThrowAsync(r, ct);
        return Ok(await orders.CreateAsync(UserId, r, ct));
    }

    [HttpGet("mine")]
    public async Task<ActionResult<List<OrderDto>>> Mine([FromQuery] string? tab, CancellationToken ct)
        => Ok(await orders.MineAsync(UserId, tab, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrderDto>> Get(Guid id, CancellationToken ct)
        => Ok(await orders.GetAsync(id, current.IsAdmin ? null : UserId, ct));

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<OrderDto>> Cancel(Guid id, CancelOrderRequest r, CancellationToken ct)
        => Ok(await orders.CancelAsync(id, r.Reason, current.IsAdmin, ct));

    [HttpGet("{id:guid}/invoice")]
    public async Task<IActionResult> Invoice(Guid id, CancellationToken ct)
    {
        var o = await orders.LoadAsync(id, ct);
        if (!current.IsAdmin && o.UserId != UserId) return NotFound();
        var bytes = pdf.Invoice(o, o.User!, await settings.GetBusinessInfoAsync(ct));
        return File(bytes, "application/pdf", $"Invoice-{o.OrderNumber}.pdf");
    }

    [HttpGet("{id:guid}/challan")]
    public async Task<IActionResult> Challan(Guid id, CancellationToken ct)
    {
        var o = await orders.LoadAsync(id, ct);
        if (!current.IsAdmin && o.UserId != UserId) return NotFound();
        var bytes = pdf.DeliveryChallan(o, o.User!, await settings.GetBusinessInfoAsync(ct));
        return File(bytes, "application/pdf", $"Challan-{o.OrderNumber}.pdf");
    }
}

[ApiController, Route("api/payments"), EnableRateLimiting("payment")]
public class PaymentsController(PaymentService payments, IPdfService pdf, OrderService orders, SettingsService settings, ICurrentUser current) : ControllerBase
{
    private Guid UserId => current.UserId ?? throw new UnauthorizedException("Sign in required.");

    [HttpPost("esewa/initiate"), Authorize]
    public async Task<ActionResult<EsewaFormData>> InitiateEsewa(InitiateEsewaRequest r, CancellationToken ct)
        => Ok(await payments.InitiateEsewaAsync(UserId, r, ct));

    [HttpPost("esewa/verify")]
    public async Task<ActionResult<PaymentResultDto>> VerifyEsewa(EsewaVerifyRequest r, CancellationToken ct)
        => Ok(await payments.VerifyCallbackAsync(r.Data, ct));

    [HttpPost("esewa/failure")]
    public async Task<ActionResult<PaymentResultDto>> EsewaFailure(EsewaFailureRequest r, CancellationToken ct)
        => Ok(await payments.FailureCallbackAsync(r.TransactionUuid, ct));

    [HttpGet("mine"), Authorize]
    public async Task<ActionResult<List<PaymentDto>>> Mine(CancellationToken ct)
        => Ok(await payments.MineAsync(UserId, ct));

    [HttpGet("{id:guid}/receipt"), Authorize]
    public async Task<IActionResult> Receipt(Guid id, CancellationToken ct)
    {
        var p = await payments.GetEntityAsync(id, current.IsAdmin ? null : UserId, ct);
        var order = p.OrderId != null ? await orders.LoadAsync(p.OrderId.Value, ct) : null;
        var bytes = pdf.PaymentReceipt(p, p.User!, order, await settings.GetBusinessInfoAsync(ct));
        return File(bytes, "application/pdf", $"Receipt-{p.ReceiptNumber}.pdf");
    }
}

[ApiController, Route("api/ledger"), Authorize]
public class LedgerController(LedgerService ledger, AccountService account, IPdfService pdf, SettingsService settings, ICurrentUser current) : ControllerBase
{
    private Guid UserId => current.UserId ?? throw new UnauthorizedException("Sign in required.");

    [HttpGet("summary")]
    public async Task<ActionResult<LedgerSummaryDto>> Summary(CancellationToken ct)
        => Ok(await ledger.SummaryAsync(UserId, ct));

    [HttpGet("entries")]
    public async Task<ActionResult<PagedResult<LedgerEntryDto>>> Entries([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
        => Ok(await ledger.EntriesAsync(UserId, page, pageSize, ct));

    [HttpGet("statement/pdf")]
    public async Task<IActionResult> Pdf(CancellationToken ct)
    {
        var buyer = await account.GetAsync(UserId, ct);
        var entries = await ledger.AllEntriesAsync(UserId, ct);
        var summary = await ledger.SummaryAsync(UserId, ct);
        var bytes = pdf.LedgerStatement(buyer, entries, summary, await settings.GetBusinessInfoAsync(ct));
        return File(bytes, "application/pdf", "Khata-Statement.pdf");
    }

    [HttpGet("statement/csv")]
    public async Task<IActionResult> Csv(CancellationToken ct)
        => File(System.Text.Encoding.UTF8.GetBytes(await ledger.StatementCsvAsync(UserId, ct)), "text/csv", "Khata-Statement.csv");
}
