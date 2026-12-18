using System.Text.RegularExpressions;

namespace GameEngine.Web;

/// <summary>
///     Decides which part of a game response the narrator speaks. This lives on the server, not in the
///     web client, because the narrate endpoint only accepts responses the server signed: the client sends
///     the raw response back untouched and the server chooses the words. The text is never treated as
///     markup - game prose can contain angle brackets (Planetfall's comm message ends "&lt;reepeet mesij&gt;").
/// </summary>
public static class NarrationScript
{
    /// <summary>
    ///     The response with its room-name line removed. The transcript shows the room name as a header,
    ///     but read aloud it sounds like an echo of the player's command ("go north" ... "North of House"),
    ///     so the voice starts with the description instead. Only a line that is exactly the room name goes,
    ///     matched without regard to case because the engine's location name and the printed header are
    ///     not always capitalised alike ("West Of House" / "West of House").
    /// </summary>
    public static string WithoutRoomName(string response, string? roomName)
    {
        var name = (roomName ?? string.Empty).Trim();
        if (name.Length == 0)
            return response;

        var line = new Regex($@"^[ \t]*{Regex.Escape(name)}[ \t]*\r?$\n?",
            RegexOptions.IgnoreCase | RegexOptions.Multiline);
        return line.Replace(response, string.Empty, 1);
    }

    /// <summary>
    ///     What to speak when a game opens: a new game, a restart, or a returning player's page load.
    ///     <list type="bullet">
    ///         <item>
    ///             A new game's response is the title block followed by the story's opening. The title block
    ///             (always the first paragraph) and the room-name line are skipped, so Zork starts at "You are
    ///             standing in an open field..." and Planetfall at its prologue, then the first room.
    ///         </item>
    ///         <item>
    ///             A returning player's response is their saved transcript, which begins with their first
    ///             command ("&gt; ..."). Only the room they are standing in is spoken.
    ///         </item>
    ///         <item>A fresh "look" begins with the room name and is spoken without it.</item>
    ///     </list>
    /// </summary>
    public static string OpeningDescription(string response, string? roomName)
    {
        var text = response.Replace("\r\n", "\n").Replace('\r', '\n');
        if (text.TrimStart().StartsWith('>'))
            return CurrentRoomDescription(text, roomName);

        var firstLine = text.TrimStart().Split('\n', 2)[0].Trim();
        var name = (roomName ?? string.Empty).Trim();
        if (name.Length > 0 && string.Equals(firstLine, name, StringComparison.OrdinalIgnoreCase))
            return WithoutRoomName(text, roomName).Trim();

        var paragraphs = Regex.Split(text, @"\n[ \t]*\n")
            .Select(paragraph => paragraph.Trim())
            .Where(paragraph => paragraph.Length > 0)
            .Skip(1);
        return WithoutRoomName(string.Join("\n\n", paragraphs), roomName).Trim();
    }

    /// <summary>
    ///     The paragraph after the last line that is exactly the room name, up to the next blank line;
    ///     empty when there is no such line.
    /// </summary>
    private static string CurrentRoomDescription(string text, string? roomName)
    {
        var name = (roomName ?? string.Empty).Trim();
        if (name.Length == 0)
            return string.Empty;

        var lines = text.Split('\n');
        var start = -1;
        for (var i = 0; i < lines.Length; i++)
            if (string.Equals(lines[i].Trim(), name, StringComparison.OrdinalIgnoreCase))
                start = i + 1;

        if (start < 0)
            return string.Empty;

        var paragraph = new List<string>();
        foreach (var line in lines.Skip(start))
        {
            if (line.Trim().Length == 0)
            {
                if (paragraph.Count > 0) break;
                continue;
            }

            paragraph.Add(line.Trim());
        }

        return string.Join("\n", paragraph);
    }
}
