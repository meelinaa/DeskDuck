namespace DeskDuck.Core.Common;

/// <summary>Shortens texts without cutting a character in half.</summary>
public static class TextLength
{
    /// <summary>
    /// Cuts a text and marks the end. An emoji consists of two characters, and it is never cut in
    /// half; previously half of it could appear at the end of a chat title.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="maxLength">The longest text without the mark.</param>
    public static string Shorten(string text, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (text.Length <= maxLength)
            return text;

        int length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
        return $"{text.AsSpan(0, length).TrimEnd()} …";
    }

    /// <summary>Shortens a text that may be missing.</summary>
    /// <param name="text">The text, or <c>null</c>.</param>
    /// <param name="maxLength">The longest text without the mark.</param>
    public static string? Limit(string? text, int maxLength) => text is null ? null : Shorten(text, maxLength);
}
