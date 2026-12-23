namespace Covenant.Common.Models.Chats;

public record ChatCompanyRequestResult(Guid? RequestId, IReadOnlyList<string> MatchedCompanies, string Reason, string RecognizedBy = null, bool WorkAddressNeeded = false)
{
    public static ChatCompanyRequestResult NoMatch { get; } = new(null, [], null);

    public static ChatCompanyRequestResult AskWorkAddress { get; } = new(null, [], null, WorkAddressNeeded: true);

    public static ChatCompanyRequestResult Created(Guid requestId, string company, string recognizedBy) => new(requestId, [company], null, recognizedBy);

    public static ChatCompanyRequestResult NotCreated(IReadOnlyList<string> companies, string reason, string recognizedBy) => new(null, companies, reason, recognizedBy);
}
