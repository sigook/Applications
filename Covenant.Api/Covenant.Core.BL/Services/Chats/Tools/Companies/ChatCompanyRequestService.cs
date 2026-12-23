using Covenant.Common.Models.Chats;
using Covenant.Common.Models.Companies;
using Covenant.Common.Models.Locations;
using Covenant.Common.Models.Requests;
using Covenant.Common.Repositories.Companies;
using Covenant.Core.BL.Interfaces.Requests;
using System.Globalization;
using Covenant.Core.BL.Interfaces.Chats.Tools.Companies;

namespace Covenant.Core.BL.Services.Chats.Tools.Companies;

public class ChatCompanyRequestService(
    ICompanyRepository companyRepository,
    IRequestService requestService,
    TimeProvider timeProvider) : IChatCompanyRequestService
{
    public const string StartDateFormat = "yyyy-MM-dd";
    public const string ToBeConfirmed = "To be confirmed with the client.";
    public const string SeveralCompanies = "More than one client matches, and the city and work address did not single one out.";
    public const string StartDateNotExact = "The visitor did not give an exact start date from today onwards.";
    public const string RoleNotMatched = "The position does not match exactly one role of the client.";
    public const string LocationNotMatched = "The city and work address do not match exactly one location of the client.";
    public const string RecognizedByEmail = "email address";
    public const string RecognizedByDomain = "email domain";
    public const string RecognizedByName = "company name only";

    private const int MinimumCompanyNameLength = 3;
    private const int MinimumAddressLength = 5;
    private static readonly char[] WordSeparators = [' ', ','];

    private static readonly HashSet<string> LegalSuffixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "inc", "incorporated", "ltd", "limited", "llc", "corp", "corporation", "co", "company"
    };

    private static readonly HashSet<string> PublicEmailDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmail.com", "googlemail.com", "outlook.com", "outlook.es", "hotmail.com", "hotmail.ca", "hotmail.es",
        "live.com", "live.ca", "msn.com", "yahoo.com", "yahoo.ca", "yahoo.es", "ymail.com", "icloud.com",
        "me.com", "mac.com", "aol.com", "proton.me", "protonmail.com", "gmx.com", "mail.com", "zoho.com",
        "rogers.com", "bell.net", "sympatico.ca", "shaw.ca", "telus.net", "videotron.ca"
    };

    public async Task<ChatCompanyRequestResult> TryCreateRequest(CompanyLeadModel lead, Guid conversationId)
    {
        var (matches, recognizedBy) = await FindCompanies(lead);
        if (matches.Count == 0) return ChatCompanyRequestResult.NoMatch;

        var companies = matches.Select(m => m.CompanyName).Distinct().ToList();
        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        if (!DateOnly.TryParseExact(lead.StartDate, StartDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var startDate) || startDate < today)
            return ChatCompanyRequestResult.NotCreated(companies, StartDateNotExact, recognizedBy);

        var locationsByCompany = new Dictionary<Guid, List<LocationDetailModel>>();
        foreach (var companyProfileId in matches.Select(m => m.CompanyProfileId).Distinct())
        {
            locationsByCompany[companyProfileId] = (await companyRepository.GetCompanyLocations(l => l.CompanyProfileId == companyProfileId)).ToList();
        }
        var candidates = Narrow(locationsByCompany, l => IsInCity(l, lead.City));
        if (candidates.Count > 1)
        {
            if (string.IsNullOrWhiteSpace(lead.WorkAddress)) return ChatCompanyRequestResult.AskWorkAddress;
            candidates = Narrow(candidates, l => IsAtAddress(l, lead.WorkAddress));
        }
        if (candidates.Count > 1) return ChatCompanyRequestResult.NotCreated(companies, SeveralCompanies, recognizedBy);

        var (chosenCompanyProfileId, locations) = candidates.Single();
        var ofCompany = matches.Where(m => m.CompanyProfileId == chosenCompanyProfileId).ToList();
        var company = ofCompany.FirstOrDefault(m => m.CompanyUserId.HasValue) ?? ofCompany[0];

        var roles = (await companyRepository.GetJobPositions(company.CompanyProfileId)).Where(r => r.Id.HasValue).ToList();
        var role = SingleMatch(roles, r => string.Equals(r.JobPosition?.Trim(), lead.Position, StringComparison.OrdinalIgnoreCase))
            ?? SingleMatch(roles, r => Overlaps(r.JobPosition, lead.Position));
        if (role is null) return ChatCompanyRequestResult.NotCreated(companies, RoleNotMatched, recognizedBy);

        var location = locations.Count == 1
            ? locations[0]
            : SingleMatch(locations, l => IsInCity(l, lead.City)) ?? SingleMatch(locations, l => IsAtAddress(l, lead.WorkAddress));
        if (location is null) return ChatCompanyRequestResult.NotCreated(companies, LocationNotMatched, recognizedBy);

        var details = string.Join(" ", new[] { lead.Shift, lead.Notes }.Where(t => !string.IsNullOrWhiteSpace(t)));
        var model = new RequestCreateModel
        {
            CompanyProfileId = company.CompanyProfileId,
            JobTitle = role.JobPosition,
            JobPositionRateId = role.Id,
            LocationId = location.Id,
            WorkersQuantity = lead.WorkersNeeded,
            StartAt = startDate.ToDateTime(TimeOnly.MinValue),
            Description = string.IsNullOrWhiteSpace(details) ? ToBeConfirmed : details,
            Requirements = ToBeConfirmed,
            CompanyUserIds = company.CompanyUserId.HasValue ? [company.CompanyUserId.Value] : null
        };
        var note = $"Created from the website chat, not verified. Client recognized by: {recognizedBy}. " +
                   $"Contact: {lead.ContactName}, {lead.Email}, {lead.Phone}. " +
                   $"Company as typed: {lead.CompanyName}. City as typed: {lead.City}. Work address as typed: {lead.WorkAddress}. Conversation: {conversationId}";
        var result = await requestService.WebsiteCreateRequest(model, note);
        return result
            ? ChatCompanyRequestResult.Created(result.Value, company.CompanyName, recognizedBy)
            : ChatCompanyRequestResult.NotCreated(companies, string.Join(" ", result.Errors.Select(e => e.Message)), recognizedBy);
    }

    private async Task<(List<CompanyEmailMatchModel> Matches, string RecognizedBy)> FindCompanies(CompanyLeadModel lead)
    {
        var email = lead.Email.Trim().ToLowerInvariant();
        var matches = await companyRepository.FindCompaniesByEmail(email);
        if (matches.Count > 0) return (matches, RecognizedByEmail);

        var domain = email[(email.LastIndexOf('@') + 1)..];
        if (!PublicEmailDomains.Contains(domain)) matches = await companyRepository.FindCompaniesByEmailDomain(domain);
        if (matches.Count > 0) return (matches, RecognizedByDomain);

        var name = string.Join(' ', (lead.CompanyName ?? string.Empty)
            .Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !LegalSuffixes.Contains(word.TrimEnd('.'))));
        if (name.Length < MinimumCompanyNameLength) return ([], RecognizedByName);
        return (await companyRepository.FindCompaniesByName(name), RecognizedByName);
    }

    private static Dictionary<Guid, List<LocationDetailModel>> Narrow(Dictionary<Guid, List<LocationDetailModel>> candidates, Func<LocationDetailModel, bool> matches)
    {
        if (candidates.Count <= 1) return candidates;
        var narrowed = candidates.Where(c => c.Value.Any(matches)).ToDictionary(c => c.Key, c => c.Value);
        return narrowed.Count > 0 ? narrowed : candidates;
    }

    private static bool IsInCity(LocationDetailModel location, string city) =>
        !string.IsNullOrWhiteSpace(location.City?.Value) && city.Contains(location.City.Value.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IsAtAddress(LocationDetailModel location, string workAddress)
    {
        var typed = Alphanumeric(workAddress);
        if (typed.Length < MinimumAddressLength) return false;
        var postalCode = Alphanumeric(location.PostalCode);
        if (postalCode.Length >= MinimumAddressLength && typed.Contains(postalCode)) return true;
        var address = Alphanumeric(location.Address);
        return address.Length >= MinimumAddressLength && (typed.Contains(address) || address.Contains(typed));
    }

    private static string Alphanumeric(string value) =>
        new((value ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static T SingleMatch<T>(IEnumerable<T> items, Func<T, bool> predicate) where T : class
    {
        var found = items.Where(predicate).Take(2).ToList();
        return found.Count == 1 ? found[0] : null;
    }

    private static bool Overlaps(string role, string position)
    {
        if (string.IsNullOrWhiteSpace(role)) return false;
        var name = role.Trim();
        return name.Contains(position, StringComparison.OrdinalIgnoreCase) || position.Contains(name, StringComparison.OrdinalIgnoreCase);
    }
}
