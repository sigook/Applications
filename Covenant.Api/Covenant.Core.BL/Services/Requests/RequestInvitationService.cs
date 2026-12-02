using Covenant.Common.Configuration;
using Covenant.Common.Entities.Requests;
using Covenant.Common.Functionals;
using Covenant.Common.Interfaces;
using Covenant.Common.Models.Notifications;
using Covenant.Common.Models.Requests;
using Covenant.Common.Models.Requests.Agencies;
using Covenant.Common.Models;
using Covenant.Common.Repositories;
using Covenant.Common.Repositories.Candidates;
using Covenant.Common.Repositories.Requests;
using Covenant.Common.Repositories.Workers;
using Covenant.Common.Resources;
using Covenant.Common.Utils.Extensions;
using Covenant.Core.BL.Interfaces.Requests;
using Covenant.Core.BL.Interfaces.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Covenant.Core.BL.Services.Requests;

public class RequestInvitationService(
    IRequestRepository requestRepository,
    IWorkerRepository workerRepository,
    ICandidateRepository candidateRepository,
    ICatalogRepository catalogRepository,
    ISkillService skillService,
    IMessagePublisher messagePublisher,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISendGridService sendGridService,
    ITeamsService teamsService,
    IOptions<SendGridConfiguration> sendGridOptions,
    IOptions<TeamsWebhookConfiguration> teamsWebhookOptions,
    IOptions<ServiceBusConfiguration> serviceBusOptions,
    ILogger<RequestInvitationService> logger) : IRequestInvitationService
{
    public const string InvalidCitiesMessage = "One or more cities do not exist.";
    public const string NoRecipientsMessage = "No worker or candidate in those cities has a skill that matches the request.";

    private readonly SendGridConfiguration sendGridConfiguration = sendGridOptions.Value;
    private readonly string webhook = teamsWebhookOptions.Value.CandidateAndWorker;
    private readonly string invitationQueue = serviceBusOptions.Value.InvitationQueue;

    public async Task<Result<RequestInvitationPreviewModel>> Preview(Guid requestId, IReadOnlyCollection<Guid> cityIds)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail<RequestInvitationPreviewModel>(ResultError.NotFound(ApiResources.RequestNotAvailable));

        var preview = await BuildPreview(request, cityIds);
        if (!preview) return preview;

        var model = preview.Value;
        var canBeQueued = CanBeQueued(request);
        model.Warnings.AddRange(canBeQueued.Errors.Select(e => e.Message));
        if (model.Workers.Count == 0 && model.Candidates.Count == 0) model.Warnings.Add(NoRecipientsMessage);
        model.CanBeSent = model.Warnings.Count == 0;
        return Result.Ok(model);
    }

    public async Task<Result> Queue(Guid requestId, IReadOnlyCollection<Guid> cityIds)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail(ResultError.NotFound(ApiResources.RequestNotAvailable));

        var canBeQueued = CanBeQueued(request);
        if (!canBeQueued) return canBeQueued;

        var effectiveCityIds = EffectiveCityIds(request, cityIds);
        var cities = await catalogRepository.GetCitiesByIds(effectiveCityIds);
        if (cities.Count != effectiveCityIds.Count) return Result.Fail(InvalidCitiesMessage);

        var job = new SendInvitationJob(requestId, currentUserService.GetNickname(), effectiveCityIds);
        await messagePublisher.SendMessageAsync(job, invitationQueue);
        return Result.Ok();
    }

    public async Task Send(SendInvitationJob job)
    {
        try
        {
            var result = await SendInvitationEmails(job);
            var notification = result
                ? TeamsNotificationModel.CreateSuccess(
                    $"Invitations sent by {job.Nickname}",
                    $"Sent {result.Value.WorkersSentCount} worker and {result.Value.CandidatesSentCount} candidate invitations for request #{result.Value.NumberId} ({result.Value.JobTitle})")
                : TeamsNotificationModel.CreateWarning(
                    $"Invitations sent by {job.Nickname}",
                    string.Join(" - ", result.Errors.Select(e => e.Message)));
            await teamsService.SendNotification(webhook, notification);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to send invitations for request {RequestId}", job.RequestId);
            var notification = TeamsNotificationModel.CreateError($"Invitations sent by {job.Nickname}", e.Message);
            await teamsService.SendNotification(webhook, notification);
        }
    }

    private Result CanBeQueued(Request request)
    {
        if (!request.CanBeUpdated) return Result.Fail(ApiResources.RequestNotAvailable);
        if (!request.HasRates) return Result.Fail(Request.RatesPendingMessage);
        return request.CanInvitationBeSendIt(timeProvider.GetLocalNow().DateTime);
    }

    private static List<Guid> EffectiveCityIds(Request request, IReadOnlyCollection<Guid> cityIds) =>
        cityIds is { Count: > 0 } ? [.. cityIds.Distinct()] : [request.JobLocation.CityId];

    private async Task<Result<RequestInvitationPreviewModel>> BuildPreview(Request request, IReadOnlyCollection<Guid> cityIds)
    {
        var effectiveCityIds = EffectiveCityIds(request, cityIds);
        var cities = await catalogRepository.GetCitiesByIds(effectiveCityIds);
        if (cities.Count != effectiveCityIds.Count) return Result.Fail<RequestInvitationPreviewModel>(InvalidCitiesMessage);
        var cityNames = cities.ToDictionary(c => c.Id, c => c.Value);

        var jobPosition = request.JobPositionRate?.JobPosition;
        var skillTerms = await skillService.Canonicalize(new[] { request.JobTitle, jobPosition }.Where(s => !string.IsNullOrWhiteSpace(s)));

        var agencyId = request.CompanyProfile.AgencyId;
        var workers = await workerRepository.GetWorkersAvailableToInvite(agencyId, effectiveCityIds, skillTerms);
        var candidates = await candidateRepository.GetCandidatesAvailableToInvite(agencyId, request.Id, effectiveCityIds, skillTerms);

        var invitedEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var workerRecipients = workers
            .Where(w => invitedEmails.Add(w.Email))
            .Select(w => new InvitationRecipientModel { Id = w.WorkerId, Name = w.FullName, Email = w.Email, City = cityNames.GetValueOrDefault(w.CityId), Skills = w.Skills })
            .ToList();
        var candidateRecipients = candidates
            .Select(c => (Candidate: c, City: c.CityId.HasValue
                ? cityNames.GetValueOrDefault(c.CityId.Value)
                : cities.Select(city => city.Value).FirstOrDefault(c.Address.ContainsNormalized)))
            .Where(x => x.City is not null && invitedEmails.Add(x.Candidate.Email))
            .Select(x => new InvitationRecipientModel { Id = x.Candidate.Id, Name = x.Candidate.Name, Email = x.Candidate.Email, City = x.City, Skills = x.Candidate.Skills })
            .ToList();

        return Result.Ok(new RequestInvitationPreviewModel
        {
            RequestId = request.Id,
            NumberId = request.NumberId,
            JobTitle = request.JobTitle,
            JobPosition = jobPosition,
            RequestCity = request.JobLocation?.City?.Value,
            RequestProvince = request.JobLocation?.City?.Province?.Code,
            SkillTerms = skillTerms,
            Cities = [.. cities.Select(c => c.Value)],
            Workers = workerRecipients,
            Candidates = candidateRecipients
        });
    }

    private async Task<Result<InvitationSentResult>> SendInvitationEmails(SendInvitationJob job)
    {
        var request = await requestRepository.GetRequest(r => r.Id == job.RequestId);
        if (request is null || !request.CanBeUpdated) return Result.Fail<InvitationSentResult>(ApiResources.RequestNotAvailable);

        var now = timeProvider.GetLocalNow().DateTime;
        var canBeSent = request.CanInvitationBeSendIt(now);
        if (!canBeSent) return Result.Fail<InvitationSentResult>(canBeSent.Errors);

        var preview = await BuildPreview(request, job.CityIds);
        if (!preview) return Result.Fail<InvitationSentResult>(preview.Errors);

        var city = request.JobLocation?.City?.Value;
        var rateValue = request.WorkerSalary ?? request.JobPositionRate.WorkerRate;
        var rate = request.JobLocation.IsUSA ? rateValue.ToUsMoney() : rateValue.ToCaMoney();
        var recipients = preview.Value.Workers.Concat(preview.Value.Candidates)
            .Select(r => BuildRecipient(request, r, city, rate))
            .ToList();

        if (recipients.Count > 0)
        {
            await sendGridService.SendTemplateBatch(request.CompanyProfile.Agency.RecruitmentEmail, recipients);
            request.MarkInvitationSent(now);
            requestRepository.Update(request);
            await requestRepository.SaveChangesAsync();
        }
        return Result.Ok(new InvitationSentResult(preview.Value.Workers.Count, preview.Value.Candidates.Count, request.NumberId, request.JobTitle));
    }

    private TemplateRecipient BuildRecipient(Request request, InvitationRecipientModel recipient, string city, string rate)
    {
        var unsubscribeUrl = BuildUnsubscribeUrl(sendGridConfiguration.UnsubscribeUrl, recipient.Email);
        object data = new
        {
            worker_name = recipient.Name,
            unsubscribe = unsubscribeUrl,
            unsubscribe_preferences = unsubscribeUrl,
            job_title = request.JobTitle,
            description = request.Description,
            requirements = request.Requirements,
            rate,
            city,
            apply = BuildApplyUrl(sendGridConfiguration.ApplyOnlineUrl, request.NumberId, recipient.Email),
        };
        return new TemplateRecipient(recipient.Email, recipient.Name, data);
    }

    private static string BuildUnsubscribeUrl(string template, string email) =>
        template.Replace("{{email}}", Uri.EscapeDataString(email));

    private static string BuildApplyUrl(string template, int numberId, string email) =>
        template
            .Replace("{{numberId}}", numberId.ToString())
            .Replace("{{email}}", Uri.EscapeDataString(email));
}
