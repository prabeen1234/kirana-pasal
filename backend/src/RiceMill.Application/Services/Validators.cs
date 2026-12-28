using FluentValidation;
using RiceMill.Application.Common;

namespace RiceMill.Application.Services;

public class RegisterValidator : AbstractValidator<RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(180);
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain an uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain a lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain a digit.");
    }
}

public class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public class ResetPasswordValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Code).NotEmpty().Length(6);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8).MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain an uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain a lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain a digit.");
    }
}

public class ChangePasswordValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Length(6);
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8).MaximumLength(128)
            .Matches("[A-Z]").Matches("[a-z]").Matches("[0-9]");
    }
}

public class UpdateProfileValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.Address).MaximumLength(300);
        RuleFor(x => x.BusinessName).MaximumLength(160);
        RuleFor(x => x.PanNumber).MaximumLength(30);
    }
}

public class ProductUpsertValidator : AbstractValidator<ProductUpsertRequest>
{
    public ProductUpsertValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.LowStockThresholdKg).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Packs).NotEmpty().WithMessage("At least one pack size is required.");
        RuleForEach(x => x.Packs).ChildRules(p =>
        {
            p.RuleFor(k => k.WeightKg).GreaterThan(0);
            p.RuleFor(k => k.Price).GreaterThan(0);
            p.RuleFor(k => k.MinOrderQty).GreaterThanOrEqualTo(1);
        });
        RuleForEach(x => x.Tiers).ChildRules(t =>
        {
            t.RuleFor(k => k.Label).NotEmpty().MaximumLength(80);
            t.RuleFor(k => k.DiscountPercent).GreaterThan(0).LessThanOrEqualTo(90);
        });
    }
}

public class RestockValidator : AbstractValidator<RestockRequest>
{
    public RestockValidator()
    {
        RuleFor(x => x.ChangeKg).NotEqual(0);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(200);
    }
}

public class CreateOrderValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderValidator()
    {
        RuleFor(x => x.Items).NotEmpty();
        RuleForEach(x => x.Items).ChildRules(i => i.RuleFor(l => l.Quantity).GreaterThan(0));
        RuleFor(x => x.ContactName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.ContactPhone).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public class ManualPaymentValidator : AbstractValidator<ManualPaymentRequest>
{
    public ManualPaymentValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Reference).MaximumLength(120);
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public class LedgerAdjustmentValidator : AbstractValidator<LedgerAdjustmentRequest>
{
    public LedgerAdjustmentValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Note).NotEmpty().MaximumLength(300);
    }
}

public class CreditSettingsValidator : AbstractValidator<CreditSettingsRequest>
{
    public CreditSettingsValidator()
    {
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0);
        RuleFor(x => x.CreditDays).InclusiveBetween(0, 365);
    }
}
