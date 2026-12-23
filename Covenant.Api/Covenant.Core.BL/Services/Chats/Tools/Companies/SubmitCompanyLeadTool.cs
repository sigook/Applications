using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Interfaces;
using Covenant.Common.Models.Chats;
using Covenant.Common.Utils.Extensions;
using Covenant.Common.Models.Notifications;
using Covenant.Common.Repositories.Chats;
using Covenant.Core.BL.Interfaces.Chats.Tools;
using FluentValidation;
using System.Text.Json;
using Covenant.Core.BL.Interfaces.Chats.Tools.Companies;

namespace Covenant.Core.BL.Services.Chats.Tools.Companies;

public class SubmitCompanyLeadTool(
    IChatRepository chatRepository,
    IChatCompanyRequestService chatCompanyRequestService,
    IValidator<CompanyLeadModel> companyLeadValidator,
    IRazorViewToStringRenderer razorViewToStringRenderer,
    IEmailService emailService,
    TimeProvider timeProvider) : IChatTool
{
    public const string Name = "submit_company_lead";
    public const string CompanyLeadView = "/Views/Website/Lead/Detail.cshtml";
    public const string CompanyLeadSent = "The staffing request was sent to the team. Tell the visitor that a team member will contact them, and do not send it again.";
    public const string CompanyLeadAlreadySent = "A staffing request was already sent in this conversation. Do not send another one; tell the visitor the team already has it.";
    public const string WorkAddressNeeded = "The staffing request was not sent yet. Ask the visitor for the street address or postal code of the place where the work happens, then call this tool again with work_address. If the visitor cannot give it, call the tool again with work_address set to unknown.";
    public const string CompanyLeadNotSent = "The staffing request could not be sent. Apologize and ask the visitor to use the contact form on this website instead.";

    public ChatToolDefinition Definition { get; } = new(
        Name,
        "Sends a company's staffing request to the team, who will contact the company personally. Call it once, only after the visitor has confirmed the details and agreed to be contacted. It fails when a required field is missing or the email address is not valid.",
        [
            new("company_name", ChatToolParameter.StringType, "Name of the company that needs staff.", true),
            new("contact_name", ChatToolParameter.StringType, "Full name of the person to contact.", true),
            new("email", ChatToolParameter.StringType, "Email address of the contact person.", true),
            new("phone", ChatToolParameter.StringType, "Phone number of the contact person, if they gave one.", false),
            new("industry", ChatToolParameter.StringType, "Industry of the company, for example logistics or manufacturing.", false),
            new("position", ChatToolParameter.StringType, "Job position or positions the company needs to fill.", true),
            new("workers_needed", ChatToolParameter.IntegerType, "How many workers the company needs.", true),
            new("city", ChatToolParameter.StringType, "City and province or state where the work takes place.", true),
            new("work_address", ChatToolParameter.StringType, "Street address or postal code of the place where the work happens, if the visitor gave it.", false),
            new("start_date", ChatToolParameter.StringType, "First day of work as YYYY-MM-DD when the visitor gave a date you can resolve; otherwise their own words.", false),
            new("shift", ChatToolParameter.StringType, "Working days and hours, if the visitor gave them.", false),
            new("notes", ChatToolParameter.StringType, "Anything else the visitor said that the team should know: duration, requirements.", false)
        ]);

    public string FailureMessage => CompanyLeadNotSent;

    public async Task<ChatToolResult> Execute(ChatConversation conversation, IReadOnlyDictionary<string, JsonElement> input)
    {
        if (conversation.CompanyLeadSubmittedAt is not null) return ChatToolResult.Error(CompanyLeadAlreadySent);

        var lead = new CompanyLeadModel
        {
            CompanyName = input.Text("company_name"),
            ContactName = input.Text("contact_name"),
            Email = input.Text("email"),
            Phone = input.Text("phone"),
            Industry = input.Text("industry"),
            Position = input.Text("position"),
            WorkersNeeded = input.Number("workers_needed"),
            City = input.Text("city"),
            WorkAddress = input.Text("work_address"),
            StartDate = input.Text("start_date"),
            Shift = input.Text("shift"),
            Notes = input.Text("notes")
        };
        var validation = await companyLeadValidator.ValidateAsync(lead);
        if (!validation.IsValid)
        {
            return ChatToolResult.Error($"The request was not sent. Ask the visitor to correct this: {string.Join(" ", validation.Errors.Select(e => e.ErrorMessage))}");
        }

        var now = timeProvider.GetLocalNow().DateTime;
        var request = await chatCompanyRequestService.TryCreateRequest(lead, conversation.Id);
        if (request.WorkAddressNeeded) return ChatToolResult.Error(WorkAddressNeeded);
        if (request.RequestId.HasValue)
        {
            conversation.MarkCompanyRequestCreated(request.RequestId.Value, now);
            await chatRepository.SaveChangesAsync();
            return ChatToolResult.Ok(CompanyLeadSent);
        }

        var body = await razorViewToStringRenderer.RenderViewToStringAsync(CompanyLeadView, new CompanyLeadEmailModel
        {
            Site = conversation.Site,
            Lead = lead,
            MatchedCompanies = request.MatchedCompanies,
            RequestNotCreatedReason = request.Reason,
            RecognizedBy = request.RecognizedBy,
            Transcript = conversation.Messages
                .OrderBy(m => m.CreatedAt)
                .ThenBy(m => m.Role)
                .Select(m => new ChatPromptMessage(m.Role, m.Content))
                .ToList()
        });
        var sent = await emailService.SendEmail(new EmailParams(string.Empty, $"Staffing request from {lead.CompanyName}", body)
        {
            EmailSettingName = conversation.Site == ChatSite.Sigook ? EmailSettingName.SigookNotification : EmailSettingName.CovenantNotification
        });
        if (!sent) return ChatToolResult.Error(CompanyLeadNotSent);

        conversation.MarkCompanyLeadSubmitted(now);
        await chatRepository.SaveChangesAsync();
        return ChatToolResult.Ok(CompanyLeadSent);
    }
}
