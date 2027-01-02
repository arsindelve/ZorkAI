using GameEngine.Item;
using Model.Interface;
using Utilities;

namespace Planetfall.Item.Kalamontee;

/// <summary>
///     The bunk the player is lying in: it is in <see cref="BedLocation" />, the place being in bed is, and holds the
///     one fact of whether the player is in bed. The bunks a player sees standing in a dormitory are
///     <see cref="DormBunk" />s, one to a dorm, which get the player in and out through this.
///     <para>
///         One bed object used to be put into all four dorms. An object is in one place, so it belonged to whichever
///         dorm was built last, and in the other three "board the bed" found nothing to board; lying in it, it was
///         out of reach too.
///     </para>
/// </summary>
internal class Bed : ItemBase, ISubLocation
{
    /// <summary>What a bunk is called, here and standing in a dorm.</summary>
    internal static readonly string[] Nouns = ["bed", "bunk", "bunks"];

    public override string[] NounsForMatching => Nouns;

    public override string Name => "Bed";

    public string LocationDescription => "You are lying in one of the bunk beds. ";

    [UsedImplicitly]
    public bool PlayerInBed { get; set; }

    public string GetIn(IContext context)
    {
        if (!(context is PlanetfallContext planetfallContext))
            return "You can't get in the bed right now. ";

        // Being in bed is being in the bed's own place. The dorm used to move the player there itself, for the
        // phrases it knew, so any other way of asking said "You are now in bed." and left the player standing.
        if (context.CurrentLocation is BedLocation && PlayerInBed)
            return "You're already in the bed. ";

        if (context.CurrentLocation is not BedLocation)
        {
            var inBed = Repository.GetLocation<BedLocation>();
            inBed.ParentLocation = context.CurrentLocation;
            context.CurrentLocation = inBed;
        }

        PlayerInBed = true;

        // If player is tired, queue the fall asleep interrupt
        if (planetfallContext.Tired > TiredLevel.WellRested)
        {
            planetfallContext.SleepNotifications.QueueFallAsleep(planetfallContext.CurrentTime);
            return "Ahhh...the bed is soft and comfortable. You should be asleep in short order. ";
        }

        return "You are now in bed. ";
    }

    public string GetOut(IContext context)
    {
        if (!(context is PlanetfallContext planetfallContext))
            return "You climb out of the bed. ";

        // Cannot leave if falling asleep is queued
        if (planetfallContext.SleepNotifications.FallAsleepQueued)
        {
            return "How could you suggest such a thing when you're so tired and this bed is so comfy? ";
        }

        PlayerInBed = false;
        return "You climb out of the bed. ";
    }
}
