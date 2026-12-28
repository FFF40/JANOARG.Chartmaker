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
            LaneGroup renamed = Target
                ?? (TargetUuid != 0
                    ? target.Groups.Find(g => g.UUID == TargetUuid)
                    : target.Groups.Find(g => g.Name == from));
            if (renamed == null) return;

            renamed.Name = to;
            ulong renamedUuid = renamed.UUID;

            foreach (LaneGroup group in target.Groups)
            {
                if (group == renamed) continue;
                if (renamedUuid != 0 ? group.GroupUuid == renamedUuid : group.Group == from)
                    group.Group = to;
            }

            foreach (Lane lane in target.Lanes)
                if (renamedUuid != 0 ? lane.GroupUuid == renamedUuid : lane.Group == from)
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

