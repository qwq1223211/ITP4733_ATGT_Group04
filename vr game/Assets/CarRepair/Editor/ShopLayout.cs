#if UNITY_EDITOR
using UnityEngine;

/// <summary>店的尺寸和锚点。主车间 16×12×4.2，南门外地坪。</summary>
public static class ShopLayout
{
    public const float RoomWidth = 16f;
    public const float RoomDepth = 12f;
    public const float RoomHeight = 4.2f;
    public const float WallThickness = 0.2f;
    public const float DoorWidth = 4f;
    public const float DoorHeight = 3.2f;
    public const float LeanHeight = 2.8f;
    public const float LiftedCarHeight = .110f;

    public static readonly float HalfX = RoomWidth / 2f;
    public static readonly float HalfZ = RoomDepth / 2f;
    public static readonly float InnerX = HalfX - WallThickness / 2f;
    public static readonly float InnerZ = HalfZ - WallThickness / 2f;

    public static readonly Vector3 CarBayPos = new Vector3(0f, 0f, 0.6f);
    public static readonly Vector3 ParkedCartPos = CarBayPos + new Vector3(-1.44f,0,-2.55f);
    public static readonly Vector3 WorkbenchPos = new Vector3(-5.9f, 0f, 0.8f);
    public static readonly Vector3 ToolWallPos = new Vector3(-6.3f, 1.5f, .8f);
    public static readonly Vector3 EngineStandPos = new Vector3(4.85f, 0f, .15f);
    public static readonly Vector3 ComputerDeskPos = new Vector3(-2.85f, 0f, -2.88f);
    public static readonly Vector3 ScrapBinPos = new Vector3(5.1f, 0f, 2.2f);
    public static readonly Vector3 SpawnPos = new Vector3(0f, 0f, -7.25f);
    public static readonly Vector3 ZoneToolWallPos = new Vector3(-6.3f, 0f, .8f);
    public static readonly Vector3 ZoneUtilityPos = new Vector3(5.4f, 0f, 0.3f);
}
#endif
