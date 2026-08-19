using System.Collections.Generic;
using UnityEngine;

namespace Dugout.Presentation
{
    /// <summary>
    /// Builds every mesh in the match scene procedurally.
    ///
    /// Two reasons. First, the intended look is late-1990s console football: blocky limbs, hard
    /// edges, no smoothing — which is far easier to author as geometry than to model and import.
    /// Second, it means the APK contains no mesh assets at all, so the download stays tiny and
    /// there is nothing to stream in at kick-off.
    ///
    /// A footballer here is about 190 triangles. Twenty-two of them plus officials is under 5,000
    /// triangles for the entire pitch, which is what allows a stable frame rate on a low-end phone.
    /// </summary>
    public static class RetroMeshFactory
    {
        private static readonly List<Vector3> _vertices = new List<Vector3>(512);
        private static readonly List<Vector3> _normals = new List<Vector3>(512);
        private static readonly List<Color32> _colours = new List<Color32>(512);
        private static readonly List<int> _triangles = new List<int>(1024);

        private static void Begin()
        {
            _vertices.Clear();
            _normals.Clear();
            _colours.Clear();
            _triangles.Clear();
        }

        private static Mesh End(string name)
        {
            Mesh mesh = new Mesh();
            mesh.name = name;
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetColors(_colours);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateBounds();

            // Nothing here is skinned or morphed, and the data never changes after creation.
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>
        /// Adds a box. Each face gets its own vertices so normals stay hard — the flat-shaded look
        /// is the point, and sharing vertices would round the silhouette off.
        /// </summary>
        private static void AddBox(Vector3 centre, Vector3 size, Color32 colour)
        {
            Vector3 h = size * 0.5f;

            Vector3[] corners =
            {
                centre + new Vector3(-h.x, -h.y, -h.z),
                centre + new Vector3(h.x, -h.y, -h.z),
                centre + new Vector3(h.x, -h.y, h.z),
                centre + new Vector3(-h.x, -h.y, h.z),
                centre + new Vector3(-h.x, h.y, -h.z),
                centre + new Vector3(h.x, h.y, -h.z),
                centre + new Vector3(h.x, h.y, h.z),
                centre + new Vector3(-h.x, h.y, h.z)
            };

            AddQuad(corners[4], corners[5], corners[6], corners[7], Vector3.up, colour);
            AddQuad(corners[3], corners[2], corners[1], corners[0], Vector3.down, colour);
            AddQuad(corners[0], corners[1], corners[5], corners[4], Vector3.back, colour);
            AddQuad(corners[2], corners[3], corners[7], corners[6], Vector3.forward, colour);
            AddQuad(corners[3], corners[0], corners[4], corners[7], Vector3.left, colour);
            AddQuad(corners[1], corners[2], corners[6], corners[5], Vector3.right, colour);
        }

        private static void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color32 colour)
        {
            int start = _vertices.Count;

            _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
            for (int i = 0; i < 4; i++)
            {
                _normals.Add(normal);
                _colours.Add(colour);
            }

            _triangles.Add(start); _triangles.Add(start + 2); _triangles.Add(start + 1);
            _triangles.Add(start); _triangles.Add(start + 3); _triangles.Add(start + 2);
        }

        // ---- footballer ---------------------------------------------------------

        /// <summary>
        /// A footballer, built once per kit rather than per player. Limb segments are separate
        /// child transforms at runtime, so the same mesh serves every player on a side.
        /// </summary>
        public static Mesh BuildTorso(Color32 shirt, Color32 skin)
        {
            Begin();
            // Chest, slightly tapered by stacking two boxes rather than using a real taper.
            AddBox(new Vector3(0f, 0.30f, 0f), new Vector3(0.36f, 0.34f, 0.20f), shirt);
            AddBox(new Vector3(0f, 0.09f, 0f), new Vector3(0.32f, 0.14f, 0.19f), shirt);
            // Neck.
            AddBox(new Vector3(0f, 0.50f, 0f), new Vector3(0.11f, 0.06f, 0.11f), skin);
            return End("RetroTorso");
        }

        public static Mesh BuildHead(Color32 skin, Color32 hair)
        {
            Begin();
            AddBox(new Vector3(0f, 0.10f, 0f), new Vector3(0.20f, 0.22f, 0.20f), skin);
            // A single hair block reads correctly at match camera distance and costs 12 triangles.
            AddBox(new Vector3(0f, 0.20f, -0.01f), new Vector3(0.21f, 0.07f, 0.21f), hair);
            return End("RetroHead");
        }

