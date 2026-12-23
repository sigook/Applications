using Covenant.Common.Configuration;
using Covenant.Common.Entities.Companies;
using Covenant.Common.Entities.Notifications;
using Covenant.Common.Entities.Requests;
using Covenant.Common.Entities;
using Covenant.Common.Functionals;
using Covenant.Common.Interfaces.Adapters;
using Covenant.Common.Interfaces;
using Covenant.Common.Models.Companies.Agencies;
using Covenant.Common.Models.Companies;
using Covenant.Common.Models.Notifications;
using Covenant.Common.Models.Requests.Agencies;
using Covenant.Common.Models.Requests.Companies;
using Covenant.Common.Models.Requests;
using Covenant.Common.Models;
using Covenant.Common.Repositories.Agencies;
using Covenant.Common.Repositories.Companies;
using Covenant.Common.Repositories.Notifications;
using Covenant.Common.Repositories.Requests;
using Covenant.Common.Repositories.Workers;
using Covenant.Common.Repositories;
using Covenant.Common.Resources;
using Covenant.Common.Utils.Extensions;
using Covenant.Core.BL.Interfaces.Agencies;
using Covenant.Core.BL.Interfaces.Requests;
using Covenant.Documents.Services;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Options;
using System.Text;

namespace Covenant.Core.BL.Services.Requests;

