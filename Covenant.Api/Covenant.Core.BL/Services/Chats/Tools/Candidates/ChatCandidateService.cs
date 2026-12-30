using Covenant.Common.Configuration;
using Covenant.Common.Functionals;
using Covenant.Common.Models.Chats;
using Covenant.Common.Models.Website;
using Covenant.Common.Repositories;
using Covenant.Common.Repositories.Requests;
using Covenant.Common.Utils.Extensions;
using Covenant.Core.BL.Interfaces.Candidates;
using FluentValidation;
using Microsoft.Extensions.Options;
using Covenant.Core.BL.Interfaces.Chats.Tools.Candidates;

namespace Covenant.Core.BL.Services.Chats.Tools.Candidates;

public class ChatCandidateService(
    IRequestRepository requestRepository,
    ICatalogRepository catalogRepository,
    ICandidateApplicationService candidateApplicationService,
    IValidator<ChatCandidateModel> chatCandidateValidator,
    IValidator<CandidateViewModel> candidateValidator,
    IOptions<ChatConfiguration> chatOptions) : IChatCandidateService
{
    public const int MaxSkills = 10;
    public const int MaxSkillLength = 20;
    public const string CityNotFound = "The city was not recognized. Ask the visitor for the nearest larger city.";
    public const string PhoneNotValid = "The phone number must have 10 digits. Ask the visitor to check it, or continue without a phone number.";
    public const string JobNotOpen = "That job number is not an open position. Search again and use a job number from the results, or send without one.";

    private static readonly string[] Countries = ["CA", "USA"];

    public async Task<ChatJobSearchResult> SearchOpenJobs(string province, string jobTitle)
    {
        var openJobs = (await requestRepository.GetAvailableRequest(Countries)).ToList();
        var provinceKey = province.ToComparisonKey();
        var provinceJobs = openJobs
            .Where(j => j.Province.ToComparisonKey() == provinceKey || j.ProvinceCode.ToComparisonKey() == provinceKey)
            .ToList();
        if (provinceJobs.Count == 0)
        {
            var openByProvince = openJobs
                .GroupBy(j => j.Province)
                .Select(g => new ChatProvinceJobs(g.Key, g.Count()))
                .OrderByDescending(p => p.Count)
                .ThenBy(p => p.Province)
                .ToList();
            return new ChatJobSearchResult([], 0, openByProvince);
        }

        var jobs = provinceJobs
            .OrderByDescending(j => jobTitle.MatchesSearch(j.Title, j.NumberId))
            .ThenByDescending(j => jobTitle.MatchesApproximately(j.Title, j.NumberId))
            .ThenByDescending(j => j.CreatedAt)
            .Take(chatOptions.Value.MaxSearchJobs)
            .ToList();
        return new ChatJobSearchResult(jobs, provinceJobs.Count, []);
    }

    public async Task<Result> Submit(ChatCandidateModel model, string resumeFileName)
    {
        var validation = await chatCandidateValidator.ValidateAsync(model);
        if (!validation.IsValid) return Result.Fail(string.Join(" ", validation.Errors.Select(e => e.ErrorMessage)));

        var city = await catalogRepository.GetCity(CityName(model.City));
        if (city is null) return Result.Fail(CityNotFound);

        var phone = FormatPhone(model.Phone);
        if (phone is null && !string.IsNullOrWhiteSpace(model.Phone)) return Result.Fail(PhoneNotValid);

        Guid? requestId = null;
        if (!string.IsNullOrWhiteSpace(model.JobNumber))
        {
            var jobNumber = model.JobNumber.Trim().TrimStart('#');
            var job = (await requestRepository.GetAvailableRequest(Countries)).FirstOrDefault(j => j.NumberId == jobNumber);
            if (job is null) return Result.Fail(JobNotOpen);
            requestId = job.RequestId;
        }

        var candidate = new CandidateViewModel
        {
            FullName = model.FullName.Trim(),
            Email = model.Email.Trim(),
            Phone = phone,
            CityId = city.Id,
            Skills = Skills(model.Skills),
            HasVehicle = model.HasVehicle,
            RequestId = requestId,
            FileName = resumeFileName
        };
        var candidateValidation = await candidateValidator.ValidateAsync(candidate);
        if (!candidateValidation.IsValid) return Result.Fail(string.Join(" ", candidateValidation.Errors.Select(e => e.ErrorMessage)));

        return await candidateApplicationService.SubmitStoredApplication(candidate);
    }

    private static string CityName(string city) => (city ?? string.Empty).Split(',')[0].Trim();

    private static string FormatPhone(string phone)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length == 11 && digits[0] == '1') digits = digits[1..];
        return digits.Length == 10 ? $"{digits[..3]} {digits[3..6]}-{digits[6..]}" : null;
    }

    private static List<string> Skills(string skills) =>
        (skills ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s.Length <= MaxSkillLength)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxSkills)
            .ToList();
}
