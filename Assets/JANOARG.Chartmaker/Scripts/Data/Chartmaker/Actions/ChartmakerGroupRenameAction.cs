using JANOARG.Shared.Data.ChartInfo;
using JANOARG.Chartmaker.Utils;

namespace JANOARG.Chartmaker.Data.Chartmaker.Actions
{
    public class ChartmakerGroupRenameAction: IChartmakerAction
    {
        public string    From;
        public string    To;
        public LaneGroup Target;
        public ulong     TargetUuid;

        public string GetName()
        {
            return "Rename Group";
        }

        public void Do(string from, string to) 
        {
            Chart target = Behaviors.Chartmaker.Chartmaker.main.CurrentChart;
            LaneGroup renamed = Target ?? target.Groups.Find(g => g.UUID == TargetUuid);
            if (renamed == null) return;

            renamed.Name = to;
            ulong renamedUuid = renamed.UUID;

            foreach (LaneGroup group in target.Groups)
            {
                if (group == renamed) continue;
                if (renamedUuid != 0 && group.GroupUuid == renamedUuid)
                    group.Group = to;
            }

            if (renamedUuid != 0)
                foreach (Lane lane in target.Lanes)
                    if (lane.GroupUuid == renamedUuid)
                        lane.Group = to;
        }


        public void Redo() 
        {
            Do(From, To);
        }
    
        public void Undo() 
        {
            Do(To, From);
        }
    }
}