public class RequestService(
    ICompanyRepository companyRepository,
    IAgencyService agencyService,
    ILocationRepository locationRepository,
    TimeProvider timeProvider,
    IRequestRepository requestRepository,
    IWorkerRepository workerRepository,
    INotificationDataRepository notificationDataRepository,
    ICurrentUserService currentUserService,
    IRazorViewToStringRenderer razorViewToStringRenderer,
    IEmailService emailService,
    IValidator<RequestCreateModel> requestCreateValidator,
    IValidator<RequestUpdateRequirementsModel> requestUpdateRequirementsValidator,
    IRequestAdapter requestAdapter,
    IMediator mediator,
    IRichTextSanitizer richTextSanitizer) : IRequestService
{

    public const string WebsiteChatCreatedBy = "Website chat";

    private void SanitizeRichText(RequestCreateModel model)
    {
        model.Description = richTextSanitizer.Sanitize(model.Description);
        model.Requirements = richTextSanitizer.Sanitize(model.Requirements);
        model.InternalRequirements = richTextSanitizer.Sanitize(model.InternalRequirements);
        model.Responsibilities = richTextSanitizer.Sanitize(model.Responsibilities);
    }

    public Task<Result<Guid>> CreateRequest(RequestCreateModel model) => CreateRequest(model, submitForReview: false);

    private async Task<Result<Guid>> CreateRequest(RequestCreateModel model, bool submitForReview, string createdBy = null)
    {
        if (model.AgencyId == Guid.Empty)
            model.AgencyId = await companyRepository.GetAgencyId(model.CompanyProfileId);
        if (currentUserService.IsSales())
            model.SalesRepresentativeId = currentUserService.GetUserId();
        var rRequest = await MapRequest(model, createdBy);
        if (!rRequest) return Result.Fail<Guid>(rRequest.Errors);
        var request = rRequest.Value;
        if (submitForReview)
        {
            var rSubmit = request.SubmitForReview();
            if (!rSubmit) return Result.Fail<Guid>(rSubmit.Errors);
        }
        await requestRepository.Create(request);
        if (model.SalesRepresentativeId.HasValue)
        {
            var requestComission = new RequestComission(request.Id, model.SalesRepresentativeId.Value);
            await requestRepository.Create(requestComission);
        }
        if (model.CompanyUserIds != null && model.CompanyUserIds.Any())
        {
            foreach (var companyUserId in model.CompanyUserIds)
            {
                var requestCompanyUser = new RequestCompanyUser(request.Id, companyUserId);
                await requestRepository.Create(requestCompanyUser);
            }
        }
        var complianceItems = requestAdapter.MapToComplianceItems(request.Id, model.ComplianceItems);
        if (!complianceItems) return Result.Fail<Guid>(complianceItems.Errors);
        await requestRepository.CreateRange(complianceItems.Value);
        await requestRepository.SaveChangesAsync();
        return Result.Ok(request.Id);
    }

    public async Task<Result<Guid>> DuplicateRequest(Guid sourceRequestId, RequestCreateModel model)
    {
        var source = await requestRepository.GetRequest(r => r.Id == sourceRequestId);
        if (source is null) return Result.Fail<Guid>(ApiResources.RequestNotAvailable);
        model.Shift ??= await requestRepository.GetRequestShift(sourceRequestId);
        var rRequest = await CreateRequest(model);
        if (!rRequest) return rRequest;
        var requestId = rRequest.Value;
        foreach (var skill in await requestRepository.GetSkills(sourceRequestId))
        {
            var rSkill = RequestSkill.Create(requestId, skill.Skill);
            if (!rSkill) return Result.Fail<Guid>(rSkill.Errors);
            await requestRepository.Create(rSkill.Value);
        }
        var requestedBy = await requestRepository.GetRequestedByList(sourceRequestId, Pagination.Default);
        await requestRepository.CreateRange(requestedBy.Items.Select(p => new RequestRequestedBy(requestId, p.Id)).ToList());
        var reportTo = await requestRepository.GetReportToList(sourceRequestId, Pagination.Default);
        await requestRepository.CreateRange(reportTo.Items.Select(p => new RequestReportTo(requestId, p.Id)).ToList());
        var sources = await requestRepository.GetRequestSources(sourceRequestId);
        await requestRepository.ReplaceRequestSources(requestId, sources.Select(s => new CreateRequestSourceModel { SourceId = s.SourceId }));
        await requestRepository.SaveChangesAsync();
        return Result.Ok(requestId);
    }

    public async Task<Result<Guid>> CompanyCreateRequest(RequestCreateModel model)
    {
        var companyId = currentUserService.GetCompanyId();
        var companyProfile = await companyRepository.GetCompanyProfile(cp => cp.CompanyId == companyId);
        if (model.AnotherLocation?.City != null)
        {
            var location = Location.Create(model.AnotherLocation.City.Id, model.AnotherLocation.Address, model.AnotherLocation.PostalCode, model.AnotherLocation.Entrance, model.AnotherLocation.MainIntersection);
            if (!location) return Result.Fail<Guid>(location.Errors);
            var entity = new CompanyProfileLocation(companyProfile.Id, location.Value);
            await companyRepository.Create(entity);
            model.LocationId = location.Value.Id;
        }
        model.AgencyId = companyProfile.AgencyId;
        model.CompanyProfileId = companyProfile.Id;
        ApplyCompanyRequestDefaults(model);
        if (currentUserService.IsCompanyUser())
            model.CompanyUserIds = [currentUserService.GetUserId()];
        var requestId = await CreateRequest(model, submitForReview: true);
        if (!requestId) return requestId;
        await NotifyAgencyOfRequestToReview(requestId.Value);
        return requestId;
    }

    public async Task<Result<Guid>> WebsiteCreateRequest(RequestCreateModel model, string note)
    {
        var rNote = CovenantNote.Create(note, CovenantNote.RedColor, WebsiteChatCreatedBy);
        if (!rNote) return Result.Fail<Guid>(rNote.Errors);
        model.AgencyId = Guid.Empty;
        ApplyCompanyRequestDefaults(model);
        var requestId = await CreateRequest(model, submitForReview: true, createdBy: WebsiteChatCreatedBy);
        if (!requestId) return requestId;
        await requestRepository.Create(new RequestNote(requestId.Value, rNote.Value));
        await requestRepository.SaveChangesAsync();
        await NotifyAgencyOfRequestToReview(requestId.Value);
        return requestId;
    }

    private static void ApplyCompanyRequestDefaults(RequestCreateModel model)
    {
        model.BillingTitle = model.JobTitle;
        model.JobCosting = null;
        model.InternalRequirements = null;
        model.SalesRepresentativeId = null;
        model.ComplianceItems = null;
        model.UsesRunners = true;
        model.PunchCardOptionEnabled = true;
        model.HolidayIsPaid = true;
    }

    private async Task NotifyAgencyOfRequestToReview(Guid requestId)
    {
        var data = await notificationDataRepository.GetRequestAgencyData(requestId);
        if (data is null) return;
        var message = await razorViewToStringRenderer.RenderViewToStringAsync("/Views/Notifications/OnNewRequest/AgencyTemplate.cshtml", data);
        await emailService.SendEmail(new EmailParams(data.AgencyEmail, $"New Request to review: {data.JobTitle}", message));
    }

    public async Task<Result> OpenRequest(Guid requestId, string finalizedBy)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail(ApiResources.RequestNotAvailable);
        var now = timeProvider.GetLocalNow().DateTime;
        Result result = request.Open(now);
        if (!result) return result;

        var note = CovenantNote.Create("Request open", CovenantNote.RedColor, finalizedBy).Value;
        await requestRepository.CreateRange([new RequestNote(requestId, note)]);
        var requestFinalizationDetail = await requestRepository.GetRequestFinalizationDetail(requestId);
        if (requestFinalizationDetail != null)
        {
            requestRepository.Delete(requestFinalizationDetail);
        }
        var requestCancellationDetail = await requestRepository.GetRequestCancellationDetail(requestId);
        if (requestCancellationDetail != null)
        {
            requestRepository.Delete(requestCancellationDetail);
        }
        requestRepository.Update(request);
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> UpdateRequest(Guid requestId, RequestCreateModel model)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null)
        {
            return Result.Fail("Request not found");
        }
        return await SaveRequestChanges(request, model);
    }

    public async Task<Result> ApproveRequest(Guid requestId, RequestCreateModel model)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail(ResultError.NotFound(ApiResources.RequestNotAvailable));
        var rRates = await ApplyRates(request, model);
        if (!rRates) return rRates;
        var rApprove = request.Approve(timeProvider.GetLocalNow().DateTime);
        if (!rApprove) return rApprove;
        var note = CovenantNote.Create("Request approved", CovenantNote.RedColor, currentUserService.GetNickname()).Value;
        await requestRepository.CreateRange([new RequestNote(requestId, note)]);
        return await SaveRequestChanges(request, model);
    }

    private async Task<Result> SaveRequestChanges(Request request, RequestCreateModel model)
    {
        var validationResult = await requestCreateValidator.ValidateAsync(model);
        if (!validationResult.IsValid) return validationResult.ToResultFailure();
        var rRates = await ApplyRates(request, model);
        if (!rRates) return rRates;
        SanitizeRichText(model);
        request.UpdateJobTitle(model.JobTitle);
        request.UpdateBillingTitle(model.BillingTitle);
        request.UpdateJobCosting(model.JobCosting);
        var location = await locationRepository.GetLocationById(model.LocationId.Value);
        request.UpdateJobLocation(location, false);
        request.UpdateDescription(model.Description);
        request.UpdateRequirements(model.Requirements);
        request.UpdateInternalRequirements(model.InternalRequirements);
        request.UpdateResponsibilities(model.Responsibilities);
        request.UpdateIncentive(model.Incentive, model.IncentiveDescription);
        request.UpdateDurationBreak(model.DurationBreak);
        request.UpdateBreakIsPaid(model.BreakIsPaid);
        request.UpdateHolidayIsPaid(model.HolidayIsPaid && await companyRepository.PaysHolidays(request.CompanyProfileId));
        request.UpdateWorkersQuantity(model.WorkersQuantity);
        request.UpdatePunchCardVisibilityStatusInApp(model.PunchCardOptionEnabled);
        request.UpdateIsAsap(model.IsAsap);
        request.UpdateUsesRunners(model.UsesRunners);
        request.UpdateTerm(model.DurationTerm, model.EmploymentType, model.StartAt, model.FinishAt);
        if (model.SalesRepresentativeId.HasValue)
        {
            var requestComission = await requestRepository.GetRequestComission(request.Id);
            if (requestComission == null)
            {
                requestComission = new RequestComission(request.Id, model.SalesRepresentativeId.Value);
                await requestRepository.Create(requestComission);
            }
            else if (requestComission.SalesRepresentativeId != model.SalesRepresentativeId.Value)
            {
                requestComission.ChangeSalesRepresentative(model.SalesRepresentativeId.Value);
            }
        }
        var requestCompanyUsers = await requestRepository.GetRequestCompanyUsers(request.Id);
        foreach (var user in requestCompanyUsers)
        {
            requestRepository.Delete(user);
        }
        if (model.CompanyUserIds != null && model.CompanyUserIds.Any())
        {
            foreach (var companyUserId in model.CompanyUserIds)
            {
                var requestCompanyUser = new RequestCompanyUser(request.Id, companyUserId);
                await requestRepository.Create(requestCompanyUser);
            }
        }
        var existingComplianceItems = await requestRepository.GetComplianceItems(request.Id);
        var complianceItems = model.ComplianceItems ?? [];
        var keptComplianceItemIds = complianceItems.Where(c => c.Id.HasValue).Select(c => c.Id.Value).ToList();
        var removedComplianceItemIds = existingComplianceItems.Where(c => !keptComplianceItemIds.Contains(c.Id)).Select(c => c.Id).ToList();
        if (removedComplianceItemIds.Count > 0)
            requestRepository.DeleteRange(await requestRepository.GetApplicantComplianceCompletions(removedComplianceItemIds));
        requestRepository.DeleteRange(existingComplianceItems.Where(c => !keptComplianceItemIds.Contains(c.Id)));
        foreach (var existingComplianceItem in existingComplianceItems.Where(c => keptComplianceItemIds.Contains(c.Id)))
        {
            var complianceItem = complianceItems.First(c => c.Id == existingComplianceItem.Id);
            var complianceItemResult = existingComplianceItem.Update(complianceItem.Name, complianceItem.IsMandatory, complianceItem.DocumentTarget);
            if (!complianceItemResult) return complianceItemResult;
        }
        var existingComplianceItemIds = existingComplianceItems.Select(c => c.Id).ToList();
        var newComplianceItems = requestAdapter.MapToComplianceItems(
            request.Id,
            complianceItems.Where(c => !c.Id.HasValue || !existingComplianceItemIds.Contains(c.Id.Value)));
        if (!newComplianceItems) return Result.Fail(newComplianceItems.Errors);
        await requestRepository.CreateRange(newComplianceItems.Value);
        requestRepository.Update(request);
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> UpdateRequirements(Guid id, RequestUpdateRequirementsModel model)
    {
        var validationResult = await requestUpdateRequirementsValidator.ValidateAsync(model);
        if (!validationResult.IsValid) return validationResult.ToResultFailure();
        var request = await requestRepository.GetRequest(r => r.Id == id);
        var update = request.UpdateRequirements(richTextSanitizer.Sanitize(model.Requirements));
        if (!update) return update;
        requestRepository.Update(request);
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> UpdateIsAsap(Guid id)
    {
        var request = await requestRepository.GetRequest(r => r.Id == id);
        var update = request.UpdateIsAsap();
        if (!update) return update;
        requestRepository.Update(request);
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> CancelRequest(Guid requestId, RequestCancellationDetailModel reason)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail(ApiResources.RequestNotAvailable);
        var rCancel = await ApplyCancellation(request, reason.CancellationReasonId, reason.OtherCancellationReason);
        if (!rCancel) return rCancel;
        await requestRepository.SaveChangesAsync();
        await SendCancellationNotification(requestId);
        return Result.Ok();
    }

    public async Task<Result<BulkRequestCancellationResult>> BulkCancelRequests(BulkRequestCancellation model)
    {
        if (model?.Ids == null || !model.Ids.Any())
        {
            return Result.Ok(new BulkRequestCancellationResult { Cancelled = 0, Skipped = 0 });
        }
        var requests = await requestRepository.GetRequests(model.Ids);
        var notificationsToSend = new List<Guid>();
        var cancelled = 0;
        var skipped = 0;
        foreach (var request in requests)
        {
            var rCancel = await ApplyCancellation(request, model.CancellationReasonId, model.OtherCancellationReason);
            if (!rCancel)
            {
                skipped++;
                continue;
            }
            notificationsToSend.Add(request.Id);
            cancelled++;
        }
        skipped += model.Ids.Count() - requests.Count();
        await requestRepository.SaveChangesAsync();
        foreach (var requestId in notificationsToSend)
        {
            await SendCancellationNotification(requestId);
        }
        return Result.Ok(new BulkRequestCancellationResult { Cancelled = cancelled, Skipped = skipped });
    }

    private async Task<Result> ApplyCancellation(Request request, Guid cancellationReasonId, string otherCancellationReason)
    {
        var rCancel = request.Cancel(timeProvider.GetLocalNow().DateTime);
        if (!rCancel) return rCancel;
        var cancelBy = currentUserService.GetNickname();
        var entity = new RequestCancellationDetail(
            request.Id,
            cancellationReasonId == default ? null : cancellationReasonId,
            otherCancellationReason,
            cancelBy,
            timeProvider.GetLocalNow().DateTime);
        var noteBuilder = new StringBuilder();
        noteBuilder.Append("Request canceled");
        if (!string.IsNullOrEmpty(entity.OtherReasonCancellationRequest))
        {
            noteBuilder.Append($" - {entity.OtherReasonCancellationRequest}");
        }
        var noteValue = noteBuilder.ToString();
        var note = new RequestNote(request.Id, CovenantNote.Create(noteValue, CovenantNote.RedColor, entity.CancelBy).Value);
        var existing = await requestRepository.GetRequestCancellationDetail(request.Id);
        if (existing != null)
        {
            requestRepository.Delete(existing);
        }
        await requestRepository.Create(note);
        await requestRepository.Create(entity);
        requestRepository.Update(request);
        return Result.Ok();
    }

    private async Task SendCancellationNotification(Guid requestId)
    {
        var data = await notificationDataRepository.GetRequestAgencyData(requestId);
        if (data is not null)
        {
            var message = await razorViewToStringRenderer.RenderViewToStringAsync("/Views/Notifications/OnRequestCancel/AgencyTemplate.cshtml", data);
            await emailService.SendEmail(new EmailParams(data.AgencyEmail, $"Request {data.JobTitle} was canceled", message));
        }
    }

    public async Task<Result> ReduceWorkerQuantityByOne(Guid requestId)
    {
        Request request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail(ApiResources.RequestNotAvailable);
        Result result = request.DecreaseWorkersQuantityByOne();
        if (!result) return result;
        requestRepository.Update(request);
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

    private async Task<Result<Request>> MapRequest(RequestCreateModel model, string createdBy)
    {
        if (model.AgencyId == Guid.Empty)
            return Result.Fail<Request>(ValidationMessages.RequiredMsg(ApiResources.Agency));
        if (!model.WorkerSalary.HasValue && !model.JobPositionRateId.HasValue)
            return Result.Fail<Request>(ValidationMessages.RequiredMsg(ApiResources.JobPosition));
        var validationResult = await requestCreateValidator.ValidateAsync(model);
        if (!validationResult.IsValid) return validationResult.ToResultFailure<Request>();
        SanitizeRichText(model);
        var rRequest = Request.AgencyCreateRequest(
            model.CompanyProfileId,
            model.LocationId.Value,
            model.StartAt,
            model.JobPositionRateId,
            finishAt: model.FinishAt,
            jobIsOnBranchOffice: model.JobIsOnBranchOffice,
            workersQuantity: model.WorkersQuantity,
            breakIsPaid: model.BreakIsPaid,
            durationTerm: model.DurationTerm,
            employmentType: model.EmploymentType,
            isPunchCardOptionEnabled: model.PunchCardOptionEnabled);
        if (!rRequest) return Result.Fail<Request>(rRequest.Errors);
        var entity = rRequest.Value;
        var rRates = await ApplyRates(entity, model);
        if (!rRates) return Result.Fail<Request>(rRates.Errors);
        entity.UpdateInternalRequirements(model.InternalRequirements);
        entity.UpdateResponsibilities(model.Responsibilities);
        entity.UpdateJobTitle(model.JobTitle);
        entity.UpdateBillingTitle(model.BillingTitle);
        entity.UpdateJobCosting(model.JobCosting);
        entity.UpdateRequirements(model.Requirements);
        entity.UpdateDescription(model.Description);
        entity.UpdateDurationBreak(model.DurationBreak);
        entity.UpdateHolidayIsPaid(model.HolidayIsPaid && await companyRepository.PaysHolidays(model.CompanyProfileId));
        entity.UpdateIncentive(model.Incentive, model.IncentiveDescription);
        if (model.Shift != null)
        {
            var rShift = entity.UpdateShift(model.Shift.ToShift());
            if (!rShift) return Result.Fail<Request>(rShift.Errors);
        }
        var rIsAsap = entity.UpdateIsAsap(model.IsAsap);
        if (!rIsAsap) return Result.Fail<Request>(rIsAsap.Errors);
        var rUsesRunners = entity.UpdateUsesRunners(model.UsesRunners);
        if (!rUsesRunners) return Result.Fail<Request>(rUsesRunners.Errors);
        entity.UpdateCreatedBy(createdBy ?? currentUserService.GetNickname());
        return Result.Ok(entity);
    }

    private async Task<Result> ApplyRates(Request request, RequestCreateModel model)
    {
        if (model.WorkerSalary.HasValue)
        {
            request.UseSalary(model.WorkerSalary.Value);
            return Result.Ok();
        }
        if (!model.JobPositionRateId.HasValue) return Result.Fail(ApiResources.InvalidJobPosition);
        var positionRate = await companyRepository.GetJobPosition(model.JobPositionRateId.Value);
        if (positionRate is null) return Result.Fail(ApiResources.InvalidJobPosition);
        request.UseJobPosition(positionRate);
        return Result.Ok();
    }

    public async Task<Result> BulkUpdateRecruiters(BulkRequestRecruiters model)
    {
        if (model?.Ids is null || !model.Ids.Any()) return Result.Ok();
        var recruiterIds = model.RecruiterIds?.Distinct().ToList() ?? [];
        await requestRepository.BulkReplaceRecruiters(model.Ids.Distinct(), recruiterIds, timeProvider.GetLocalNow().DateTime);
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> UpdateIsAsapRequests(RequestsQuickUpdate requestsQuickUpdate)
    {
        var requests = await requestRepository.GetRequests(requestsQuickUpdate.Ids);
        foreach (var request in requests)
        {
            request.OverrideIsAsap(requestsQuickUpdate.IsAsap);
        }
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> RejectWorker(Guid requestId, Guid workerProfileId, CommentsModel model)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail(ApiResources.RequestNotAvailable);
        var rejectedBy = currentUserService.GetNickname();
        var result = request.RejectWorker(workerProfileId, model.Comments, rejectedBy);
        if (!result) return result;
        requestRepository.Update(request);
        await requestRepository.SaveChangesAsync();
        var data = await notificationDataRepository.GetWorkerData(requestId, workerProfileId, NotificationType.WorkerHasBeenRejected.Id);
        if (data != null && data.EmailNotification)
        {
            var message = await razorViewToStringRenderer.RenderViewToStringAsync("/Views/Notifications/OnWorkerReject/WorkerTemplate.cshtml", data.JobTitle);
            await emailService.SendEmail(new EmailParams(data.WorkerEmail, $"You have been rejected in request {data.JobTitle}", message));
        }
        return Result.Ok();
    }

    public async Task<Result> FinishWorker(Guid requestId, Guid workerProfileId, FinishAssignmentModel model)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail(ApiResources.RequestNotAvailable);
        var result = request.FinishWorker(workerProfileId, model.LastDay, model.Reason, model.Comments, currentUserService.GetNickname());
        if (!result) return result;
        requestRepository.Update(request);
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> FinishAllWorkers(Guid requestId, FinishAssignmentModel model)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail(ApiResources.RequestNotAvailable);
        var result = request.FinishAllWorkers(model.LastDay, model.Reason, model.Comments, currentUserService.GetNickname());
        if (!result) return Result.Fail(result.Errors);
        requestRepository.Update(request);
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result<IEnumerable<RequestSourceDetailModel>>> GetRequestSources(Guid requestId)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail<IEnumerable<RequestSourceDetailModel>>(ApiResources.RequestNotAvailable);
        var sources = await requestRepository.GetRequestSources(requestId);
        return Result.Ok(sources.Select(s => new RequestSourceDetailModel
        {
            SourceId = s.SourceId,
            Value = s.Source?.Value,
            PublishedAt = s.PublishedAt,
            ExternalUrl = s.ExternalUrl
        }));
    }

    public async Task<AgencyRequestsPagedResponse> GetRequestsForAgency(IEnumerable<Guid> agencyIds, GetRequestForAgencyFilter filter)
    {
        var paged = await requestRepository.GetRequestsForAgency(agencyIds, filter);
        var summary = await requestRepository.GetRequestSourcesSummaryForAgency(agencyIds, filter);
        return new AgencyRequestsPagedResponse
        {
            PageIndex = paged.PageIndex,
            TotalPages = paged.TotalPages,
            TotalItems = paged.TotalItems,
            Items = paged.Items,
            JobBoardsSummary = summary
        };
    }

    public Task<ShiftModel> GetRequestShift(Guid requestId) => requestRepository.GetRequestShift(requestId);

    public async Task<RequestLookupModel> GetLookup(Guid companyProfileId, Guid? requestId)
    {
        var model = new RequestLookupModel();
        if (requestId.HasValue)
        {
            model.Request = await requestRepository.GetRequestDetailForAgency(requestId.Value);
            if (model.Request is null) return null;
            companyProfileId = model.Request.CompanyProfileId;
        }
        model.JobPositions = await companyRepository.GetJobPositions(companyProfileId);
        model.Locations = await companyRepository.GetCompanyLocations(c => c.CompanyProfileId == companyProfileId);
        model.Personnel = await agencyService.GetAgencyPersonnel([await companyRepository.GetAgencyId(companyProfileId)]);
        model.CompanyUsers = await companyRepository.GetAllCompanyUsers(companyProfileId);
        model.CompanyPaidHolidays = await companyRepository.PaysHolidays(companyProfileId);
        return model;
    }

    public async Task<ResultGenerateDocument<MemoryStream>> GetWorkersReportFile(Guid requestId)
    {
        var workers = await requestRepository.GetWorkersRequestByRequestId(requestId, new GetWorkersRequestFilter());
        return await mediator.Send(new GenerateWorkersReport(workers.Items));
    }

    public async Task<ResultGenerateDocument<MemoryStream>> GetBookedWorkersReportFile(IEnumerable<Guid> agencyIds, GetRequestForAgencyFilter filter)
    {
        var requestIds = requestRepository.GetAllRequestsForAgency(agencyIds, filter).Select(r => r.Id);
        var workers = await workerRepository.GetWorkersProfileBookedIn(agencyIds, requestIds);
        return await mediator.Send(new GenerateAgencyWorkersProfileReport(workers));
    }

    public async Task<Result> SetRequestSources(Guid requestId, IEnumerable<CreateRequestSourceModel> sources)
    {
        var request = await requestRepository.GetRequest(r => r.Id == requestId);
        if (request is null) return Result.Fail(ApiResources.RequestNotAvailable);
        var distinct = (sources ?? []).GroupBy(s => s.SourceId).Select(g => g.First()).ToList();
        await requestRepository.ReplaceRequestSources(requestId, distinct);
        await requestRepository.SaveChangesAsync();
        return Result.Ok();
    }

}
