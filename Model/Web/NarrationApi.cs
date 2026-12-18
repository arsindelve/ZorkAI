namespace Model.Web;

/// <summary>Text the web client wants spoken in the narrator's voice.</summary>
public record NarrationRequest(string Text);

/// <summary>
///     The spoken audio, base64-encoded in JSON rather than returned as a binary body: API Gateway's REST
///     proxy only passes binary responses through when the API declares binary media types, and this
///     keeps the endpoint working on the existing stacks with no infrastructure change.
/// </summary>
public record NarrationResponse(string Audio, string ContentType);
