using System.Text.RegularExpressions;

namespace Krikbuzz.Api.Services;

public static class AiPrivacyService
{
    public static bool ContainsPersonalInformation(
        string text)
    {
        return Regex.IsMatch(
            text,
            @"[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}",
            RegexOptions.IgnoreCase)
            || Regex.IsMatch(
                text,
                @"(?<!\d)(?:\+?\d[\s().-]*){10,15}(?!\d)")
            || Regex.IsMatch(
                text,
                @"\b(?:password|api[_ -]?key|aadhaar|passport|otp)\b",
                RegexOptions.IgnoreCase);
    }
}
