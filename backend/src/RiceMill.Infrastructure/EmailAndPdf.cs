using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Infrastructure;

public class MailKitEmailService(IOptions<SmtpOptions> options, ILogger<MailKitEmailService> log) : IEmailService
{
    private readonly SmtpOptions _o = options.Value;

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(_o.ResendApiKey))
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _o.ResendApiKey);
            var payload = new
            {
                from = $"{_o.FromName} <{_o.FromEmail}>",
                to = new[] { message.To },
                subject = message.Subject,
                html = message.HtmlBody,
                attachments = message.Attachments?.Select(a => new { filename = a.FileName, content = Convert.ToBase64String(a.Content) }).ToArray()
            };
            using var resp = await http.PostAsync("https://api.resend.com/emails",
                new StringContent(System.Text.Json.JsonSerializer.Serialize(payload), System.Text.Encoding.UTF8, "application/json"), ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Resend API failed ({(int)resp.StatusCode}): {body}");
            log.LogInformation("Sent email via Resend to {To} (Subject: {Subject})", message.To, message.Subject);
            return;
        }

        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(_o.FromName, _o.FromEmail));
        mime.To.Add(new MailboxAddress(message.ToName, message.To));
        mime.Subject = message.Subject;
        var builder = new BodyBuilder { HtmlBody = message.HtmlBody };
        if (message.Attachments != null)
        {
            foreach (var a in message.Attachments)
                builder.Attachments.Add(a.FileName, a.Content, ContentType.Parse(a.ContentType));
        }
        mime.Body = builder.ToMessageBody();

        if (string.IsNullOrWhiteSpace(_o.Host))
        {
            var dir = Path.GetFullPath(_o.PickupDirectory);
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.eml");
            await mime.WriteToAsync(file, ct);
            log.LogInformation("SMTP not configured; saved email to {File} (To: {To}, Subject: {Subject})", file, message.To, message.Subject);
            return;
        }

        using var smtp = new SmtpClient();
        var secure = _o.Port == 465 ? SecureSocketOptions.SslOnConnect : (_o.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto);
        await smtp.ConnectAsync(_o.Host, _o.Port, secure, ct);
        if (!string.IsNullOrEmpty(_o.Username))
            await smtp.AuthenticateAsync(_o.Username, _o.Password, ct);
        await smtp.SendAsync(mime, ct);
        await smtp.DisconnectAsync(true, ct);
    }
}

public class QuestPdfService(IFileStorage storage) : IPdfService
{
    static QuestPdfService() => QuestPDF.Settings.License = LicenseType.Community;

