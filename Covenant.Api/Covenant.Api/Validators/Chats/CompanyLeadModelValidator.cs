using Covenant.Common.Models.Chats;
using FluentValidation;

namespace Covenant.Api.Validators.Chats;

public class CompanyLeadModelValidator : AbstractValidator<CompanyLeadModel>
{
    public const int MaxTextLength = 200;
    public const int MaxNotesLength = 1000;
    public const int MaxWorkersNeeded = 10000;

    public CompanyLeadModelValidator()
    {
        RuleFor(x => x.CompanyName).NotEmpty().MaximumLength(MaxTextLength);
        RuleFor(x => x.ContactName).NotEmpty().MaximumLength(MaxTextLength);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(MaxTextLength);
        RuleFor(x => x.Phone).MaximumLength(MaxTextLength);
        RuleFor(x => x.Industry).MaximumLength(MaxTextLength);
        RuleFor(x => x.Position).NotEmpty().MaximumLength(MaxTextLength);
        RuleFor(x => x.WorkersNeeded).InclusiveBetween(1, MaxWorkersNeeded);
        RuleFor(x => x.City).NotEmpty().MaximumLength(MaxTextLength);
        RuleFor(x => x.WorkAddress).MaximumLength(MaxTextLength);
        RuleFor(x => x.StartDate).MaximumLength(MaxTextLength);
        RuleFor(x => x.Shift).MaximumLength(MaxTextLength);
        RuleFor(x => x.Notes).MaximumLength(MaxNotesLength);
    }
}
