using System.Collections;
using System.Runtime.CompilerServices;

namespace Model.AIParsing;

/// <summary>
/// The list parser's answer to a take or drop command: the names of what the player wants, and whether they want
/// a single object. With one object wanted and several named, the words fit each of them and only the player can
/// say which ("the knife", with a rusty one and a nasty one in reach).
/// </summary>
[CollectionBuilder(typeof(TakeDropNames), nameof(Of))]
public sealed class TakeDropNames(IEnumerable<string> names, bool oneObject = false) : IEnumerable<string>
{
    public string[] Names { get; } = names.ToArray();

    /// <summary>The player wants exactly one object, however many names fit their words.</summary>
    public bool OneObject { get; } = oneObject;

    public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)Names).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => Names.GetEnumerator();

    /// <summary>Names alone, as a collection expression writes them: nothing said about how many are wanted.</summary>
    public static TakeDropNames Of(ReadOnlySpan<string> names) => new(names.ToArray());

    public static implicit operator TakeDropNames(string[] names) => new(names);
}
