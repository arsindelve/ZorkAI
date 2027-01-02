using Planetfall.Item.Kalamontee;
namespace Planetfall.Location.Kalamontee.Dorm;

internal class DormC : DormBase
{
    public override string Name => "Dorm C";

    protected override DormBunk Bunk => Repository.GetItem<DormCBunk>();

    protected override Dictionary<Direction, MovementParameters> Map(IContext context)
    {
        return new Dictionary<Direction, MovementParameters>
        {
            { Direction.N, Go<DormCorridor>() },
            { Direction.S, Go<SanfacC>() }
        };
    }
}