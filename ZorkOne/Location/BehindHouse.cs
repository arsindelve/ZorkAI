using GameEngine;
using GameEngine.IntentEngine;
using GameEngine.Location;
using Model.AIGeneration;
using Model.Intent;
using Model.Interface;
using Model.Item;
using Model.Movement;

namespace ZorkOne.Location;

public class BehindHouse : LocationBase
{
    public override string Name => "Behind House";

    public override string[] NounsForMatching => ["backyard", "back yard"];

    protected override string GetContextBasedDescription(IContext context)
    {
        return $"You are behind the white house. A path leads into the forest to the east. In one corner " +
               $"of the house there is a small window which is {(Repository.GetItem<KitchenWindow>().IsOpen ? "open" : "slightly ajar")}. ";
    }

    protected override Dictionary<Direction, MovementParameters> Map(IContext context)
    {
        MovementParameters enterKitchen = new()
        {
            // "enter window" resolves the window to this exit (DoorReroute). (issue #262)
            GatingItem = Repository.GetItem<KitchenWindow>(),
            CanGo = _ => Repository.GetItem<KitchenWindow>().IsOpen,
            CustomFailureMessage = "The kitchen window is closed. ",
            Location = Repository.GetLocation<Kitchen>(),
            // From out here the way through the window is the way into the house: the original sends
            // "enter the house" to the Kitchen from this room (WHITE-HOUSE-F, zork1/1actions.zil:117-123).
            // Declared on the exit rather than as a Kitchen synonym so the house names the Kitchen only
            // from this side - and only here does it outrank "North of House" / "South of House".
            DestinationAliases = ["house", "white house"]
        };

        return new Dictionary<Direction, MovementParameters>
        {
            {
                Direction.E, new MovementParameters { Location = GetLocation<ClearingBehindHouse>() }
            },
            {
                Direction.S, new MovementParameters { Location = GetLocation<SouthOfHouse>() }
            },
            {
                Direction.N, new MovementParameters { Location = GetLocation<NorthOfHouse>() }
            },
            {
                Direction.W, enterKitchen
            },
            {
                Direction.In, enterKitchen
            }
        };
    }

    public override void Init()
    {
        StartWithItem<KitchenWindow>();
    }
}