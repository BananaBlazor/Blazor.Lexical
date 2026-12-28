namespace Blazor.Lexical;

/// <summary>
/// Thrown by the <see cref="LexicalEditor"/> <c>Get*Async</c> readers when the document
/// is larger than <see cref="LexicalEditor.MaxContentBytes"/>. Carries the sizes only,
/// never any of the content.
/// </summary>
/// <param name="contentBytes">The document's size in UTF-8 bytes.</param>
/// <param name="maxContentBytes">The cap it exceeded.</param>
public sealed class LexicalContentTooLargeException(long contentBytes, long maxContentBytes)
    : InvalidOperationException(
        $"The editor content is {contentBytes} bytes, over the {maxContentBytes}-byte limit " +
        $"set by {nameof(LexicalEditor)}.{nameof(LexicalEditor.MaxContentBytes)}.")
{
    /// <summary>The document's size in UTF-8 bytes, in the format that was requested.</summary>
    public long ContentBytes { get; } = contentBytes;

    /// <summary>The <see cref="LexicalEditor.MaxContentBytes"/> in force for the read.</summary>
    public long MaxContentBytes { get; } = maxContentBytes;
}
