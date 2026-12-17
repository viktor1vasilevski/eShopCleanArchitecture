namespace eShopMonolith.TestSupport;

/// <summary>A file in a multipart form, as a browser sends it: the name and content type are the browser's claim.</summary>
public sealed record UploadedFile(string FieldName, string FileName, byte[] Content, string ContentType);
