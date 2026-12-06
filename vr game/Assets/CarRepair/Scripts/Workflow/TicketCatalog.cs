using System;

namespace CarRepair
{
    public sealed class TicketSpec
    {
        public int Index { get; }
        public string VehicleName { get; }
        public string Complaint { get; }
        public string CustomerNoteEn { get; }
        public string CustomerNoteZh { get; }
        public Type JobType { get; }
        public string OptionalVehicleResource { get; }

        public TicketSpec(int index, string vehicleName, string complaint,
            string customerNoteEn, string customerNoteZh, Type jobType, string optionalVehicleResource = null)
        {
            Index = index;
            VehicleName = vehicleName;
            Complaint = complaint;
            CustomerNoteEn = customerNoteEn;
            CustomerNoteZh = customerNoteZh;
            JobType = jobType;
            OptionalVehicleResource = optionalVehicleResource;
        }
    }

    /// <summary>Spoiler-free V2 symptom catalog: presents realistic customer complaints + unannounced Rank S bonus check.</summary>
    public static class TicketCatalog
    {
        static readonly TicketSpec[] entries =
        {
            new TicketSpec(
                0,
                "Ashford64 sedan",
                "Muddy exterior, choked hot engine & dark left beam",
                "Customer: \"Drove back from muddy gravel roads filthy—engine feels choked and runs hot, and the left beam was dark at dusk.\"\nRank S Bonus (+$120): Also find & fix any unannounced exterior safety wear.",
                "车主主诉：「刚跑完泥石路车身满是泥，路上感觉发动机发闷喘不上气、水温偏高，傍晚开近光左前灯好像也不亮。」\n王牌 S 级悬赏 (+$120)：实车排查并顺手解决车主未察觉的外观安全隐患。",
                typeof(FirstSedanJob)),

            new TicketSpec(
                1,
                "Ashford64 executive",
                "Weak morning crank & cabin AC cuts out on speed 2",
                "Customer: \"Starter cranks weak in the morning, and the cabin fan dies completely on speed 2. Please check the electricals.\"\nRank S Bonus (+$120): Check dash telltales / engine bay for any hidden fluid leak.",
                "车主主诉：「早上打火特别吃力，开空调切到 2 档突然就没风了，麻烦查查电路系统。」\n王牌 S 级悬赏 (+$120)：结合仪表告警或开舱点检，排查并解决车主未报修的渗漏隐患。",
                typeof(CabinJob)),

            new TicketSpec(
                2,
                "Ashford64 fleet",
                "Slow right-rear pressure loss & rear brake squeal",
                "Customer: \"Right-rear tyre keeps losing air overnight, and the rear brakes squeal harshly when stopping.\"\nRank S Bonus (+$120): Walk around the car to catch & fix any unannounced lighting fault.",
                "车主主诉：「右后胎隔夜就慢撒气，而且最近踩刹车后轮有刺耳的磨铁尖叫声。」\n王牌 S 级悬赏 (+$120)：绕车实测或用平板扫描，排查并解决车主未留意的灯光安全故障。",
                typeof(WheelJob)),
        };

        public static int Count => entries.Length;
        public static TicketSpec Get(int index) => entries[UnityEngine.Mathf.Clamp(index, 0, entries.Length - 1)];
    }
}
