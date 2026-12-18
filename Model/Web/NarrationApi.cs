namespace Model.Web;

/// <summary>
///     A game response the web client wants spoken in the narrator's voice: the raw <see cref="Response" />
///     and <see cref="LocationName" /> exactly as the server sent them, with the <see cref="Token" /> that
///     came on that <see cref="GameResponse" />. The server decides what of it to speak (see
///     <c>NarrationScript</c>), so the client never sends free text.
/// </summary>
/// <param name="Opening">
///     True for a new game, a restart or a returning player's page load: only the room the player is in is
///     spoken, not the title block or the old transcript.
/// </param>
public record NarrationRequest(string Response, string? LocationName, string? Token, bool Opening = false);

/// <summary>
///     The spoken audio, base64-encoded in JSON rather than returned as a binary body: API Gateway's REST
///     proxy only passes binary responses through when the API declares binary media types, and this
///     keeps the endpoint working on the existing stacks with no infrastructure change.
/// </summary>
public record NarrationResponse(string Audio, string ContentType);
