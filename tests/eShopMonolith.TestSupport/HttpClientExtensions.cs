using System.Text.RegularExpressions;

namespace eShopMonolith.TestSupport;

public static partial class HttpClientExtensions
{
    /// <summary>Loads the login form (to get the anti-forgery cookie + token) and posts credentials.</summary>
    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, string email, string password) =>
        client.SubmitFormAsync("/Account/Login", new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["RememberMe"] = "false",
        });

    /// <summary>
    /// Both steps of a two-factor sign-in: the password (which redirects to the code page) and the code the
    /// authenticator app shows now. Returns the code step's response (a redirect on success).
    /// </summary>
    public static async Task<HttpResponseMessage> LoginWithCodeAsync(
        this HttpClient client, string email, string password, string authenticatorKey, string? returnUrl = null,
        bool rememberDevice = false)
    {
        var passwordStep = await client.SubmitFormAsync(
            returnUrl is null ? "/Account/Login" : $"/Account/Login?returnUrl={Uri.EscapeDataString(returnUrl)}", "/Account/Login",
            new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = password,
                ["RememberMe"] = "false",
                ["ReturnUrl"] = returnUrl ?? "",
            });
        var codePage = passwordStep.Headers.Location?.OriginalString;
        if (codePage is null || !codePage.StartsWith("/Account/LoginWithCode", StringComparison.Ordinal))
            return passwordStep; // not a two-factor account, or the password was wrong: the caller sees what happened

        return await client.SubmitFormAsync(codePage, "/Account/LoginWithCode", new Dictionary<string, string>
        {
            ["Code"] = Totp.Code(authenticatorKey),
            ["RememberMe"] = "false",
            ["RememberDevice"] = rememberDevice ? "true" : "false",
            ["ReturnUrl"] = returnUrl ?? "",
        });
    }

    /// <summary>
    /// GETs the page at <paramref name="path"/> to obtain the anti-forgery cookie and token,
    /// then POSTs <paramref name="fields"/> back to the same path, like a browser submitting the form.
    /// </summary>
    public static Task<HttpResponseMessage> SubmitFormAsync(
        this HttpClient client, string path, IReadOnlyDictionary<string, string> fields) =>
        client.SubmitFormAsync(path, path, fields);

    /// <summary>
    /// GETs <paramref name="pagePath"/> (the page that contains the form) for the anti-forgery token,
    /// then POSTs <paramref name="fields"/> to <paramref name="postPath"/>, e.g. the "Log out" button in the header.
    /// </summary>
    public static async Task<HttpResponseMessage> SubmitFormAsync(
        this HttpClient client, string pagePath, string postPath, IReadOnlyDictionary<string, string> fields)
    {
        var page = await client.GetStringAsync(pagePath);
        var token = AntiForgeryTokenRegex().Match(page).Groups[1].Value;
        if (string.IsNullOrEmpty(token))
            throw new InvalidOperationException($"Anti-forgery token not found on {pagePath}.");

        var form = new FormUrlEncodedContent(new Dictionary<string, string>(fields)
        {
            ["__RequestVerificationToken"] = token,
        });

        return await client.PostAsync(postPath, form);
    }

    /// <summary>
    /// GETs <paramref name="pagePath"/> for the anti-forgery token, then POSTs a multipart form with one file
    /// (field <paramref name="fieldName"/>) to <paramref name="postPath"/>, like a browser file upload.
    /// </summary>
    public static Task<HttpResponseMessage> UploadFileAsync(
        this HttpClient client, string pagePath, string postPath, string fieldName, string fileName, byte[] content, string contentType) =>
        client.SubmitMultipartFormAsync(
            pagePath, postPath, new Dictionary<string, string>(), new UploadedFile(fieldName, fileName, content, contentType));

    /// <summary>
    /// GETs <paramref name="pagePath"/> for the anti-forgery token, then POSTs <paramref name="fields"/> and an optional
    /// <paramref name="file"/> as a multipart form to <paramref name="postPath"/>: a form with a file input, sent the way a
    /// browser without JavaScript sends it.
    /// </summary>
    public static async Task<HttpResponseMessage> SubmitMultipartFormAsync(
        this HttpClient client, string pagePath, string postPath, IReadOnlyDictionary<string, string> fields, UploadedFile? file = null)
    {
        var page = await client.GetStringAsync(pagePath);
        var token = AntiForgeryTokenRegex().Match(page).Groups[1].Value;
        if (string.IsNullOrEmpty(token))
            throw new InvalidOperationException($"Anti-forgery token not found on {pagePath}.");

        using var form = new MultipartFormDataContent { { new StringContent(token), "__RequestVerificationToken" } };
        foreach (var (name, value) in fields)
            form.Add(new StringContent(value), name);

        if (file is not null)
        {
            var content = new ByteArrayContent(file.Content);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(file.ContentType);
            form.Add(content, file.FieldName, file.FileName);
        }

        return await client.PostAsync(postPath, form);
    }

    /// <summary>
    /// The value of the input called <paramref name="name"/> in a page, as the browser would send it back (decoded),
    /// e.g. the hidden concurrency token of an edit form. Empty if there is no such input.
    /// </summary>
    public static string InputValue(string html, string name) =>
        System.Net.WebUtility.HtmlDecode(
            Regex.Match(html, $"""<input[^>]*\bname="{Regex.Escape(name)}"[^>]*\bvalue="([^"]*)" """.TrimEnd()).Groups[1].Value);

    [GeneratedRegex("""name="__RequestVerificationToken"[^>]*value="([^"]+)" """)]
    private static partial Regex AntiForgeryTokenRegex();
}
