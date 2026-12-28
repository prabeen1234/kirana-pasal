using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RiceMill.Application.Common;
using RiceMill.Domain;

namespace RiceMill.Infrastructure;

public class EsewaGateway(IOptions<EsewaOptions> options, HttpClient http) : IEsewaGateway
{
    private readonly EsewaOptions _o = options.Value;

    public string Sign(string message)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_o.SecretKey));
        return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(message)));
    }

    public EsewaFormData BuildForm(Payment payment)
    {
        var total = payment.TotalAmountString!;
        var uuid = payment.TransactionUuid!;
        var signedNames = "total_amount,transaction_uuid,product_code";
        var message = $"total_amount={total},transaction_uuid={uuid},product_code={_o.ProductCode}";
        var fields = new Dictionary<string, string>
        {
            ["amount"] = total,
            ["tax_amount"] = "0",
            ["total_amount"] = total,
            ["transaction_uuid"] = uuid,
            ["product_code"] = _o.ProductCode,
            ["product_service_charge"] = "0",
            ["product_delivery_charge"] = "0",
            ["success_url"] = _o.SuccessUrl,
            ["failure_url"] = _o.FailureUrl,
            ["signed_field_names"] = signedNames,
            ["signature"] = Sign(message)
        };
        return new EsewaFormData(_o.BaseUrl, fields);
    }

    public EsewaCallback DecodeCallback(string base64Data)
    {
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64Data));
        var dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? new();
        var fields = dict.ToDictionary(kv => kv.Key, kv => kv.Value.ValueKind == JsonValueKind.String ? kv.Value.GetString() ?? "" : kv.Value.ToString());
        return new EsewaCallback(
            fields.GetValueOrDefault("transaction_code", ""),
            fields.GetValueOrDefault("status", ""),
            fields.GetValueOrDefault("total_amount", ""),
            fields.GetValueOrDefault("transaction_uuid", ""),
            fields.GetValueOrDefault("product_code", ""),
            fields.GetValueOrDefault("signed_field_names", ""),
            fields.GetValueOrDefault("signature", ""),
            fields);
    }

    public bool VerifyCallbackSignature(EsewaCallback callback)
    {
        if (string.IsNullOrWhiteSpace(callback.SignedFieldNames) || string.IsNullOrWhiteSpace(callback.Signature)) return false;
        var names = callback.SignedFieldNames.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var message = string.Join(',', names.Select(n => $"{n}={callback.AllFields.GetValueOrDefault(n, "")}"));
        var expected = Sign(message);
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(callback.Signature));
    }

    public async Task<EsewaStatusResult> CheckStatusAsync(string transactionUuid, string totalAmount, CancellationToken ct = default)
    {
        var url = $"{_o.StatusUrl}?product_code={Uri.EscapeDataString(_o.ProductCode)}&total_amount={Uri.EscapeDataString(totalAmount)}&transaction_uuid={Uri.EscapeDataString(transactionUuid)}";
        using var resp = await http.GetAsync(url, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            return new EsewaStatusResult(resp.StatusCode == System.Net.HttpStatusCode.NotFound ? "NOT_FOUND" : "AMBIGUOUS", null, null, raw);
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        var status = root.TryGetProperty("status", out var s) ? s.GetString() ?? "AMBIGUOUS" : "AMBIGUOUS";
        decimal? amount = null;
        if (root.TryGetProperty("total_amount", out var a))
        {
            var str = a.ValueKind == JsonValueKind.Number ? a.GetRawText() : a.GetString();
            if (decimal.TryParse(str, NumberStyles.Any, CultureInfo.InvariantCulture, out var d)) amount = d;
        }
        var refId = root.TryGetProperty("ref_id", out var r) && r.ValueKind != JsonValueKind.Null ? r.GetString() : null;
        return new EsewaStatusResult(status.ToUpperInvariant(), amount, refId, raw);
    }
}
