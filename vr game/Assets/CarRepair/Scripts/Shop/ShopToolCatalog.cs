using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    /// <summary>One shelf product: a repair tool the player can buy from the workshop computer.</summary>
    public sealed class ShopTool
    {
        public readonly string Id;
        public readonly string NameEn;
        public readonly string NameZh;
        public readonly string DescriptionEn;
        public readonly string DescriptionZh;
        public readonly int Price;
        public readonly ShopToolShape Shape;
        public readonly Color Finish;

        public ShopTool(string id, string nameEn, string nameZh, string descriptionEn, string descriptionZh,
                        int price, ShopToolShape shape, string hex)
        {
            Id = id;
            NameEn = nameEn;
            NameZh = nameZh;
            DescriptionEn = descriptionEn;
            DescriptionZh = descriptionZh;
            Price = price;
            Shape = shape;
            ColorUtility.TryParseHtmlString("#" + hex, out var color);
            Finish = color;
        }

        public string Name => WorkshopLocale.Tr(NameEn, NameZh);
        public string Description => WorkshopLocale.Tr(DescriptionEn, DescriptionZh);
    }

    /// <summary>Which procedural silhouette represents the tool on the shelf.</summary>
    public enum ShopToolShape
    {
        Wrench,
        Screwdriver,
        Hammer,
        Pliers,
        OilCan,
        Light,
        Gloves,
        Jack
    }

    /// <summary>Read-only product list shown by the workshop computer.</summary>
    public static class ShopToolCatalog
    {
        public static readonly IReadOnlyList<ShopTool> Tools = new[]
        {
            new ShopTool("socket-set", "Socket Set", "套筒扳手套装",
                "Ratcheting sockets for stubborn fixings.", "棘轮套筒，专治顽固螺栓。",
                18, ShopToolShape.Wrench, "C8CDD2"),
            new ShopTool("screwdriver", "Screwdriver Set", "螺丝刀套装",
                "Flat and cross-head drivers.", "一字与十字螺丝刀。",
                12, ShopToolShape.Screwdriver, "3F4449"),
            new ShopTool("hammer", "Ball-Peen Hammer", "圆头锤",
                "Seats parts without cracking them.", "敲打就位，不伤零件。",
                16, ShopToolShape.Hammer, "D9D3C4"),
            new ShopTool("pliers", "Locking Pliers", "锁定钳",
                "Holds a nut while you reach.", "腾不出手时帮你夹住螺母。",
                14, ShopToolShape.Pliers, "B8422F"),
            new ShopTool("oil-can", "Oil Can", "机油壶",
                "Fresh oil for a smooth engine.", "让发动机顺畅的机油。",
                22, ShopToolShape.OilCan, "4A6F54"),
            new ShopTool("work-light", "Work Light", "工作灯",
                "Flood the bay with light.", "照亮整个工位。",
                26, ShopToolShape.Light, "E5A72B"),
            new ShopTool("gloves", "Service Gloves", "维修手套",
                "Grip on oily parts.", "油污零件也能抓稳。",
                10, ShopToolShape.Gloves, "8A5A35"),
            new ShopTool("trolley-jack", "Trolley Jack", "千斤顶",
                "Lifts the car clear of the floor.", "把车顶离地面。",
                32, ShopToolShape.Jack, "B4532A")
        };

        public static ShopTool Find(string id)
        {
            foreach (var tool in Tools) if (tool.Id == id) return tool;
            return null;
        }
    }
}
