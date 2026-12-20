using System.Xml;

namespace MuSync.Shared.Extensions;

public static class StringExtensions
{
    public static int? ToDurationSeconds(this string? isoDuration)
    {
        if (string.IsNullOrWhiteSpace(isoDuration))
        {
            return null;
        }

        try
        {
            return (int)XmlConvert.ToTimeSpan(isoDuration).TotalSeconds;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
