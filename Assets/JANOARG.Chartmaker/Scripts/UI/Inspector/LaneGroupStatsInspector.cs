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
            ulong groupUuid = HightlightedLaneGroup.UUID;
        
            int laneCount = 0;
            int laneGroupCount = 0;
        
            // Single pass for lanes
            foreach (var lane in chart.Lanes)
            {
                if (IsInGroup(lane, groupUuid))
                    laneCount++;
            }

            // Single pass for groups
            foreach (var group in chart.Groups)
            {
                if (IsInGroup(group, groupUuid))
                    laneGroupCount++;
            }

            LaneCount.text = laneCount.ToString();
            LaneGroupCount.text = laneGroupCount.ToString();
            MaxNestingCount.text = CalculateMaxNestingDepth(groupUuid, chart).ToString();
            LaneCountRecursive.text = CalculateRecursiveLaneCount(groupUuid, chart).ToString();

            HitObjectCountDisplay.UpdateStats(TraverseRecursiveLaneHitObjects(groupUuid, chart));
        }

        private static bool IsInGroup(LaneGroup group, ulong groupUuid)
        {
            return groupUuid != 0 && group.GroupUuid == groupUuid;
        }

        private static bool IsInGroup(Lane lane, ulong groupUuid)
        {
            return groupUuid != 0 && lane.GroupUuid == groupUuid;
        }

        private static int CalculateMaxNestingDepth(ulong groupUuid, Chart chart)
        {
            // Find all direct children of this group
            bool hasChildren = false;
            int maxChildDepth = 0;

            // Check child groups
            foreach (var laneGroup in chart.Groups)
            {
                if (!IsInGroup(laneGroup, groupUuid))
                    continue;

                hasChildren = true;
                int childDepth = CalculateMaxNestingDepth(laneGroup.UUID, chart);
                if (childDepth > maxChildDepth)
                    maxChildDepth = childDepth;
            }

            // Check child lanes (leaf nodes)
            foreach (var lane in chart.Lanes)
            {
                if (IsInGroup(lane, groupUuid))
                    hasChildren = true;
            }

            // If this group has children, depth is 1 + max child depth
            // Otherwise it's a leaf with depth 0
            return hasChildren ? 1 + maxChildDepth : 0;
        }

        private static int CalculateRecursiveLaneCount(ulong groupUuid, Chart chart)
        {
            int totalLanes = 0;

            // Count direct child lanes
            foreach (var lane in chart.Lanes)
            {
                if (IsInGroup(lane, groupUuid))
                    totalLanes++;
            }

            // Recursively count lanes in child groups
            foreach (var group in chart.Groups)
                if (IsInGroup(group, groupUuid))
                    totalLanes += CalculateRecursiveLaneCount(group.UUID, chart);

            return totalLanes;
        }

        private static IEnumerable<HitObject> TraverseRecursiveLaneHitObjects(ulong groupUuid, Chart chart)
        {
            foreach (var lane in chart.Lanes)
            {
                if (!IsInGroup(lane, groupUuid))
                    continue;

                foreach (var obj in lane.Objects)
                    yield return obj;
            }

            foreach (var group in chart.Groups)
                if (IsInGroup(group, groupUuid))
                    foreach (var obj in TraverseRecursiveLaneHitObjects(group.UUID, chart))
                        yield return obj;
        }

    }
    
}