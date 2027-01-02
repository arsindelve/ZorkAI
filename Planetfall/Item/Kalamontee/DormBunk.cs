using GameEngine.Item;
using Model.Interface;
using Planetfall.Location.Kalamontee.Dorm;

namespace Planetfall.Item.Kalamontee;

/// <summary>
///     The bunks as they stand in one dormitory. Each dorm has its own, so that each is honestly in its room and
///     within reach there; none of them keeps anything: getting in is getting into the <see cref="Bed" />.
/// </summary>
internal abstract class DormBunk : ItemBase, ISubLocation
{
    public override string[] NounsForMatching => Bed.Nouns;

    public override string Name => "Bed";

    public string LocationDescription => "You are lying in one of the bunk beds. ";

    public string GetIn(IContext context) => Repository.GetItem<Bed>().GetIn(context);

    public string GetOut(IContext context) => Repository.GetItem<Bed>().GetOut(context);
}

internal sealed class DormABunk : DormBunk;

internal sealed class DormBBunk : DormBunk;

internal sealed class DormCBunk : DormBunk;

internal sealed class DormDBunk : DormBunk;
