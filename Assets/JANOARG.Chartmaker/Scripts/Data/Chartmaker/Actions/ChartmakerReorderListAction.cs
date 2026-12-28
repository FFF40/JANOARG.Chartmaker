using System.Collections.Generic;
using JANOARG.Shared.Data.ChartInfo;
using UnityEngine;

namespace JANOARG.Chartmaker.Data.Chartmaker.Actions
{
    public class ChartmakerReorderListAction<T> : IChartmakerAction
    {
        public List<T> Target;
        public int     From;
        public int     To;

        public string GetName() => "Reorder";

        public void Redo() => Move(From, To);
        public void Undo() => Move(To, From);

        private void Move(int from, int to)
        {
            if (Target == null || from < 0 || from >= Target.Count)
                return;

            Chart chart = Behaviors.Chartmaker.Chartmaker.main.CurrentChart;
            bool isLaneStyles = chart != null && ReferenceEquals(Target, chart.Palette.LaneStyles);
            bool isHitStyles  = chart != null && ReferenceEquals(Target, chart.Palette.HitStyles);

            if (isLaneStyles)
            {
                foreach (Lane lane in chart.Lanes)
                    EnsureLaneStyleUuid(lane, chart.Palette.LaneStyles);
            }
            else if (isHitStyles)
            {
                foreach (Lane lane in chart.Lanes)
                    foreach (HitObject hit in lane.Objects)
                        EnsureHitStyleUuid(hit, chart.Palette.HitStyles);
            }

            to = Mathf.Clamp(to, 0, Target.Count - 1);
            T item = Target[from];
            Target.RemoveAt(from);
            Target.Insert(to, item);

            if (isLaneStyles)
            {
                foreach (Lane lane in chart.Lanes)
                    lane.StyleIndex = chart.Palette.LaneStyles.FindIndex(s => s.UUID == lane.StyleUuid);
            }
            else if (isHitStyles)
            {
                foreach (Lane lane in chart.Lanes)
                    foreach (HitObject hit in lane.Objects)
                        hit.StyleIndex = chart.Palette.HitStyles.FindIndex(s => s.UUID == hit.StyleUuid);
            }
        }

        private static void EnsureLaneStyleUuid(Lane lane, List<LaneStyle> styles)
        {
            if (lane.StyleUuid == 0 && lane.StyleIndex >= 0 && lane.StyleIndex < styles.Count)
                lane.StyleUuid = styles[lane.StyleIndex].UUID;
        }

        private static void EnsureHitStyleUuid(HitObject hit, List<HitStyle> styles)
        {
            if (hit.StyleUuid == 0 && hit.StyleIndex >= 0 && hit.StyleIndex < styles.Count)
                hit.StyleUuid = styles[hit.StyleIndex].UUID;
        }
    }
}
