using UnityEngine;

namespace Orcos4.Environment
{
    // Match the two intersecting arcs in SalouTerrace.Pool, plus the children's
    // basin. Water is rendered in a combined mesh, above the walkable tiles.
    public static class TerrassaPools
    {
        public static Vector2 Main => new(10.5f,-43.5f);
        public static Vector2 Lobe => new(14f,-49.5f);
        public const float Radius = 6.08f;
        public const float LobeRadius = 2.74f;
        public const float SurfaceY = 1.84f;

        public static bool Contains(float x,float z,float clearance=0)
        {
            if (z > -34f || z < -56f || x < -12f || x > 21f) return false;
            var point = new Vector2(x,z);
            float a = Radius+clearance, b = LobeRadius+clearance;
            return (point-Main).sqrMagnitude<a*a || (point-Lobe).sqrMagnitude<b*b ||
                (Mathf.Abs(x+5.2f)<2.9f+clearance && Mathf.Abs(z+48.7f)<1.3f+clearance);
        }

        public static bool InWater(Vector3 feet) => feet.y<SurfaceY+.045f && Contains(feet.x,feet.z);
    }
}
