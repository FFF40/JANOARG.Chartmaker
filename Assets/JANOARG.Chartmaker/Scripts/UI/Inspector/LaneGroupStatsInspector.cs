using System.Collections;
using System.Collections.Generic;
using JANOARG.Shared.Data.ChartInfo;
using TMPro;
using UnityEngine;

namespace JANOARG.Chartmaker.UI.Inspector
{
    public class LaneGroupStatsInspector : MonoBehaviour
    {
        public LaneGroup HightlightedLaneGroup;
        [Header( "LaneGroup Stats" )]
        public TMP_Text LaneCount;
        public TMP_Text LaneGroupCount;
        public TMP_Text LaneCountRecursive;
        public TMP_Text MaxNestingCount;
        [Header( "Hit Objects" )]
        public HitObjectCountDisplay HitObjectCountDisplay;

        private LaneGroup _lastLaneGroup;

        void Start()
        {
            UpdateStats();
        }
        
        void UpdateStats()
        {
            if (HightlightedLaneGroup == null)
            {
                LaneCount.text = "-";
                LaneGroupCount.text = "-";
                LaneCountRecursive.text = "-";
                MaxNestingCount.text = "-";
                HitObjectCountDisplay.UpdateStatsIndeterminate();
                return;
            }
            
            // Only recalculate if the lane group changed
            if (_lastLaneGroup == HightlightedLaneGroup)
                return;
            
            _lastLaneGroup = HightlightedLaneGroup;
        
            var chart = Behaviors.Chartmaker.Chartmaker.main.CurrentChart;
            string groupName = HightlightedLaneGroup.Name;
            ulong groupUuid = HightlightedLaneGroup.UUID;
        
            int laneCount = 0;
            int laneGroupCount = 0;
        
            // Single pass for lanes
            foreach (var lane in chart.Lanes)
            {
                if (IsInGroup(lane, groupUuid, groupName))
                    laneCount++;
            }

            // Single pass for groups
            foreach (var group in chart.Groups)
            {
                if (IsInGroup(group, groupUuid, groupName))
                    laneGroupCount++;
            }

            LaneCount.text = laneCount.ToString();
            LaneGroupCount.text = laneGroupCount.ToString();
            MaxNestingCount.text = CalculateMaxNestingDepth(groupUuid, groupName, chart).ToString();
            LaneCountRecursive.text = CalculateRecursiveLaneCount(groupUuid, groupName, chart).ToString();

            HitObjectCountDisplay.UpdateStats(TraverseRecursiveLaneHitObjects(groupUuid, groupName, chart));
        }

        private static bool IsInGroup(LaneGroup group, ulong groupUuid, string groupName)
        {
            return groupUuid != 0
                ? group.GroupUuid == groupUuid || (group.GroupUuid == 0 && group.Group == groupName)
                : group.Group == groupName;
        }

        private static bool IsInGroup(Lane lane, ulong groupUuid, string groupName)
        {
            return groupUuid != 0
                ? lane.GroupUuid == groupUuid || (lane.GroupUuid == 0 && lane.Group == groupName)
                : lane.Group == groupName;
        }

        private static int CalculateMaxNestingDepth(ulong groupUuid, string groupName, Chart chart)
        {
            // Find all direct children of this group
            bool hasChildren = false;
            int maxChildDepth = 0;

            // Check child groups
            foreach (var laneGroup in chart.Groups)
            {
                if (!IsInGroup(laneGroup, groupUuid, groupName))
                    continue;

                hasChildren = true;
                int childDepth = CalculateMaxNestingDepth(laneGroup.UUID, laneGroup.Name, chart);
                if (childDepth > maxChildDepth)
                    maxChildDepth = childDepth;
            }

            // Check child lanes (leaf nodes)
            foreach (var lane in chart.Lanes)
            {
                if (IsInGroup(lane, groupUuid, groupName))
                    hasChildren = true;
            }

            // If this group has children, depth is 1 + max child depth
            // Otherwise it's a leaf with depth 0
            return hasChildren ? 1 + maxChildDepth : 0;
        }

        private static int CalculateRecursiveLaneCount(ulong groupUuid, string groupName, Chart chart)
        {
            int totalLanes = 0;

            // Count direct child lanes
            foreach (var lane in chart.Lanes)
            {
                if (IsInGroup(lane, groupUuid, groupName))
                    totalLanes++;
            }

            // Recursively count lanes in child groups
            foreach (var group in chart.Groups)
                if (IsInGroup(group, groupUuid, groupName))
                    totalLanes += CalculateRecursiveLaneCount(group.UUID, group.Name, chart);

            return totalLanes;
        }

        private static IEnumerable<HitObject> TraverseRecursiveLaneHitObjects(ulong groupUuid, string groupName, Chart chart)
        {
            foreach (var lane in chart.Lanes)
            {
                if (!IsInGroup(lane, groupUuid, groupName))
                    continue;

                foreach (var obj in lane.Objects)
                    yield return obj;
            }

            foreach (var group in chart.Groups)
                if (IsInGroup(group, groupUuid, groupName))
                    foreach (var obj in TraverseRecursiveLaneHitObjects(group.UUID, group.Name, chart))
                        yield return obj;
        }

    }
    
}