        public static Mesh BuildArm(Color32 sleeve, Color32 skin)
        {
            Begin();
            AddBox(new Vector3(0f, -0.11f, 0f), new Vector3(0.10f, 0.22f, 0.10f), sleeve);
            AddBox(new Vector3(0f, -0.30f, 0f), new Vector3(0.09f, 0.18f, 0.09f), skin);
            return End("RetroArm");
        }

        public static Mesh BuildLeg(Color32 shorts, Color32 sock, Color32 boot)
        {
            Begin();
            AddBox(new Vector3(0f, -0.13f, 0f), new Vector3(0.13f, 0.26f, 0.13f), shorts);
            AddBox(new Vector3(0f, -0.38f, 0f), new Vector3(0.11f, 0.24f, 0.11f), sock);
            AddBox(new Vector3(0f, -0.53f, 0.04f), new Vector3(0.11f, 0.07f, 0.20f), boot);
            return End("RetroLeg");
        }

        // ---- ball, pitch and stadium ---------------------------------------------

        /// <summary>
        /// A faceted ball. Twelve segments is enough to read as round at match distance and is
        /// exactly the sort of low-segment sphere the era used.
        /// </summary>
        public static Mesh BuildBall(float radius, int segments)
        {
            Begin();

            int rings = segments / 2;
            Color32 white = new Color32(238, 238, 238, 255);
            Color32 dark = new Color32(40, 40, 40, 255);

            for (int ring = 0; ring < rings; ring++)
            {
                float phi0 = Mathf.PI * ring / rings;
                float phi1 = Mathf.PI * (ring + 1) / rings;

                for (int seg = 0; seg < segments; seg++)
                {
                    float theta0 = 2f * Mathf.PI * seg / segments;
                    float theta1 = 2f * Mathf.PI * (seg + 1) / segments;

                    Vector3 a = SpherePoint(radius, phi0, theta0);
                    Vector3 b = SpherePoint(radius, phi0, theta1);
                    Vector3 c = SpherePoint(radius, phi1, theta1);
                    Vector3 d = SpherePoint(radius, phi1, theta0);

                    Color32 colour = ((ring + seg) & 1) == 0 ? white : dark;
                    Vector3 normal = ((a + b + c + d) * 0.25f).normalized;
                    AddQuad(a, b, c, d, normal, colour);
                }
            }

            return End("RetroBall");
        }

        private static Vector3 SpherePoint(float radius, float phi, float theta)
        {
            return new Vector3(
                radius * Mathf.Sin(phi) * Mathf.Cos(theta),
                radius * Mathf.Cos(phi),
                radius * Mathf.Sin(phi) * Mathf.Sin(theta));
        }

        /// <summary>
        /// The playing surface, including mown stripes. Stripes are geometry rather than a texture
        /// so there is no texture to load and no filtering to fight.
        /// </summary>
        public static Mesh BuildPitch(float length, float width, int stripes)
        {
            Begin();

            Color32 light = new Color32(62, 128, 54, 255);
            Color32 dark = new Color32(52, 112, 46, 255);

            float stripeDepth = length / stripes;

            for (int i = 0; i < stripes; i++)
            {
                float z0 = i * stripeDepth;
                float z1 = z0 + stripeDepth;
                Color32 colour = (i & 1) == 0 ? light : dark;

                AddQuad(
                    new Vector3(0f, 0f, z0),
                    new Vector3(width, 0f, z0),
                    new Vector3(width, 0f, z1),
                    new Vector3(0f, 0f, z1),
                    Vector3.up, colour);
            }

            return End("RetroPitch");
        }

