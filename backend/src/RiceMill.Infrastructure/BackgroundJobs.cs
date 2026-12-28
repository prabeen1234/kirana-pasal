using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RiceMill.Application.Common;
using RiceMill.Application.Services;
using RiceMill.Domain;

namespace RiceMill.Infrastructure;

public class HangfireBackgroundJobs(IBackgroundJobClient client) : IBackgroundJobs
{
    public void SendOtpEmail(string email, string name, string code, OtpPurpose purpose, int minutes)
        => client.Enqueue<EmailJobRunner>(j => j.SendOtpAsync(email, name, code, purpose, minutes));
    public void SendOrderPlacedEmail(Guid orderId)
        => client.Enqueue<EmailJobRunner>(j => j.SendOrderEmailAsync(orderId, "Order Received"));
    public void SendOrderConfirmationEmail(Guid orderId)
        => client.Enqueue<EmailJobRunner>(j => j.SendOrderEmailAsync(orderId, "Order Confirmed"));
    public void SendDispatchEmail(Guid orderId)
        => client.Enqueue<EmailJobRunner>(j => j.SendDispatchEmailAsync(orderId));
    public void SendPaymentReceiptEmail(Guid paymentId)
        => client.Enqueue<EmailJobRunner>(j => j.SendPaymentReceiptEmailAsync(paymentId));
    public void SendPaymentFailedEmail(Guid paymentId)
        => client.Enqueue<EmailJobRunner>(j => j.SendPaymentFailedEmailAsync(paymentId));
    public void SendOrderCancelledEmail(Guid orderId)
        => client.Enqueue<EmailJobRunner>(j => j.SendOrderCancelledEmailAsync(orderId));
    public void ScheduleEsewaOrderExpiry(Guid orderId, TimeSpan delay)
        => client.Schedule<PaymentJobRunner>(j => j.ExpireEsewaOrderAsync(orderId), delay);
}

public class EmailJobRunner(IAppDbContext db, IEmailService email, IPdfService pdf, SettingsService settings)
{
    public async Task SendOtpAsync(string to, string name, string code, OtpPurpose purpose, int minutes)
    {
        var label = purpose switch
        {
            OtpPurpose.EmailVerification => "Verify your email",
            OtpPurpose.PasswordReset => "Reset your password",
            OtpPurpose.AdminLogin => "Admin login verification",
            _ => "Confirm account change"
        };
        var body = $"<div style='font-family:sans-serif;max-width:520px'><h2>{label}</h2><p>Hello {System.Net.WebUtility.HtmlEncode(name)},</p>" +
                   $"<p>Your 6-digit verification code is:</p><p style='font-size:28px;font-weight:bold;letter-spacing:6px;color:#1b4332'>{code}</p>" +
                   $"<p>This code expires in {minutes} minutes. If you did not request this, please ignore this email.</p></div>";
        await email.SendAsync(new EmailMessage(to, name, $"{label} — {code}", body));
    }

