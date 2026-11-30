using System.Diagnostics.CodeAnalysis;

namespace DeskDuck.Core.Common;

/// <summary>Recognizes web addresses.</summary>
public static class WebAddress
{
    /// <summary>
    /// Reads a complete http or https address. The [Url] attribute is not enough: it only checks how the
    /// text starts and accepts "http://" without a host.
    /// </summary>
    /// <param name="text">The text to read.</param>
    /// <param name="address">The address.</param>
    /// <returns><c>false</c> when the text is not a web address.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out Uri? address)
    {
        if (Uri.TryCreate(text, UriKind.Absolute, out address)
            && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp))
        {
            return true;
        }

        address = null;
        return false;
    }
}
