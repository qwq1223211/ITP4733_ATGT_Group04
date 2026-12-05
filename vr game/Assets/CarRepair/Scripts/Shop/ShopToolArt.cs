using UnityEngine;

namespace CarRepair
{
    /// <summary>
    /// Builds the look of a bought tool out of primitives, so the shop needs no extra
    /// art. Everything is scaled to roughly the real hand-tool size in metres.
    /// </summary>
    public static class ShopToolArt
    {
        static readonly Color Steel = new Color32(176, 184, 190, 255);
        static readonly Color Dark = new Color32(38, 41, 44, 255);

        /// <summary>Creates the visual piece for <paramref name="tool"/> under <paramref name="parent"/>.</summary>
        public static GameObject Build(ShopTool tool, Transform parent)
        {
            var root = new GameObject(tool.Id);
            root.transform.SetParent(parent, false);
            var finish = WorkshopProps.Finish(tool.Finish);
            var steel = WorkshopProps.Finish(Steel);
            var dark = WorkshopProps.Finish(Dark);

            switch (tool.Shape)
            {
                case ShopToolShape.Wrench:
                    Piece(root.transform, "Shank", new Vector3(0, .022f, 0), new Vector3(.024f, .010f, .200f), steel);
                    Piece(root.transform, "Grip", new Vector3(0, .032f, -.036f), new Vector3(.028f, .014f, .124f), finish);
                    Piece(root.transform, "Drive head", new Vector3(0, .022f, .108f), new Vector3(.040f, .014f, .040f), dark);
                    Piece(root.transform, "Drive socket", new Vector3(0, .038f, .108f), new Vector3(.018f, .022f, .018f), steel);
                    break;

                case ShopToolShape.Screwdriver:
                    Piece(root.transform, "Handle", new Vector3(0, .018f, -.050f), new Vector3(.032f, .032f, .110f), finish);
                    Piece(root.transform, "Ferrule", new Vector3(0, .018f, .012f), new Vector3(.014f, .014f, .020f), steel);
                    Piece(root.transform, "Shaft", new Vector3(0, .018f, .078f), new Vector3(.006f, .006f, .104f), steel);
                    Piece(root.transform, "Tip", new Vector3(0, .018f, .133f), new Vector3(.010f, .002f, .014f), dark);
                    break;

                case ShopToolShape.Hammer:
                    Piece(root.transform, "Handle", new Vector3(0, .018f, 0), new Vector3(.026f, .026f, .300f), finish);
                    Piece(root.transform, "Striking head", new Vector3(0, .036f, .150f), new Vector3(.032f, .032f, .150f), dark);
                    Piece(root.transform, "Ball face", new Vector3(.082f, .036f, .150f), new Vector3(.040f, .026f, .026f), steel);
                    break;

                case ShopToolShape.Pliers:
                    Piece(root.transform, "Jaw", new Vector3(0, .020f, .090f), new Vector3(.052f, .014f, .070f), steel);
                    Piece(root.transform, "Pivot", new Vector3(0, .020f, .046f), new Vector3(.024f, .020f, .022f), dark);
                    Piece(root.transform, "Handle A", new Vector3(-.018f, .020f, -.040f), new Vector3(.016f, .014f, .126f), finish);
                    Piece(root.transform, "Handle B", new Vector3(.018f, .020f, -.040f), new Vector3(.016f, .014f, .126f), finish);
                    break;

                case ShopToolShape.OilCan:
                    Piece(root.transform, "Body", new Vector3(0, .060f, 0), new Vector3(.110f, .120f, .110f), finish);
                    Piece(root.transform, "Lid", new Vector3(0, .124f, 0), new Vector3(.060f, .014f, .060f), steel);
                    Piece(root.transform, "Spout", new Vector3(0, .150f, .040f), new Vector3(.014f, .090f, .014f), steel);
                    Piece(root.transform, "Pump handle", new Vector3(0, .142f, -.036f), new Vector3(.070f, .010f, .016f), dark);
                    break;

                case ShopToolShape.Light:
                    Piece(root.transform, "Lamp frame", new Vector3(0, .110f, 0), new Vector3(.210f, .170f, .060f), dark);
                    Piece(root.transform, "Lamp lens", new Vector3(0, .110f, -.034f), new Vector3(.180f, .140f, .010f), finish);
                    Piece(root.transform, "Lamp base", new Vector3(0, .014f, 0), new Vector3(.140f, .028f, .110f), dark);
                    break;

                case ShopToolShape.Gloves:
                    Piece(root.transform, "Cuff", new Vector3(0, .018f, -.050f), new Vector3(.076f, .030f, .060f), finish);
                    Piece(root.transform, "Palm", new Vector3(0, .018f, .010f), new Vector3(.070f, .026f, .080f), finish);
                    for (int i = 0; i < 4; i++)
                        Piece(root.transform, "Finger " + (i + 1),
                            new Vector3(-.026f + i * .0175f, .018f, .068f), new Vector3(.014f, .020f, .046f), finish);
                    break;

                case ShopToolShape.Jack:
                    Piece(root.transform, "Chassis", new Vector3(0, .026f, 0), new Vector3(.190f, .042f, .070f), finish);
                    Piece(root.transform, "Lift saddle", new Vector3(0, .086f, 0), new Vector3(.080f, .078f, .060f), steel);
                    Piece(root.transform, "Saddle plate", new Vector3(0, .130f, 0), new Vector3(.120f, .012f, .080f), dark);
                    for (int i = 0; i < 4; i++)
                        Piece(root.transform, "Wheel " + (i + 1),
                            new Vector3(i < 2 ? -.070f : .070f, .012f, i % 2 == 0 ? -.036f : .036f),
                            new Vector3(.048f, .024f, .024f), dark);
                    break;
            }

            foreach (var collider in root.GetComponentsInChildren<Collider>()) collider.enabled = false;
            var bounds = Normalise(root.transform);

            // A snug box collider is what the controller ray actually grabs.
            var body = root.AddComponent<BoxCollider>();
            body.center = bounds.center;
            body.size = Vector3.Max(bounds.size * .92f, new Vector3(.03f, .03f, .03f));
            return root;
        }

        static GameObject Piece(Transform parent, string name, Vector3 at, Vector3 size, Material material)
        {
            var piece = WorkshopProps.Box(parent, name, at, size, Color.white);
            piece.GetComponent<MeshRenderer>().sharedMaterial = material;
            foreach (var collider in piece.GetComponents<Collider>()) Object.Destroy(collider);
            return piece;
        }

        /// <summary>Re-centres the tool on its footprint and returns the piece bounds in root space.</summary>
        static Bounds Normalise(Transform root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(Vector3.zero, new Vector3(.2f, .05f, .2f));
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            var offset = root.InverseTransformPoint(bounds.center);
            foreach (Transform child in root) child.localPosition -= offset;
            var centre = root.InverseTransformPoint(bounds.center) - offset;
            var size = root.InverseTransformVector(bounds.size);
            return new Bounds(centre, new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)));
        }
    }
}