    public async Task SendOrderEmailAsync(Guid orderId, string heading)
    {
        var o = await db.Orders.AsNoTracking().Include(x => x.User).Include(x => x.Items).Include(x => x.Dispatch).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == orderId);
        if (o?.User == null) return;
        var biz = await settings.GetBusinessInfoAsync();
        var inv = pdf.Invoice(o, o.User, biz);
        var body = $"<div style='font-family:sans-serif;max-width:560px'><h2>{heading}: {o.OrderNumber}</h2>" +
                   $"<p>Hello {System.Net.WebUtility.HtmlEncode(o.ContactName)},</p>" +
                   $"<p>Total: <b>{Mapping.Money(o.Total)}</b> ({o.TotalWeightKg:0.##} kg) | Payment: {o.PaymentMode} ({o.PaymentStatus})</p>" +
                   $"<p>Your PDF invoice is attached.</p></div>";
        await email.SendAsync(new EmailMessage(o.User.Email, o.User.FullName, $"{heading} — {o.OrderNumber}", body,
            new[] { new EmailAttachment($"Invoice-{o.OrderNumber}.pdf", inv) }));
    }

    public async Task SendDispatchEmailAsync(Guid orderId)
    {
        var o = await db.Orders.AsNoTracking().Include(x => x.User).Include(x => x.Items).Include(x => x.Dispatch).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == orderId);
        if (o?.User == null) return;
        var biz = await settings.GetBusinessInfoAsync();
        var challan = pdf.DeliveryChallan(o, o.User, biz);
        var d = o.Dispatch;
        var dispatchInfo = d == null ? "" :
            $"<p><b>Vehicle No:</b> {d.VehicleNumber ?? "-"} ({d.VehicleType ?? "-"})<br>" +
            $"<b>Driver:</b> {d.DriverName ?? "-"} — <b>Phone:</b> {d.DriverPhone ?? "-"}<br>" +
            $"<b>Gate Pass:</b> {d.GatePassNumber ?? "-"}<br>" +
            $"<b>Dispatched At:</b> {d.DispatchedAt:yyyy-MM-dd HH:mm} UTC</p>";
        var body = $"<div style='font-family:sans-serif;max-width:560px'><h2>Order Dispatched: {o.OrderNumber}</h2>" +
                   $"<p>Hello {System.Net.WebUtility.HtmlEncode(o.ContactName)}, your rice order ({o.TotalWeightKg:0.##} kg) is on the way!</p>" +
                   dispatchInfo + "<p>Your delivery challan is attached.</p></div>";
        await email.SendAsync(new EmailMessage(o.User.Email, o.User.FullName, $"Order Dispatched — {o.OrderNumber}", body,
            new[] { new EmailAttachment($"Challan-{o.OrderNumber}.pdf", challan) }));
    }

    public async Task SendPaymentReceiptEmailAsync(Guid paymentId)
    {
        var p = await db.Payments.AsNoTracking().Include(x => x.User).FirstOrDefaultAsync(x => x.Id == paymentId);
        if (p?.User == null || p.Status != PaymentTxnStatus.Completed) return;
        var order = p.OrderId != null ? await db.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == p.OrderId) : null;
        var biz = await settings.GetBusinessInfoAsync();
        var receipt = pdf.PaymentReceipt(p, p.User, order, biz);
        var body = $"<div style='font-family:sans-serif;max-width:560px'><h2>Payment Received: {Mapping.Money(p.Amount)}</h2>" +
                   $"<p>Hello {System.Net.WebUtility.HtmlEncode(p.User.FullName)}, thank you for your {p.Method} payment (Receipt {p.ReceiptNumber}).</p>" +
                   $"<p>Your current khata balance is <b>{Mapping.Money(p.User.LedgerBalance)}</b>.</p></div>";
        await email.SendAsync(new EmailMessage(p.User.Email, p.User.FullName, $"Payment Receipt — {p.ReceiptNumber}", body,
            new[] { new EmailAttachment($"Receipt-{p.ReceiptNumber}.pdf", receipt) }));
    }

    public async Task SendPaymentFailedEmailAsync(Guid paymentId)
    {
        var p = await db.Payments.AsNoTracking().Include(x => x.User).FirstOrDefaultAsync(x => x.Id == paymentId);
        if (p?.User == null) return;
        var body = $"<div style='font-family:sans-serif;max-width:560px'><h2>Payment Not Completed</h2>" +
                   $"<p>Hello {System.Net.WebUtility.HtmlEncode(p.User.FullName)}, your eSewa payment of {Mapping.Money(p.Amount)} was not completed.</p>" +
                   $"<p>You can retry from your orders or ledger page.</p></div>";
        await email.SendAsync(new EmailMessage(p.User.Email, p.User.FullName, "Payment Not Completed", body));
    }

    public async Task SendOrderCancelledEmailAsync(Guid orderId)
    {
        var o = await db.Orders.AsNoTracking().Include(x => x.User).FirstOrDefaultAsync(x => x.Id == orderId);
        if (o?.User == null) return;
        var body = $"<div style='font-family:sans-serif;max-width:560px'><h2>Order Cancelled: {o.OrderNumber}</h2>" +
                   $"<p>Hello {System.Net.WebUtility.HtmlEncode(o.ContactName)}, your order {o.OrderNumber} has been cancelled.</p>" +
                   $"<p>Reason: {System.Net.WebUtility.HtmlEncode(o.CancelReason ?? "Cancelled")}</p></div>";
        await email.SendAsync(new EmailMessage(o.User.Email, o.User.FullName, $"Order Cancelled — {o.OrderNumber}", body));
    }
}

public class PaymentJobRunner(PaymentService payments, IAppDbContext db, IEmailService email, ILogger<PaymentJobRunner> log)
{
    public Task ExpireEsewaOrderAsync(Guid orderId) => payments.ExpireUnpaidEsewaOrderAsync(orderId, CancellationToken.None);
    public Task ReconcilePendingAsync() => payments.ReconcilePendingAsync(CancellationToken.None);

    public async Task SendOverdueRemindersAsync()
    {
        var now = DateTime.UtcNow;
        var overdue = await db.Orders.AsNoTracking().Include(o => o.User)
            .Where(o => o.DebitPosted && o.Status != OrderStatus.Cancelled && o.PaidAmount < o.Total && o.DueDate < now)
            .ToListAsync();
        foreach (var group in overdue.GroupBy(o => o.UserId))
        {
            var user = group.First().User;
            if (user == null || user.LedgerBalance <= 0) continue;
            var totalDue = Math.Min(group.Sum(o => o.Total - o.PaidAmount), user.LedgerBalance);
            try
            {
                await email.SendAsync(new EmailMessage(user.Email, user.FullName, "Overdue Balance Reminder",
                    $"<div style='font-family:sans-serif;max-width:560px'><h2>Payment Reminder</h2><p>Hello {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>" +
                    $"<p>You have an overdue balance of <b>{Mapping.Money(totalDue)}</b> across {group.Count()} order(s). Total khata balance: <b>{Mapping.Money(user.LedgerBalance)}</b>.</p>" +
                    $"<p>Please clear your dues anytime via eSewa from your account ledger.</p></div>"));
            }
            catch (Exception ex) { log.LogWarning(ex, "Overdue reminder failed for {User}", user.Email); }
        }
    }
}