    private byte[]? LoadLogo(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        try
        {
            using var s = storage.OpenReadAsync(key).GetAwaiter().GetResult();
            if (s == null) return null;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
        catch { return null; }
    }

    private void Header(ColumnDescriptor col, BusinessInfo biz, string docTitle, string docRef)
    {
        var logo = LoadLogo(biz.LogoKey);
        col.Item().Row(row =>
        {
            if (logo != null) row.ConstantItem(64).PaddingRight(10).Image(logo).FitArea();
            row.RelativeItem().Column(c =>
            {
                c.Item().Text(biz.Name).FontSize(18).Bold().FontColor("#1b4332");
                c.Item().Text(biz.Address).FontSize(9).FontColor("#555");
                c.Item().Text($"Phone: {biz.Phone}  |  Email: {biz.Email}  |  PAN: {biz.Pan}").FontSize(9).FontColor("#555");
            });
            row.ConstantItem(180).AlignRight().Column(c =>
            {
                c.Item().AlignRight().Text(docTitle).FontSize(14).Bold().FontColor("#1b4332");
                c.Item().AlignRight().Text(docRef).FontSize(10).SemiBold();
                c.Item().AlignRight().Text($"Date: {DateTime.UtcNow:yyyy-MM-dd}").FontSize(9).FontColor("#666");
            });
        });
        col.Item().PaddingVertical(8).LineHorizontal(1).LineColor("#1b4332");
    }

    private void OrderItemsTable(ColumnDescriptor col, Order order, bool showPrices)
    {
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(c =>
            {
                c.ConstantColumn(28);
                c.RelativeColumn(3);
                c.RelativeColumn(1.2f);
                c.ConstantColumn(48);
                c.ConstantColumn(60);
                if (showPrices) { c.ConstantColumn(75); c.ConstantColumn(80); }
            });
            t.Header(h =>
            {
                static IContainer Cell(IContainer c) => c.Background("#1b4332").Padding(5);
                h.Cell().Element(Cell).Text("#").FontColor("#fff").FontSize(9).Bold();
                h.Cell().Element(Cell).Text("Item").FontColor("#fff").FontSize(9).Bold();
                h.Cell().Element(Cell).Text("Pack").FontColor("#fff").FontSize(9).Bold();
                h.Cell().Element(Cell).AlignRight().Text("Qty").FontColor("#fff").FontSize(9).Bold();
                h.Cell().Element(Cell).AlignRight().Text("Wt (kg)").FontColor("#fff").FontSize(9).Bold();
                if (showPrices)
                {
                    h.Cell().Element(Cell).AlignRight().Text("Rate").FontColor("#fff").FontSize(9).Bold();
                    h.Cell().Element(Cell).AlignRight().Text("Amount").FontColor("#fff").FontSize(9).Bold();
                }
            });
            var idx = 1;
            foreach (var item in order.Items)
            {
                IContainer Row(IContainer c) => c.BorderBottom(0.5f).BorderColor("#ddd").Padding(5);
                t.Cell().Element(Row).Text(idx++.ToString()).FontSize(9);
                t.Cell().Element(Row).Text(item.ProductName).FontSize(9);
                t.Cell().Element(Row).Text(item.PackLabel).FontSize(9);
                t.Cell().Element(Row).AlignRight().Text(item.Quantity.ToString()).FontSize(9);
                t.Cell().Element(Row).AlignRight().Text($"{item.WeightKg * item.Quantity:0.##}").FontSize(9);
                if (showPrices)
                {
                    t.Cell().Element(Row).AlignRight().Text(item.UnitPrice.ToString("N2")).FontSize(9);
                    t.Cell().Element(Row).AlignRight().Text(item.LineTotal.ToString("N2")).FontSize(9);
                }
            }
        });
    }

    public byte[] Invoice(Order order, User buyer, BusinessInfo biz) => Document.Create(d =>
    {
        d.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.Margin(32);
            p.DefaultTextStyle(x => x.FontSize(10));
            p.Content().Column(col =>
            {
                Header(col, biz, "TAX INVOICE", $"Order: {order.OrderNumber}");
                col.Item().PaddingBottom(10).Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text("Bill To").FontSize(9).Bold().FontColor("#666");
                        c.Item().Text(buyer.BusinessName ?? order.ContactName).Bold();
                        c.Item().Text(order.ContactName);
                        c.Item().Text($"Phone: {order.ContactPhone}");
                        if (!string.IsNullOrEmpty(order.DeliveryAddress)) c.Item().Text(order.DeliveryAddress);
                        if (!string.IsNullOrEmpty(buyer.PanNumber)) c.Item().Text($"PAN: {buyer.PanNumber}");
                    });
                    r.ConstantItem(200).Column(c =>
                    {
                        c.Item().Text($"Status: {order.Status}");
                        c.Item().Text($"Payment Mode: {order.PaymentMode}");
                        c.Item().Text($"Payment Status: {order.PaymentStatus}");
                        c.Item().Text($"Total Weight: {order.TotalWeightKg:0.##} kg");
                        if (order.DueDate != null) c.Item().Text($"Due Date: {order.DueDate:yyyy-MM-dd}");
                    });
                });
                OrderItemsTable(col, order, true);
                col.Item().PaddingTop(10).AlignRight().Width(240).Column(c =>
                {
                    c.Item().Row(r => { r.RelativeItem().Text("Subtotal:"); r.ConstantItem(100).AlignRight().Text(Mapping.Money(order.Subtotal)); });
                    if (order.DiscountTotal > 0)
                        c.Item().Row(r => { r.RelativeItem().Text("Wholesale Discount:"); r.ConstantItem(100).AlignRight().Text("-" + Mapping.Money(order.DiscountTotal)); });
                    c.Item().Row(r => { r.RelativeItem().Text("Delivery:"); r.ConstantItem(100).AlignRight().Text(Mapping.Money(order.DeliveryCharge)); });
                    if (order.TaxAmount > 0)
                        c.Item().Row(r => { r.RelativeItem().Text($"VAT ({biz.VatPercent:0.##}%):"); r.ConstantItem(100).AlignRight().Text(Mapping.Money(order.TaxAmount)); });
                    c.Item().PaddingTop(4).BorderTop(1).BorderColor("#1b4332").Row(r => { r.RelativeItem().Text("Grand Total:").Bold(); r.ConstantItem(100).AlignRight().Text(Mapping.Money(order.Total)).Bold(); });
                    c.Item().Row(r => { r.RelativeItem().Text("Paid:"); r.ConstantItem(100).AlignRight().Text(Mapping.Money(order.PaidAmount)); });
                    c.Item().Row(r => { r.RelativeItem().Text("Balance Due:").SemiBold(); r.ConstantItem(100).AlignRight().Text(Mapping.Money(order.Balance)).SemiBold().FontColor(order.Balance > 0 ? "#b91c1c" : "#166534"); });
                });
                if (order.Dispatch != null)
                {
                    col.Item().PaddingTop(14).Background("#f0fdf4").Padding(8).Column(c =>
                    {
                        c.Item().Text("Dispatch Details").Bold().FontColor("#1b4332");
                        c.Item().Text($"Vehicle: {order.Dispatch.VehicleNumber ?? "-"} ({order.Dispatch.VehicleType ?? "-"})   |   Driver: {order.Dispatch.DriverName ?? "-"}   |   Phone: {order.Dispatch.DriverPhone ?? "-"}");
                        c.Item().Text($"Gate Pass: {order.Dispatch.GatePassNumber ?? "-"}   |   Dispatched: {order.Dispatch.DispatchedAt:yyyy-MM-dd HH:mm} UTC");
                    });
                }
            });
            p.Footer().AlignCenter().Text($"Thank you for ordering from {biz.Name}").FontSize(8).FontColor("#777");
        });
    }).GeneratePdf();

    public byte[] DeliveryChallan(Order order, User buyer, BusinessInfo biz) => Document.Create(d =>
    {
        d.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.Margin(32);
            p.Content().Column(col =>
            {
                Header(col, biz, "DELIVERY CHALLAN", $"Order: {order.OrderNumber}");
                col.Item().PaddingBottom(8).Text($"Deliver To: {order.ContactName} ({order.ContactPhone}) — {order.DeliveryAddress ?? "Pickup"}").FontSize(10);
                if (order.Dispatch != null)
                {
                    col.Item().PaddingBottom(8).Text($"Vehicle: {order.Dispatch.VehicleNumber ?? "-"}  |  Driver: {order.Dispatch.DriverName ?? "-"} ({order.Dispatch.DriverPhone ?? "-"})  |  Gate Pass: {order.Dispatch.GatePassNumber ?? "-"}").FontSize(10).SemiBold();
                }
                OrderItemsTable(col, order, false);
                col.Item().PaddingTop(10).Text($"Total Weight: {order.TotalWeightKg:0.##} kg").Bold();
                col.Item().PaddingTop(40).Row(r =>
                {
                    r.RelativeItem().Text("Prepared By: ____________________");
                    r.RelativeItem().Text("Driver Signature: ____________________");
                    r.RelativeItem().AlignRight().Text("Receiver Signature: ____________________");
                });
            });
        });
    }).GeneratePdf();

    public byte[] GatePass(Order order, User buyer, BusinessInfo biz) => DeliveryChallan(order, buyer, biz);

    public byte[] PaymentReceipt(Payment payment, User buyer, Order? order, BusinessInfo biz) => Document.Create(d =>
    {
        d.Page(p =>
        {
            p.Size(PageSizes.A5.Landscape());
            p.Margin(24);
            p.Content().Column(col =>
            {
                Header(col, biz, "PAYMENT RECEIPT", $"Receipt: {payment.ReceiptNumber}");
                col.Item().Text($"Received from: {buyer.FullName} ({buyer.Email})").FontSize(11).Bold();
                col.Item().PaddingTop(6).Text($"Amount: {Mapping.Money(payment.Amount)}").FontSize(14).Bold().FontColor("#1b4332");
                col.Item().PaddingTop(4).Text($"Method: {payment.Method}   |   Date: {payment.CompletedAt ?? payment.CreatedAt:yyyy-MM-dd HH:mm} UTC");
                if (order != null) col.Item().Text($"Order: {order.OrderNumber}");
                if (!string.IsNullOrEmpty(payment.EsewaRefId)) col.Item().Text($"eSewa Ref: {payment.EsewaRefId}");
                if (!string.IsNullOrEmpty(payment.Reference)) col.Item().Text($"Reference: {payment.Reference}");
                if (!string.IsNullOrEmpty(payment.Note)) col.Item().Text($"Note: {payment.Note}");
                col.Item().PaddingTop(18).Text($"Current Khata Balance: {Mapping.Money(buyer.LedgerBalance)}").SemiBold();
            });
        });
    }).GeneratePdf();

    public byte[] LedgerStatement(User buyer, IReadOnlyList<LedgerEntry> entries, LedgerSummaryDto summary, BusinessInfo biz) => Document.Create(d =>
    {
        d.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.Margin(32);
            p.Content().Column(col =>
            {
                Header(col, biz, "KHATA STATEMENT", buyer.FullName);
                col.Item().PaddingBottom(8).Text($"Customer: {buyer.FullName} ({buyer.Email}, {buyer.Phone ?? "-"})");
                col.Item().PaddingBottom(10).Row(r =>
                {
                    r.RelativeItem().Text($"Total Purchased: {Mapping.Money(summary.TotalPurchased)}").SemiBold();
                    r.RelativeItem().Text($"Total Paid: {Mapping.Money(summary.TotalPaid)}").SemiBold();
                    r.RelativeItem().AlignRight().Text($"Due Balance: {Mapping.Money(summary.Balance)}").Bold().FontColor(summary.Balance > 0 ? "#b91c1c" : "#166534");
                });
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c => { c.ConstantColumn(80); c.RelativeColumn(3); c.ConstantColumn(75); c.ConstantColumn(75); c.ConstantColumn(85); });
                    t.Header(h =>
                    {
                        static IContainer Cell(IContainer c) => c.Background("#1b4332").Padding(5);
                        h.Cell().Element(Cell).Text("Date").FontColor("#fff").FontSize(9).Bold();
                        h.Cell().Element(Cell).Text("Description").FontColor("#fff").FontSize(9).Bold();
                        h.Cell().Element(Cell).AlignRight().Text("Debit").FontColor("#fff").FontSize(9).Bold();
                        h.Cell().Element(Cell).AlignRight().Text("Credit").FontColor("#fff").FontSize(9).Bold();
                        h.Cell().Element(Cell).AlignRight().Text("Balance").FontColor("#fff").FontSize(9).Bold();
                    });
                    foreach (var e in entries)
                    {
                        IContainer Row(IContainer c) => c.BorderBottom(0.5f).BorderColor("#ddd").Padding(4);
                        t.Cell().Element(Row).Text(e.CreatedAt.ToString("yyyy-MM-dd")).FontSize(8.5f);
                        t.Cell().Element(Row).Text(e.Description).FontSize(8.5f);
                        t.Cell().Element(Row).AlignRight().Text(e.Type == LedgerEntryType.Debit ? e.Amount.ToString("N2") : "").FontSize(8.5f);
                        t.Cell().Element(Row).AlignRight().Text(e.Type == LedgerEntryType.Credit ? e.Amount.ToString("N2") : "").FontSize(8.5f);
                        t.Cell().Element(Row).AlignRight().Text(e.BalanceAfter.ToString("N2")).FontSize(8.5f);
                    }
                });
            });
        });
    }).GeneratePdf();
}
