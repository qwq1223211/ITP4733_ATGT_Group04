using System;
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
            {"FIELD GUIDE  /  VIDEO","操作教学  /  视频"},
            {"Watch guide","教学视频"},
            {"Replay","重播"},
            {"Air filter","更换空气滤芯"},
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
            {"Shop sound on","车间音效：开"},
            {"Shop sound off","车间音效：关"},
            {"Recall tools","收回工具"},
            {"Ratchet recalled.","棘轮扳手已收回。"},
            {"Unheld tools returned to the belt.","未拿在手中的工具已收回腰带。"},
            {"WORKSHOP  /  SHIFT","维修车间  /  班次"},
            {"Paused","已暂停"},
            {"BAY 01  ·  SYSTEM","01 号工位  ·  系统"},
            {"BAY 01  ·  CONFIRM","01 号工位  ·  确认"},
            {"Aim and trigger. Press Menu to resume.","瞄准后扣扳机确认 · 按菜单键继续"},
            {"Aim and trigger. Menu to resume.","瞄准后扣扳机。按菜单键继续。"},
            {"Main menu","主菜单"},
            {"Return to main menu?","返回主菜单？"},
            {"Leaving will discard this shift's progress.","离开后将失去本班次的进度。"},
            {"Leave workshop","确认离开"},
            {"Resume","继续游戏"},
            {"Restart job","重开本单"},
            {"Restart shift","重开整个班次"},
            {"Vehicles","车辆"},
            {"CONFIRM RESET","确认重置"},
            {"Restart this shift?","重开整个班次？"},
            {"Restart this job?","重开当前工单？"},
            {"Lose current repairs and all handovers. Start at the first vehicle.","清除当前维修和所有交车记录。从第一辆车重新开始。"},
            {"Lose repairs on this vehicle. Previous handovers stay.","清除本车的维修进度。保留之前的交车记录。"},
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
            {"Ashford64 sedan","Ashford64 经典轿车"},
            {"Ashford64 executive","Ashford64 行政版"},
            {"Ashford64 fleet","Ashford64 商用服务版"},
            {"City hatchback","城市两厢车"},
            {"Service van","维修厢式车"},
            {"Installed check passed.","装车检查通过。"},
            {"Airflow OK","出风正常"},
            {"Watch airflow","观察出风"},
            {"Set in cart","放入工具车"},
            {"Seat switch","装入开关"},
            {"Refit switch","装回开关"},
            {"Lift switch","拿起开关"},
            {"Go to cabin","前往副驾"},
            {"Go to bench","前往工作台"},
            {"Turn ACC off","关闭 ACC"},
            {"Turn ACC on","打开 ACC"},
            {"Unplug","拔下插头"},
            {"Reconnect","接回插头"},
            {"Press clip","按压卡扣"},
            {"Power off","切断电源"},
            {"Power on","打开电源"},
            {"Close cover","合上盖板"},
            {"Open cover","打开盖板"},
            {"Take brush","拿清洁笔"},
            {"Brush contact","擦拭触点"},
            {"Try speed 2","试二档"},
            {"Test speed 1","测一档"},
            {"Test speed 2","测二档"},
            {"Test speed 3","测三档"},
            {"Lift moving","举升台移动中"},
            {"240 kPa OK","240 kPa 正常"},
            {"Read pressure","读取胎压"},
            {"Press WHEEL","按 WHEEL 键"},
            {"Press LOW","按 LOW 键"},
            {"Seat on stand","装上检测台"},
            {"Refit wheel","装回车轮"},
            {"Go to wheel","前往后轮"},
            {"Lift wheel","拿起车轮"},
            {"Turn valve up","将气门嘴转到上方"},
            {"Fill to 240","充气至 240 kPa"},
            {"Vent to zero","放气至零"},
            {"Take leak fluid","拿检漏液"},
            {"Take new core","拿新气门芯"},
            {"Take core key","拿气门芯工具"},
            {"Insert core","装入气门芯"},
            {"Watch seal","观察密封"},
            {"Watch bubbles","观察气泡"},
            {"Turn core out","旋出气门芯"},
            {"Dab valve","给气门嘴涂液"},
            {"Tighten lug","拧紧轮螺母"},
            {"Loosen lug","松开轮螺母"},
            {"Connect the switch before applying accessory power.","接好开关后再打开 ACC。"},
            {"Switch ACC off before releasing the two amber tabs.","先关闭 ACC，再松开两个琥珀色卡扣。"},
            {"Isolate accessory power and depress both side tabs.","先关闭 ACC，再按下两侧的卡扣。"},
            {"Seat the keyed switch and close its inspection cover.","对准定位槽装好开关，再合上检查盖。"},
            {"Secure the switch in the rig and turn off its supply before opening.","将开关固定在测试台上并关闭电源，再打开盖板。"},
            {"Align the selector toward you and the cover upward.","让旋钮朝向自己，盖板朝上。"},
            {"Put the switch in the cart tray, fascia or keyed test shoe.","请将开关放入工具车托盘、车内插座或测试台定位槽。"},
            {"Align the outward wheel face with its original rear hub, cart trough or inspection spindle.","让车轮外侧朝外，对准原后轮轮毂、工具车托槽或检测台转轴。"},
            {"Seat the wheel in the pressure stand.","请将车轮装到胎压检测台。"},
            {"Insert the brass tip into the empty, vented stem.","将黄铜端头插入已放气且取出气门芯的气门嘴。"},
            {"Left lamp works. Filter replaced. Cooling system serviced. Wiper tested. Car washed.","左灯已恢复。空气滤芯已更换。冷却系统已检修。雨刷已测试。车身已清洗。"},
            {"Speed 2 cut out in the car.","车内二档断风。"},
            {"Known load reproduced dropout.","台架复现故障。"},
            {"Centre contact cleaned.","中间触点已清洁。"},
            {"Three bench loads stable.","台架三档稳定。"},
            {"Repaired second load stable.","修复后二档负载稳定。"},
            {"Pre-repair observation pending.","待观察维修前状态。"},
            {"Fresh bubbles formed at the core.","气门芯处出现新气泡。"},
            {"Stem vented; old core out.","气门嘴已放气，旧芯已取出。"},
            {"New core installed.","已装新气门芯。"},
            {"Wet valve held 240 kPa with no fresh bubbles.","气门嘴保持 240 kPa，未再起泡。"},
            {"Leak source unobserved.","待观察漏气位置。"},
            {"Observed: housing knocks.","观察到壳体敲击。"},
            {"Previous shift: bracket removed for a front rattle.","上一班次：因车头异响拆下支架。"},
            {"Before repair: not observed.","待观察维修前状态。"},
            {"Fixed pad: knock remains.","固定垫位仍有敲击。"},
            {"Right pad: knock stops.","正确垫位不再敲击。"},
            {"Bench fit verified: the tab carried the unbraced air-cleaner foot.","台架装配通过：卡片承托无支撑的空气滤清器底脚。"},
            {"Bench fit verified.","台架装配通过。"},
            {"Unbraced filter test passed.","无支撑滤清器测试通过。"},
            {"Split seen at the bench.","台架检查发现裂口。"},
            {"Fresh oil observed after idle.","怠速后观察到新油迹。"},
            {"Dry seam after five-second idle.","怠速五秒后接缝保持干燥。"},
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
            {"Tool shop","工具商店"},
            {"Work orders","工单中心"},
            {"Accept work order","签收工单"},
            {"Return to bay","返回工位"},
            {"Tool upgrades","工具升级"},
            {"Diagnostic scanner tablet","智能诊断平板"},
            {"Passenger under-dash trim panel","副驾手套箱检修盖板"},
            {"Glovebox access cover","手套箱检修盖板"},
            {"Burnt blower resistor","损坏的鼓风机电阻"},
            {"New blower resistor","新鼓风机调速模块"},
            {"Weak 12V battery","亏电旧蓄电池"},
            {"Fresh 12V battery","全新 12V 蓄电池"},
            {"Valve cover","气门室盖"},
            {"Old valve cover gasket","老化气门室盖垫"},
            {"New valve cover gasket","新气门室盖密封垫"},
            {"Wiper blade","雨刷胶条"},
            {"Old air filter","旧空气滤芯"},
            {"New air filter","新空气滤芯"},
            {"Heat shield","隔热护板"},
            {"HeatShield visual","隔热护板"},
            {"Radiator","散热水箱"},
            {"Radiator visual","散热水箱"},
            {"AirFilter visual","空气滤芯"},
            {"Headlamp visual","左前近光灯座"},
            {"Wheel visual","右后车轮"},
            {"Caliper visual","制动卡钳"},
            {"ValveCover visual","气门室盖"},
            {"Rear right wheel","右后车轮"},
            {"Brake caliper","制动卡钳"},
            {"Worn brake pad","磨损刹车片"},
            {"New brake pad","全新刹车片"},
            {"Emerald coolant jug","翠绿防冻液壶"},
            {"Shop oil wipe rag","机舱擦油布"},
            {"Pneumatic tyre inflator gun","磁吸充气胎压枪"},
            {"Valve core driver","气门芯换新起子"},
            {"Reversible socket ratchet","棘轮套筒扳手"},
            {"Inspection lamp","强光检修手电"},
            {"Wash gun","高压洗车水枪"},
            {"Original rear wheel","右后车轮"},
            {"Worn wiper blade","旧雨刷胶条"},
            {"Replacement wiper blade","新雨刷胶条"},
            {"Trunk felt access cover","后备箱毛毡检修盖"},
        };

        internal static string Display(string text)
        {
            if(!WorkshopLocale.Chinese || string.IsNullOrEmpty(text)) return text;
            if(Chinese.TryGetValue(text,out var translated)) return translated;
            if(text.StartsWith("Belt height  ",System.StringComparison.Ordinal))
                return "腰带高度  "+text.Substring(13);
            if(text.StartsWith("GARAGE  ·  $",System.StringComparison.Ordinal))
                return "维修车间  ·  $"+text.Substring(12);
            if(text.StartsWith("GARAGE   /   $",System.StringComparison.Ordinal))
                return "维修车间   /   $"+text.Substring(14);
            if(text.IndexOf("    Errors ",System.StringComparison.Ordinal)>=0)
            {
                var lines=text.Split('\n');
                for(int i=0;i<lines.Length;i++)
                {
                    if(lines[i].StartsWith("Time ",System.StringComparison.Ordinal))
                        lines[i]=lines[i].Replace("Time ","用时 ").Replace("    Errors ","    失误 ")
                            .Replace("In-place repair","原位维修").Replace("First fit: yes","首次装配成功")
                            .Replace("First fit: no","首次装配未成功");
                    else if(lines[i].StartsWith("Invoice +$",System.StringComparison.Ordinal))
                        lines[i]=lines[i].Replace("Invoice +$","工单结算 +$").Replace("    Balance $","    累计余额 $")
                            .Replace("    Rating ","    质量评级 ");
                    else lines[i]=DisplayReceiptEvidence(lines[i]);
                }
                return string.Join("\n",lines);
            }
            return text;
        }

        static string DisplayReceiptEvidence(string line)
        {
            if(Chinese.TryGetValue(line,out var translated)) return translated;

            var sentences=line.Split(new[]{". "},StringSplitOptions.None);
            for(int i=0;i<sentences.Length;i++)
            {
                bool separated=i<sentences.Length-1;
                var sentence=separated ? sentences[i]+"." : sentences[i];
                if(Chinese.TryGetValue(sentence,out translated))
                    sentences[i]=translated;
                else if(sentence.StartsWith("Car outputs ",StringComparison.Ordinal) && sentence.EndsWith(".",StringComparison.Ordinal))
                    sentences[i]="车内档位 "+sentence.Substring("Car outputs ".Length).TrimEnd('.')+"。";
                else if(sentence.StartsWith("Installed gauge: ",StringComparison.Ordinal) && sentence.EndsWith(".",StringComparison.Ordinal))
                    sentences[i]="装车实测胎压 "+sentence.Substring("Installed gauge: ".Length).TrimEnd('.')+"。";
                else
                    sentences[i]=sentence+(separated?" ":"");
            }
            return string.Concat(sentences);
        }
    }
}
