namespace Covenant.Common.Utils.Extensions;

public static class BoolExtensions
{
    extension(bool value)
    {
        public string YesOrNo() => value ? "Yes" : "No";
    }
}
