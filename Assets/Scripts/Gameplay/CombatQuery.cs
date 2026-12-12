using System;
using UnityEngine;

namespace Orcos4.Gameplay
{
    // One workspace per attack source. Grow and retry on saturation: Physics
    // returns unsorted hits, so a partially full selection can miss a nearer wall.
    internal sealed class CombatQuery
    {
        private Collider[] _near = new Collider[48];
        private RaycastHit[] _hits = new RaycastHit[16];

        public int Gather(Vector3 origin, float radius, out Collider[] results)
        {
            int n;
            while ((n = Physics.OverlapSphereNonAlloc(origin, radius, _near, ~0,
                QueryTriggerInteraction.Ignore)) == _near.Length)
                Array.Resize(ref _near, _near.Length * 2);
            results = _near;
            return n;
        }

        public bool Visible(Transform owner, Vector3 start, IDamageableEnemy target)
        {
            Vector3 end = target.EnemyTransform.position + Vector3.up * (target.IsBoss ? 1.42f : 1.03f);
            Vector3 ray = end - start;
            float distance = ray.magnitude;
            return distance <= .02f || !Cast(owner, start, ray / distance, distance, 0, true, out _);
        }

        public bool Cast(Transform owner, Vector3 start, Vector3 direction, float distance,
            float radius, bool sceneryOnly, out RaycastHit best)
        {
            int n;
            while (true)
            {
                n = radius > 0
                    ? Physics.SphereCastNonAlloc(start, radius, direction, _hits, distance, ~0, QueryTriggerInteraction.Ignore)
                    : Physics.RaycastNonAlloc(start, direction, _hits, distance, ~0, QueryTriggerInteraction.Ignore);
                if (n < _hits.Length) break;
                Array.Resize(ref _hits, _hits.Length * 2);
            }
            best = default;
            float closest = float.MaxValue;
            for (int i = 0; i < n; ++i)
            {
                var h = _hits[i];
                var c = h.collider;
                if (!c || h.distance >= closest || (owner && c.transform.IsChildOf(owner))) continue;
                var enemy = c.GetComponentInParent<IDamageableEnemy>();
                if (enemy != null && (sceneryOnly || enemy.IsDead)) continue;
                closest = h.distance;
                best = h;
            }
            return closest < float.MaxValue;
        }
    }
}
