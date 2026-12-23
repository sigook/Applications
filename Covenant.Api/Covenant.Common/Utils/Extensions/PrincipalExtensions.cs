using Covenant.Common.Constants;
using System.Security.Claims;
using System.Security.Principal;

namespace Covenant.Common.Utils.Extensions;

public static class PrincipalExtensions
{
    extension(IPrincipal user)
    {
        public bool IsCompanyUser() => user.IsInRole(CovenantConstants.Role.CompanyUser);

        public bool IsAgencyStaff() => CovenantConstants.Role.AgencyStaff.Any(user.IsInRole);

        public bool IsAdmin() => CovenantConstants.Role.AdminAccess.Any(user.IsInRole);

        public bool IsSales() => user.IsInRole(CovenantConstants.Role.Sales);

        public bool IsSuperAdmin() => user.IsInRole(CovenantConstants.Role.SuperAdmin);
    }

    extension(ClaimsPrincipal user)
    {
        public string GetSubject() =>
            user.FindFirst(IdentityClaims.Subject)?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        public Guid GetCompanyId() =>
            ParseId(user.IsCompanyUser() ? user.FindFirst(CovenantConstants.CompanyId)?.Value : user.GetSubject());

        public Guid GetAgencyId() =>
            ParseId(user.IsAgencyStaff() ? user.FindFirst(CovenantConstants.AgencyId)?.Value : user.GetSubject());

        public List<Guid> GetAgencyIds()
        {
            if (!user.IsAgencyStaff()) return [];

            var agencyIdsClaim = user.FindFirst(CovenantConstants.AgencyIds);
            if (agencyIdsClaim is null)
            {
                var agencyId = user.GetAgencyId();
                return agencyId != Guid.Empty ? [agencyId] : [];
            }

            return [.. agencyIdsClaim.Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(id => ParseId(id.Trim()))
                .Where(id => id != Guid.Empty)];
        }

        public string GetNickname() =>
            user.FindFirst("nickname")?.Value ?? user.Identity.Name ?? user.FindFirst("name")?.Value;

        public Guid GetUserId()
        {
            user.TryGetUserId(out Guid id);
            return id;
        }

        public bool TryGetUserId(out Guid id)
        {
            id = Guid.Empty;
            string sub = user.GetSubject();
            if (string.IsNullOrEmpty(sub)) return false;
            return Guid.TryParse(sub, out id);
        }
    }

    private static Guid ParseId(string value) => Guid.TryParse(value, out Guid id) ? id : Guid.Empty;
}