        /// <summary>Pitch markings as thin raised quads, drawn slightly above the turf.</summary>
        public static Mesh BuildPitchMarkings(float length, float width)
        {
            Begin();

            Color32 white = new Color32(232, 236, 230, 255);
            const float thickness = 0.14f;
            const float lift = 0.012f;

            AddLine(0f, 0f, width, 0f, thickness, lift, white);
            AddLine(0f, length, width, length, thickness, lift, white);
            AddLine(0f, 0f, 0f, length, thickness, lift, white);
            AddLine(width, 0f, width, length, thickness, lift, white);
            AddLine(0f, length * 0.5f, width, length * 0.5f, thickness, lift, white);

            // Penalty areas.
            float boxWidth = 40.32f;
            float boxDepth = 16.5f;
            float boxLeft = (width - boxWidth) * 0.5f;
            float boxRight = boxLeft + boxWidth;

            AddLine(boxLeft, 0f, boxLeft, boxDepth, thickness, lift, white);
            AddLine(boxRight, 0f, boxRight, boxDepth, thickness, lift, white);
            AddLine(boxLeft, boxDepth, boxRight, boxDepth, thickness, lift, white);

            AddLine(boxLeft, length, boxLeft, length - boxDepth, thickness, lift, white);
            AddLine(boxRight, length, boxRight, length - boxDepth, thickness, lift, white);
            AddLine(boxLeft, length - boxDepth, boxRight, length - boxDepth, thickness, lift, white);

            // Six-yard boxes.
            float sixWidth = 18.32f;
            float sixDepth = 5.5f;
            float sixLeft = (width - sixWidth) * 0.5f;
            float sixRight = sixLeft + sixWidth;

            AddLine(sixLeft, 0f, sixLeft, sixDepth, thickness, lift, white);
            AddLine(sixRight, 0f, sixRight, sixDepth, thickness, lift, white);
            AddLine(sixLeft, sixDepth, sixRight, sixDepth, thickness, lift, white);

            AddLine(sixLeft, length, sixLeft, length - sixDepth, thickness, lift, white);
            AddLine(sixRight, length, sixRight, length - sixDepth, thickness, lift, white);
            AddLine(sixLeft, length - sixDepth, sixRight, length - sixDepth, thickness, lift, white);

            AddCircle(width * 0.5f, length * 0.5f, 9.15f, 20, thickness, lift, white);

            return End("RetroMarkings");
        }

        private static void AddLine(float x0, float z0, float x1, float z1, float thickness,
            float lift, Color32 colour)
        {
            Vector3 a = new Vector3(x0, lift, z0);
            Vector3 b = new Vector3(x1, lift, z1);
            Vector3 direction = (b - a).normalized;
            Vector3 side = new Vector3(-direction.z, 0f, direction.x) * (thickness * 0.5f);

            AddQuad(a - side, b - side, b + side, a + side, Vector3.up, colour);
        }

        private static void AddCircle(float cx, float cz, float radius, int segments,
            float thickness, float lift, Color32 colour)
        {
            for (int i = 0; i < segments; i++)
            {
                float t0 = 2f * Mathf.PI * i / segments;
                float t1 = 2f * Mathf.PI * (i + 1) / segments;

                AddLine(
                    cx + Mathf.Cos(t0) * radius, cz + Mathf.Sin(t0) * radius,
                    cx + Mathf.Cos(t1) * radius, cz + Mathf.Sin(t1) * radius,
                    thickness, lift, colour);
            }
        }

        /// <summary>Goal frame: posts, crossbar and a suggestion of netting.</summary>
        public static Mesh BuildGoal(bool includeNet)
        {
            Begin();

            Color32 white = new Color32(240, 240, 240, 255);
            Color32 net = new Color32(215, 220, 215, 255);

            const float goalWidth = 7.32f;
            const float goalHeight = 2.44f;
            const float postThickness = 0.14f;
            const float depth = 1.9f;

            AddBox(new Vector3(-goalWidth * 0.5f, goalHeight * 0.5f, 0f),
                new Vector3(postThickness, goalHeight, postThickness), white);
            AddBox(new Vector3(goalWidth * 0.5f, goalHeight * 0.5f, 0f),
                new Vector3(postThickness, goalHeight, postThickness), white);
            AddBox(new Vector3(0f, goalHeight, 0f),
                new Vector3(goalWidth + postThickness, postThickness, postThickness), white);

            if (includeNet)
            {
                // Three flat planes read as a net at this distance for 24 triangles.
                AddQuad(
                    new Vector3(-goalWidth * 0.5f, goalHeight, 0f),
                    new Vector3(goalWidth * 0.5f, goalHeight, 0f),
                    new Vector3(goalWidth * 0.5f, goalHeight * 0.55f, depth),
                    new Vector3(-goalWidth * 0.5f, goalHeight * 0.55f, depth),
                    Vector3.up, net);

                AddQuad(
                    new Vector3(-goalWidth * 0.5f, 0f, depth),
                    new Vector3(-goalWidth * 0.5f, goalHeight * 0.55f, depth),
                    new Vector3(-goalWidth * 0.5f, goalHeight, 0f),
                    new Vector3(-goalWidth * 0.5f, 0f, 0f),
                    Vector3.right, net);

                AddQuad(
                    new Vector3(goalWidth * 0.5f, 0f, 0f),
                    new Vector3(goalWidth * 0.5f, goalHeight, 0f),
                    new Vector3(goalWidth * 0.5f, goalHeight * 0.55f, depth),
                    new Vector3(goalWidth * 0.5f, 0f, depth),
                    Vector3.left, net);
            }

            return End("RetroGoal");
        }

