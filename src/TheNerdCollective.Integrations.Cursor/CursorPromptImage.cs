// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Cursor;

public sealed record CursorPromptImage(byte[] Data, string MimeType)
{
    public static CursorPromptImage FromBytes(byte[] data, string mimeType) => new(data, mimeType);

    public static CursorPromptImage FromReadOnlyMemory(ReadOnlyMemory<byte> data, string mimeType) =>
        new(data.ToArray(), mimeType);
}