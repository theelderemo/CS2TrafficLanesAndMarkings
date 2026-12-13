using Unity.Entities;
using TrafficLanesMarkings.Systems.Emission;

namespace TrafficLanesMarkings.Components
{
    /// <summary>
    /// Tag on every stripe sublane spawned by <see cref="MarkingFillEmissionSystem"/>, keyed by
    /// <c>(node, areaIndex, stripeIndex, passIndex)</c>, the fill counterpart of
    /// <see cref="TLMSegmentLink"/>. Not serialized, for the same reason: a load brings the
    /// sublanes back untagged, the area topology rebuilds every node after a load and tags it
    /// Updated, and CustomSecondaryLaneSystem then removes the node's old lanes.
    /// </summary>
    public struct TLMFillLink : IComponentData
    {
        public Entity node;
        public int areaIndex;
        public int stripeIndex;
        public int passIndex;
    }

    /// <summary>
    /// Tag on every sublane spawned by <see cref="AutoMarkingSystem"/>, keyed by
    /// <c>(node, itemIndex, bank)</c>; <c>hash</c> is the item's style and geometry, so a
    /// changed item is replaced. Not serialized: the system works every junction out again
    /// after a load, and untagged copies go with the node's other lanes when it is rebuilt.
    /// </summary>
    public struct TLMAutoLink : IComponentData
    {
        public Entity node;
        public int itemIndex;
        public int bank;
        public int hash;
    }
}