        /// <summary>
        /// Stands as raked slabs around the pitch. Detail scales with quality so the low setting
        /// gets a simple bowl and the high setting gets tiers and a roof line.
        /// </summary>
        public static Mesh BuildStadium(float length, float width, int detail)
        {
            Begin();

            Color32 concrete = new Color32(78, 80, 86, 255);
            Color32 upper = new Color32(58, 60, 66, 255);
            Color32 hoarding = new Color32(28, 28, 32, 255);

            float margin = 6f;
            float standDepth = detail >= 1 ? 22f : 14f;
            float standHeight = detail >= 1 ? 14f : 9f;

            // Perimeter hoardings.
            AddBox(new Vector3(width * 0.5f, 0.55f, -margin * 0.5f),
                new Vector3(width + margin * 2f, 1.1f, 0.4f), hoarding);
            AddBox(new Vector3(width * 0.5f, 0.55f, length + margin * 0.5f),
                new Vector3(width + margin * 2f, 1.1f, 0.4f), hoarding);
            AddBox(new Vector3(-margin * 0.5f, 0.55f, length * 0.5f),
                new Vector3(0.4f, 1.1f, length + margin * 2f), hoarding);
            AddBox(new Vector3(width + margin * 0.5f, 0.55f, length * 0.5f),
                new Vector3(0.4f, 1.1f, length + margin * 2f), hoarding);

            // Four raked stands, each a single wedge.
            AddRakedStand(new Vector3(width * 0.5f, 0f, -margin - standDepth * 0.5f),
                width + margin * 2f, standDepth, standHeight, new Vector3(0f, 0f, -1f), concrete);
            AddRakedStand(new Vector3(width * 0.5f, 0f, length + margin + standDepth * 0.5f),
                width + margin * 2f, standDepth, standHeight, new Vector3(0f, 0f, 1f), concrete);
            AddRakedStand(new Vector3(-margin - standDepth * 0.5f, 0f, length * 0.5f),
                length + margin * 2f, standDepth, standHeight, new Vector3(-1f, 0f, 0f), concrete);
            AddRakedStand(new Vector3(width + margin + standDepth * 0.5f, 0f, length * 0.5f),
                length + margin * 2f, standDepth, standHeight, new Vector3(1f, 0f, 0f), concrete);

            if (detail >= 2)
            {
                // Roof line only on the high setting.
                float roofHeight = standHeight + 4f;
                AddBox(new Vector3(width * 0.5f, roofHeight, -margin - standDepth * 0.5f),
                    new Vector3(width + margin * 2f, 0.6f, standDepth), upper);
                AddBox(new Vector3(width * 0.5f, roofHeight, length + margin + standDepth * 0.5f),
                    new Vector3(width + margin * 2f, 0.6f, standDepth), upper);
            }

            return End("RetroStadium");
        }

        private static void AddRakedStand(Vector3 centre, float span, float depth, float height,
            Vector3 outward, Color32 colour)
        {
            // A wedge: low at the pitch side, high at the back.
            bool alongX = Mathf.Abs(outward.z) > 0.5f;

            Vector3 spanAxis = alongX ? Vector3.right : Vector3.forward;
            Vector3 depthAxis = alongX ? Vector3.forward : Vector3.right;

            Vector3 half = spanAxis * (span * 0.5f);
            Vector3 inner = centre - depthAxis * (depth * 0.5f) * Mathf.Sign(DotAxis(outward, depthAxis));
            Vector3 outer = centre + depthAxis * (depth * 0.5f) * Mathf.Sign(DotAxis(outward, depthAxis));

            Vector3 a = inner - half;
            Vector3 b = inner + half;
            Vector3 c = outer + half + Vector3.up * height;
            Vector3 d = outer - half + Vector3.up * height;

            AddQuad(a, b, c, d, Vector3.up, colour);

            // Back wall so the stand is not see-through from outside.
            Vector3 e = outer - half;
            Vector3 f = outer + half;
            AddQuad(e, f, c, d, outward, colour);
        }

