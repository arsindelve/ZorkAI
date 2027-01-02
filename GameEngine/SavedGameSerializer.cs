using System.Reflection;
using Model.Interface;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace GameEngine;

/// <summary>
///     Turns a game in progress into the text that is saved, and back. Saves name their types and properties,
///     so renaming or moving a saved type breaks every game in progress.
/// </summary>
internal static class SavedGameSerializer
{
    /// <summary>The world (every item and location) and the player's context, as JSON with type and reference metadata.</summary>
    public static string Save<TContext>(TContext context) where TContext : IContext, new()
    {
        var savedGame = Repository.Save<TContext>();
        savedGame.Context = context;
        return JsonConvert.SerializeObject(savedGame, Settings());
    }

    /// <summary>Puts the saved world back into the <see cref="Repository" /> and returns the saved context.</summary>
    public static TContext Restore<TContext>(string data) where TContext : IContext, new()
    {
        var savedGame = JsonConvert.DeserializeObject<SavedGame<TContext>>(data, Settings());
        var allItems = savedGame?.AllItems ?? throw new ArgumentException();
        var allLocations = savedGame.AllLocations ?? throw new ArgumentException();

        Repository.Restore(allItems, allLocations);

        return savedGame.Context ?? throw new ArgumentException();
    }

    private static JsonSerializerSettings Settings()
    {
        return new JsonSerializerSettings
        {
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
            TypeNameHandling = TypeNameHandling.All,
            PreserveReferencesHandling = PreserveReferencesHandling.Objects,
            ContractResolver = new DoNotSerializeReadOnlyPropertiesResolver(),
            ConstructorHandling = ConstructorHandling.AllowNonPublicDefaultConstructor,
            // Replace collections during deserialization instead of adding to them.
            // This prevents items from accumulating in Items lists across session restores.
            ObjectCreationHandling = ObjectCreationHandling.Replace
        };
    }
}

/// <summary>
/// A custom resolver used to modify the serialization behavior of JSON objects
/// to exclude read-only properties. Extends <see cref="DefaultContractResolver" />
/// and provides a mechanism to exclude non-writable properties from being serialized.
/// </summary>
/// <remarks>
/// This class is useful for scenarios where serialization of read-only properties
/// is not desired, such as when saving the state of objects or generating JSON
/// responses to ensure only editable or writable properties are included.
/// This is achieved by overriding the <see cref="CreateProperty" /> method and adjusting
/// the serialization behavior based on property writability.
/// </remarks>
public class DoNotSerializeReadOnlyPropertiesResolver : DefaultContractResolver
{
    protected override JsonProperty CreateProperty(
        MemberInfo member,
        MemberSerialization memberSerialization
        )
    {
        var property = base.CreateProperty(member, memberSerialization);

        if (!property.Writable) property.ShouldSerialize = _ => false;

        return property;
    }
}
