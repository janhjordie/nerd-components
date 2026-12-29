// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Gemini;

/// <summary>
/// A single part of a Gemini <c>contents[].parts[]</c> payload (text or inline image).
/// </summary>
public abstract record GeminiContentPart
{
    public sealed record TextPart(string Text) : GeminiContentPart;

    public sealed record InlineImagePart(byte[] Data, string MimeType) : GeminiContentPart;

    public static GeminiContentPart FromText(string text) => new TextPart(text);

    public static GeminiContentPart InlineImage(byte[] data, string mimeType) => new InlineImagePart(data, mimeType);

    public static GeminiContentPart InlineImage(ReadOnlyMemory<byte> data, string mimeType) =>
        new InlineImagePart(data.ToArray(), mimeType);
}