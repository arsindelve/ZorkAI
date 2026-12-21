using System.Text.Json;
using System.Text.Json.Serialization;
using Model.Item;
using Model.Location;
using Planetfall;
using ZorkOne;

namespace IntegrationTests.Pronouns;

/// <summary>
///     A session typed into the whole engine, and how the game must stand at the end of it. Items and rooms are named by
///     their class. See <c>Pronouns/README.md</c>.
/// </summary>
/// <param name="Holding">What the player has at the start, and nothing else.</param>
/// <param name="Here">What is put in the room, besides what is always there.</param>
/// <param name="There">What is put in other rooms.</param>
/// <param name="Opened">Containers that are open at the start.</param>
/// <param name="Held">What the player must be holding at the end, exactly: any one of these lists.</param>
/// <param name="In">What must be in each of these containers at the end, among other things.</param>
/// <param name="On">Whether each of these is switched on at the end.</param>
/// <param name="Open">Whether each of these is open at the end.</param>
/// <param name="EndsIn">The room the player must be in at the end.</param>
/// <param name="AnswersForUnknown">Whether the last reply must answer for something the game has never heard of.</param>
public sealed record PronounSession(
    string Id,
    string Game,
    IReadOnlyList<string> Categories,
    string Room,
    IReadOnlyList<string> Holding,
    IReadOnlyList<string> Here,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? There,
    IReadOnlyList<string>? Opened,
    IReadOnlyList<string> Commands,
    IReadOnlyList<IReadOnlyList<string>> Held,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? In,
    IReadOnlyDictionary<string, bool>? On,
    IReadOnlyDictionary<string, bool>? Open,
    string? EndsIn,
    bool? AnswersForUnknown)
{
    public override string ToString() => Id;

    [JsonIgnore]
    public IEnumerable<string> ItemNames => Holding.Concat(Here).Concat(Held.SelectMany(h => h))
        .Concat(There?.Values.SelectMany(i => i) ?? []).Concat(Opened ?? [])
        .Concat(In?.Keys ?? []).Concat(In?.Values.SelectMany(i => i) ?? [])
        .Concat(On?.Keys ?? []).Concat(Open?.Keys ?? []).Distinct();

    [JsonIgnore]
    public IEnumerable<string> RoomNames =>
        new[] { Room }.Concat(There?.Keys ?? []).Concat(EndsIn is null ? [] : [EndsIn]).Distinct();

    public Type ItemType(string name) => Find<IItem>(name);

    public Type RoomType(string name) => Find<ILocation>(name);

    /// <summary>Every room of the game.</summary>
    [JsonIgnore]
    public IEnumerable<Type> AllRooms => All<ILocation>();

    private Type Find<T>(string name) => All<T>().Single(t => t.Name == name);

    private IEnumerable<Type> All<T>() =>
        (Game == "zork1" ? typeof(ZorkI) : typeof(PlanetfallGame)).Assembly.GetTypes()
        .Where(t => !t.IsAbstract && typeof(T).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) is not null);
}

/// <summary>Loads the sessions.</summary>
public static class PronounPlayCorpus
{
    private static readonly Lazy<IReadOnlyList<PronounSession>> Sessions = new(() =>
        JsonSerializer.Deserialize<List<PronounSession>>(
            File.ReadAllText(Path.Combine(PronounCorpus.Directory, "play.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
                { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })!);

    public static IReadOnlyList<PronounSession> All => Sessions.Value;
}
