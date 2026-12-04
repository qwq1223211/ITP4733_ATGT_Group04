using System.Collections.Generic;

namespace CarRepair
{
    internal static class WorkshopMenuText
    {
        static readonly Dictionary<string,string> Chinese=new Dictionary<string,string>
        {
            {"Engine bay","发动机舱"},
            {"Passenger door","副驾车门"},
            {"Workbench","工作台"},
            {"Rear wheel","后轮"},
            {"Lift controls","升降台控制器"},
            {"Service desk","接待台"},
            {"PAUSED","已暂停"},
            {"Y / B   STATIONS","Y / B   工位"},
            {"WORKSHOP","维修车间"},
            {"Stations","工位"},
            {"Choose where to stand.","选择要前往的工位。"},
            {"Show me","操作提示"},
            {"Inspect part","查看零件"},
            {"Position","站位"},
            {"Controls","手柄操作"},
            {"Settings","设置"},
            {"Back","返回"},
            {"Working position","调整站位"},
            {"Choose a comfortable place to reach the workpiece.","调整站位，让手能轻松够到零件。"},
            {"Face work area","面向工位"},
            {"Cart side","工具车一侧"},
            {"Other fender","对侧翼子板"},
            {"FIELD GUIDE  /  QUEST TOUCH","操作手册  /  QUEST TOUCH"},
            {"Side grip   Hold or release a part or tool.\nIndex trigger   Confirm the control you point at.\nX / A   Show the next hint.    Y / B   Stations.\nLeft Menu   Pause and resume.","侧握键：抓住或放下零件与工具。\n食指扳机：确认瞄准的按钮。\nX / A：提示。  Y / B：工位。\n左手菜单键：暂停或继续。"},
            {"Left stick walks. Right stick turns. Reach or point with either hand at the open engine bay.","左摇杆移动，右摇杆转向。双手都可在发动机舱内伸手或瞄准。"},
            {"Desk only   Right stick turns 30 degrees. Stick clicks are unused. Meta opens the system menu.","在接待台，右摇杆可转向 30°。不用按下摇杆；Meta 键打开系统菜单。"},
            {"Front face","手柄正面"},
            {"Inner face","手柄内侧"},
            {"WORKSHOP  /  FIT","维修车间  /  舒适设置"},
            {"Tools and comfort","工具与舒适度"},
            {"Slide the ratchet into either pocket, or release it back to its tray.","将棘轮扳手放入任一口袋，或松手让它回到工具盘。"},
            {"Mirror the pockets, move them forward or raise the belt until both tools are within reach.","可交换口袋左右位置、将口袋前移或调高腰带，方便拿取工具。"},
            {"Left-handed","左手惯用"},
            {"Right-handed","右手惯用"},
            {"Front pockets","前置口袋"},
            {"Hip pockets","侧置口袋"},
            {"Grip toggle","按一下切换抓握"},
            {"Grip hold","按住才抓握"},
            {"Skip tips","关闭提示"},
            {"Enable tips","开启提示"},
            {"Spectator off","关闭观战"},
            {"Spectator on","开启观战"},
            {"Haptics on","开启振动"},
            {"Haptics off","关闭振动"},
            {"Recall tools","收回工具"},
            {"Ratchet recalled.","棘轮扳手已收回。"},
            {"Unheld tools returned to the belt.","未拿在手中的工具已收回腰带。"},
            {"WORKSHOP  /  SHIFT","维修车间  /  班次"},
            {"Paused","已暂停"},
            {"Point and squeeze the index trigger. Press Menu again to resume.","用手柄瞄准并扣食指扳机。再次按菜单键继续。"},
            {"Resume","继续游戏"},
            {"Restart job","重开本单"},
            {"Restart shift","重开整个班次"},
            {"Vehicles","车辆"},
            {"CONFIRM RESET","确认重置"},
            {"Restart this shift?","重开整个班次？"},
            {"Restart this job?","重开当前工单？"},
            {"Clear all handovers and begin again at the closed hood.","清空所有交车记录，从第一辆车重新开始。"},
            {"Return this vehicle to its opening condition. Completed vehicles are kept.","将当前车辆恢复到开工时状态，已交车的记录保留。"},
            {"Keep working","继续维修"},
            {"BENCH OPTICS  /  LIVE","工作台镜头  /  实时"},
            {"Inspect workpiece","检查零件"},
            {"Rotate the view to check the fit.","切换角度，确认零件安装位置。"},
            {"Oblique","斜视"},
            {"Top","俯视"},
            {"Side","侧视"},
            {"Close","关闭"},
            {"Shift complete","班次完成"},
            {"Vehicle handed over","车辆已交付"},
            {"All three vehicles passed their installed checks.","三辆车均通过装车后的检查。"},
            {"Choose another vehicle or try this repair again.","选择下一辆车，或重做这一单。"},
            {"Repair again (A)","重做本单 (A)"},
            {"Next vehicle","下一辆车"},
            {"Returning sedan","返修轿车"},
            {"GARAGE","车库"},
            {"Choose a vehicle to repair.","选择要维修的车辆。"},
            {"Ashford64 sedan","Ashford64 轿车"},
            {"City hatchback","城市两厢车"},
            {"Service van","维修厢式车"},
            {"Installed check passed.","装车检查通过。"},
            {"Place a workpiece in view first.","请先把零件放到可查看的位置。"},
            {"Put the part on its carrier and return your tools before moving.","移动前请将零件放回托架，并收好工具。"},
            {"Free both hands and wait for the equipment to stop before resetting your stance.","请空出双手，等设备停止后再重置站位。"},
            {"Stow loose parts on the cart and return both tools to the belt.","将拆下的零件放上工具车，两件工具收回腰带。"},
            {"Run the installed part's final check first.","请先完成装车后的最终检查。"},
            {"Return tools and secure the part before handover.","请先固定零件并收好工具，再交车。"},
            {"Operate the pendant from the lift landing.","请到升降台控制工位使用手持控制器。"},
            {"Lift interlock: seat the wheel, secure all four lugs and free both hands.","升降台已锁定：装好车轮、紧固四颗螺母并空出双手。"},
            {"The stem is empty. Fit the replacement core first.","气门嘴是空的，请先装上新气门芯。"},
            {"Core under pressure. Use VENT and check the gauge first.","轮胎尚有压力，请先按放气并读表。"},
        };

        internal static string Display(string text)
        {
            if(!WorkshopLocale.Chinese || string.IsNullOrEmpty(text)) return text;
            if(Chinese.TryGetValue(text,out var translated)) return translated;
            if(text.StartsWith("Belt height  ",System.StringComparison.Ordinal))
                return "腰带高度  "+text.Substring(13);
            if(text.IndexOf("    Errors ",System.StringComparison.Ordinal)>=0)
            {
                var lines=text.Split('\n');
                for(int i=0;i<lines.Length;i++)
                {
                    if(lines[i].StartsWith("Time ",System.StringComparison.Ordinal))
                        lines[i]=lines[i].Replace("Time ","用时 ").Replace("    Errors ","    失误 ")
                            .Replace("In-place repair","原位维修").Replace("First fit: yes","首次装配成功")
                            .Replace("First fit: no","首次装配未成功");
                    else if(Chinese.TryGetValue(lines[i],out translated)) lines[i]=translated;
                }
                return string.Join("\n",lines);
            }
            return text;
        }
    }
}