        private static float DotAxis(Vector3 outward, Vector3 axis)
        {
            float dot = Vector3.Dot(outward, axis);
            return Mathf.Approximately(dot, 0f) ? 1f : dot;
        }

        /// <summary>
        /// The crowd as a single mesh of small coloured quads. One draw call for tens of thousands
        /// of spectators; on the low setting the density drops rather than the technique changing.
        /// </summary>
        public static Mesh BuildCrowd(float length, float width, int detail, int seed)
        {
            Begin();

            Random.State previous = Random.state;
            Random.InitState(seed);

            Color32[] palette =
            {
                new Color32(200, 60, 60, 255), new Color32(60, 90, 200, 255),
                new Color32(230, 230, 230, 255), new Color32(40, 40, 45, 255),
                new Color32(220, 180, 60, 255), new Color32(70, 150, 80, 255)
            };

            float margin = 6f;
            float standDepth = detail >= 1 ? 22f : 14f;
            float standHeight = detail >= 1 ? 14f : 9f;
            float spacing = detail >= 2 ? 1.05f : detail >= 1 ? 1.5f : 2.3f;

            AddCrowdBank(new Vector3(0f, 0f, -margin), width, standDepth, standHeight,
                spacing, true, palette);
            AddCrowdBank(new Vector3(0f, 0f, length + margin), width, standDepth, standHeight,
                spacing, true, palette);
            AddCrowdBank(new Vector3(-margin, 0f, 0f), length, standDepth, standHeight,
                spacing, false, palette);
            AddCrowdBank(new Vector3(width + margin, 0f, 0f), length, standDepth, standHeight,
                spacing, false, palette);

            Random.state = previous;
            return End("RetroCrowd");
        }

        private static void AddCrowdBank(Vector3 origin, float span, float depth, float height,
            float spacing, bool alongX, Color32[] palette)
        {
            int columns = Mathf.Max(4, Mathf.RoundToInt(span / spacing));
            int rows = Mathf.Max(3, Mathf.RoundToInt(depth / spacing));

            for (int r = 0; r < rows; r++)
            {
                float t = rows <= 1 ? 0f : r / (float)(rows - 1);
                float y = 1.2f + t * height;
                float back = t * depth;

                for (int c = 0; c < columns; c++)
                {
                    if (Random.value > 0.88f) continue; // empty seats

                    float along = (c + Random.Range(-0.2f, 0.2f)) * (span / columns);
                    Vector3 position = alongX
                        ? new Vector3(along, y, origin.z + (origin.z < 0f ? -back : back))
                        : new Vector3(origin.x + (origin.x < 0f ? -back : back), y, along);

                    Color32 colour = palette[Random.Range(0, palette.Length)];
                    AddBillboard(position, 0.42f, 0.62f, alongX, colour);
                }
            }
        }

        private static void AddBillboard(Vector3 centre, float width, float height, bool facingZ,
            Color32 colour)
        {
            Vector3 right = facingZ ? Vector3.right : Vector3.forward;
            Vector3 up = Vector3.up;
            Vector3 normal = facingZ ? Vector3.forward : Vector3.right;

            Vector3 a = centre - right * width * 0.5f;
            Vector3 b = centre + right * width * 0.5f;
            Vector3 c = b + up * height;
            Vector3 d = a + up * height;

            AddQuad(a, b, c, d, normal, colour);
        }

        /// <summary>A flat shadow blob, cheaper by far than a real shadow on a low-end phone.</summary>
        public static Mesh BuildShadowQuad(float radius)
        {
            Begin();
            Color32 shadow = new Color32(0, 0, 0, 90);
            AddQuad(
                new Vector3(-radius, 0f, -radius),
                new Vector3(radius, 0f, -radius),
                new Vector3(radius, 0f, radius),
                new Vector3(-radius, 0f, radius),
                Vector3.up, shadow);
            return End("RetroShadow");
        }
    }
}
