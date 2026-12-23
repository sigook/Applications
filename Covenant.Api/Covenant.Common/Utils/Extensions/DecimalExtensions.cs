using System.Globalization;

namespace Covenant.Common.Utils.Extensions;

public static class DecimalExtensions
{
    extension(decimal value)
    {
        public decimal DefaultMoneyRound() => Math.Round(value, 2);
        public decimal Add(decimal other) => decimal.Add(value, other);
        public string ToUsMoney() => string.Format(new CultureInfo("en-US"), "{0:C}", value);
        public string ToCaMoney() => string.Format(new CultureInfo("en-CA"), "{0:C}", value);
        public string ToAmount() => value.ToString("0.00", CultureInfo.InvariantCulture);
    }
}
