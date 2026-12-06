using System.Collections.Generic;
using BitCraft.Spacetime;
using RishUI;
using Roots;

namespace BitCraft.UI.Randy.WorldSpace
{
    public partial class TimedResourceLabels : RishElement<TimedResourceLabelsProps>, IMountingListener
    {
        private HashSet<ulong> TimedResources { get; } = new();

        void IMountingListener.ElementDidMount()
        {
            SpacetimeService.conn.Db.ResourceState.OnInsert += OnTimedResourceInsert;
            SpacetimeService.conn.Db.ResourceState.OnUpdate += OnTimedResourceUpdate;
            SpacetimeService.conn.Db.ResourceState.OnDelete += OnTimedResourceDelete;

            Setup();
        }

        void IMountingListener.ElementWillUnmount()
        {
            SpacetimeService.conn.Db.ResourceState.OnInsert -= OnTimedResourceInsert;
            SpacetimeService.conn.Db.ResourceState.OnUpdate -= OnTimedResourceUpdate;
            SpacetimeService.conn.Db.ResourceState.OnDelete -= OnTimedResourceDelete;

            TimedResources.Clear();
        }

        protected override Element Render()
        {
            if (!Props.showTooltips && Props.hoveredEntityId == 0)
            {
                return Element.Null;
            }

            var children = new Children();
            if (Props.showTooltips)
            {
                foreach (var entityId in TimedResources)
                {
                    children.Add(Label.Create(
                        key: entityId,
                        entityId: entityId,
                        hovered: entityId == Props.hoveredEntityId));
                }
            }

            var hoveredId = Props.hoveredEntityId;
            if (hoveredId != 0 && !(Props.showTooltips && TimedResources.Contains(hoveredId)) &&
                ResourceState.Get(hoveredId)?.Resource?.Name is { Length: > 0 } name)
            {
                children.Add(WorldLabel.Create(
                    key: hoveredId,
                    entityId: hoveredId,
                    show: true,
                    yOffset: 4,
                    content: new WorldLabelContent { title = name }));
            }

            return Div.Create(name: "timed-resource-labels", className: "absolute-fill", children: children);
        }

        private void Setup()
        {
            foreach (var state in SpacetimeService.conn.Db.ResourceState.Iter())
            {
                if (state.Resource?.ShowTimeLeft == true)
                {
                    Add(state.EntityId);
                }
            }
        }

        private void OnTimedResourceInsert(EventContext dbEvent, ResourceState insertedValue)
        {
            if (insertedValue.Resource?.ShowTimeLeft == true)
            {
                Add(insertedValue.EntityId);
            }
        }

        private void OnTimedResourceUpdate(EventContext eventContext, ResourceState oldValue, ResourceState newValue)
        {
            if (newValue.Resource?.ShowTimeLeft == true)
            {
                Add(newValue.EntityId);
            }
        }

        private void OnTimedResourceDelete(EventContext dbEvent, ResourceState deletedValue) => Remove(deletedValue.EntityId);

        private void Add(ulong entityId)
        {
            if (TimedResources.Add(entityId))
            {
                Dirty();
            }
        }

        private void Remove(ulong entityId)
        {
            if (TimedResources.Remove(entityId))
            {
                Dirty();
            }
        }
    }

    [RishValueType]
    public struct TimedResourceLabelsProps
    {
        public bool showTooltips;
        public ulong hoveredEntityId;
    }
}