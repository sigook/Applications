namespace Covenant.Common.Models.Requests;

public record SendInvitationJob(Guid RequestId, string Nickname, IReadOnlyCollection<Guid> CityIds = null);

public record InvitationSentResult(int WorkersSentCount, int CandidatesSentCount, int NumberId, string JobTitle);
