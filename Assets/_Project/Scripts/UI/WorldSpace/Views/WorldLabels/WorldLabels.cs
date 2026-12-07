using RishUI;
using Roots;
using Sappy;

namespace BitCraft.UI.Randy.WorldSpace
{
    public partial class WorldLabels : RishElement<NoProps, WorldLabelsState>, IMountingListener
    {
        void IMountingListener.ElementDidMount()
        {
            MouseHover.OnEntityHovered.Add(Sappy.OnEntityHovered);
            UserPrefs.ShowLabelsOnHover.ValueChanged += SappyState.SetShowOnHover;
            WorldspaceTooltipInput.OnActiveChanged += SappyState.SetIsActive;
            UserPrefs.ShowItemPileLabels.ValueChanged += SappyState.SetShowItemPileLabels;
            UserPrefs.ShowBuildingLabels.ValueChanged += SappyState.SetShowBuildingLabels;
            UserPrefs.ShowDeployableLabels.ValueChanged += SappyState.SetShowDeployableLabels;
            UserPrefs.ShowPlaceableLabels.ValueChanged += SappyState.SetShowPlaceableLabels;
            UserPrefs.ShowTravelerLabels.ValueChanged += SappyState.SetShowTravelerLabels;
            UserPrefs.ShowProjectSiteLabels.ValueChanged += SappyState.SetShowProjectSiteLabels;
            UserPrefs.ShowSignpostLabels.ValueChanged += SappyState.SetShowSignpostLabels;
            UserPrefs.ShowTimedResourceLabels.ValueChanged += SappyState.SetShowTimedResourceLabels;
            UserPrefs.OnlyShowLabelsForPersonalCrafts.ValueChanged += SappyState.SetOnlyShowLabelsForPersonalCrafts;
            UserPrefs.ShowCraftsRequiringHelp.ValueChanged += SappyState.SetShowCraftsRequiringHelp;
            SetHoveredEntityId(MouseHover.HoveredEntityId);
        }

        void IMountingListener.ElementWillUnmount()
        {
            MouseHover.OnEntityHovered.Remove(Sappy.OnEntityHovered);
            UserPrefs.ShowLabelsOnHover.ValueChanged -= SappyState.SetShowOnHover;
            WorldspaceTooltipInput.OnActiveChanged -= SappyState.SetIsActive;
            UserPrefs.ShowItemPileLabels.ValueChanged -= SappyState.SetShowItemPileLabels;
            UserPrefs.ShowBuildingLabels.ValueChanged -= SappyState.SetShowBuildingLabels;
            UserPrefs.ShowDeployableLabels.ValueChanged -= SappyState.SetShowDeployableLabels;
            UserPrefs.ShowPlaceableLabels.ValueChanged -= SappyState.SetShowPlaceableLabels;
            UserPrefs.ShowTravelerLabels.ValueChanged -= SappyState.SetShowTravelerLabels;
            UserPrefs.ShowProjectSiteLabels.ValueChanged -= SappyState.SetShowProjectSiteLabels;
            UserPrefs.ShowSignpostLabels.ValueChanged -= SappyState.SetShowSignpostLabels;
            UserPrefs.ShowTimedResourceLabels.ValueChanged -= SappyState.SetShowTimedResourceLabels;
            UserPrefs.OnlyShowLabelsForPersonalCrafts.ValueChanged -= SappyState.SetOnlyShowLabelsForPersonalCrafts;
            UserPrefs.ShowCraftsRequiringHelp.ValueChanged -= SappyState.SetShowCraftsRequiringHelp;
        }

        protected override Element Render() => Div.Create(
            name: "world-labels",
            className: "absolute-fill",
            children: new Children
            {
                BuildingLabels.Create(showTooltips: State.isActive && State.showBuildingLabels, onlyShowLabelsForPersonalCrafts: State.onlyShowLabelsForPersonalCrafts, showCraftsRequiringHelp: State.showCraftsRequiringHelp, showSignposts: State.showSignpostLabels),
                DeployableLabels.Create(showTooltips: State.isActive && State.showDeployableLabels),
                PlaceableLabels.Create(
                    showTooltips: State.isActive && State.showPlaceableLabels,
                    hoveredEntityId: State.showOnHover && !(State.isActive && State.showPlaceableLabels) ? State.hoveredEntityId : 0),
                DroppedInventoryLabels.Create(showTooltips: State.isActive && State.showItemPileLabels),
                ProjectSiteLabels.Create(showTooltips: State.isActive && State.showProjectSiteLabels),
                TravelerLabels.Create(showTooltips: State.isActive && State.showTravelerLabels),
                TimedResourceLabels.Create(
                    showTooltips: State.isActive && State.showTimedResourceLabels,
                    hoveredEntityId: State.showOnHover ? State.hoveredEntityId : 0),
            });

        [SapTarget]
        private void OnEntityHovered(ulong entityId) => SetHoveredEntityId(entityId);
    }

    [RishValueType]
    public struct WorldLabelsState
    {
        public bool isActive;
        public bool showItemPileLabels;
        public bool showBuildingLabels;
        public bool showDeployableLabels;
        public bool showPlaceableLabels;
        public bool showTravelerLabels;
        public bool showProjectSiteLabels;
        public bool showSignpostLabels;
        public bool showTimedResourceLabels;
        public bool showOnHover;
        public ulong hoveredEntityId;
        public bool onlyShowLabelsForPersonalCrafts;
        public bool showCraftsRequiringHelp;

        [Default]
        private static WorldLabelsState Default => new()
        {
            isActive = WorldspaceTooltipInput.IsActive,
            showItemPileLabels = UserPrefs.ShowItemPileLabels,
            showBuildingLabels = UserPrefs.ShowBuildingLabels,
            showDeployableLabels = UserPrefs.ShowDeployableLabels,
            showPlaceableLabels = UserPrefs.ShowPlaceableLabels,
            showCraftsRequiringHelp = UserPrefs.ShowCraftsRequiringHelp,
            showTravelerLabels = UserPrefs.ShowTravelerLabels,
            showProjectSiteLabels = UserPrefs.ShowProjectSiteLabels,
            showSignpostLabels = UserPrefs.ShowSignpostLabels,
            showTimedResourceLabels = UserPrefs.ShowTimedResourceLabels,
            showOnHover = UserPrefs.ShowLabelsOnHover,
            onlyShowLabelsForPersonalCrafts = UserPrefs.OnlyShowLabelsForPersonalCrafts,
        };
    }
}