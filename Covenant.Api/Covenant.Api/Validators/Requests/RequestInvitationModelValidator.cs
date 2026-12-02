using Covenant.Common.Models.Requests.Agencies;
using FluentValidation;

namespace Covenant.Api.Validators.Requests;

public class RequestInvitationModelValidator : AbstractValidator<RequestInvitationModel>
{
    public const int MaximumCities = 30;

    public RequestInvitationModelValidator()
    {
        RuleFor(m => m.CityIds).NotNull();
        RuleFor(m => m.CityIds.Count).LessThanOrEqualTo(MaximumCities).When(m => m.CityIds is not null);
        RuleForEach(m => m.CityIds).NotEmpty();
    }
}
