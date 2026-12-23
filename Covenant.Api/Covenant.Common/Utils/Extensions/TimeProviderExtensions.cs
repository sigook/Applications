using GeoTimeZone;

namespace Covenant.Common.Utils.Extensions;

public static class TimeProviderExtensions
{
    extension(TimeProvider timeProvider)
    {
        public DateTimeOffset GetLocalNow(double latitude, double longitude)
        {
            var iana = TimeZoneLookup.GetTimeZone(latitude, longitude);
            var zone = TimeZoneInfo.FindSystemTimeZoneById(iana.Result);
            return TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone);
        }

        public DateTimeOffset? GetLocalNow(string timeZoneId)
        {
            if (string.IsNullOrWhiteSpace(timeZoneId) || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone))
                return null;
            return TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone);
        }
    }
}
