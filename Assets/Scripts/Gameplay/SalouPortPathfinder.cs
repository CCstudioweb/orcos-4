using System;
using System.Collections.Generic;
using Orcos4.Characters;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Real-time 2D Grid A* Pathfinder for Port Esportiu de Salou.
    /// - Bakes dry, solid port walkways strictly inside the enclosed arena on Start().
    /// - Dynamically stamps active BarricadeTraps so blocking the East Entrance (Player_Spawn)
    ///   automatically reroutes orcs along the North Quay waterfront / West flank of La Terrassa!
    /// - Prevents full path seal-off via CanPlaceBarricadeAt() (classic Orcs Must Die! 3 rule).
    /// - Supports both Spawn 1 (Barco DORIMAR / Gasolinera) and Spawn 2 (Jet Ski Tours Platforms, Wave 2+).
    /// Zero mutable static fields.
    /// </summary>
    public class SalouPortPathfinder : MonoBehaviour
    {
        [Header("Grid Coverage (Port Esportiu de Salou)")]
        public float minX = -102f;
        public float maxX = 70f;
        public float minZ = -218f;
        public float maxZ = 48f;
        public float cellSize = 1.5f;

        [Header("Walkability Rules")]
        public float minGroundY = 1.12f;
        public float maxGroundY = 3.25f;
        public float maxStepHeight = 0.58f;
        public float agentRadius = 0.38f;
        public float edgePenaltyCost = 0.55f;

        [Header("Key Markers (Auto-Resolved by Name)")]
        public string dorimarSpawnName = "Spawn_Gasolinera_Dorimar";
        public string jetSkiSpawnName = "Spawn_JetSkiTours_Platforms";
        public string riftMarkerName = "Rift_Terraza_Nautic";

        private int _width;
        private int _height;
        private bool[] _baseWalkable;
        private float[] _groundY;
        private bool[] _nearEdge;
        private bool[] _barricadeBlocked;
        private bool _isBaked;

        // Reusable A* buffers (zero GC alloc during runtime queries!)
        private float[] _gScore;
        private int[] _cameFrom;
        private int[] _closedGen;
        private int[] _openGen;
        private int _searchGen;
        private readonly List<int> _openHeap = new List<int>(2048);
        private readonly List<float> _openF = new List<float>(2048);
        private readonly Collider[] _overlapBuf = new Collider[24];
        private readonly RaycastHit[] _rayBuf = new RaycastHit[16];

        private Vector3 _dorimarSpawnPos;
        private Vector3 _jetSkiSpawnPos;
        private Vector3 _riftPos;
        private bool _hasJetSkiSpawn;

        private Vector3[] _cachedDorimarRoute;
        private Vector3[] _cachedJetSkiRoute;

        public bool IsBaked => _isBaked;
        public bool HasJetSkiSpawn => _hasJetSkiSpawn;
        public Vector3 DorimarSpawnPos => _dorimarSpawnPos;
        public Vector3 JetSkiSpawnPos => _jetSkiSpawnPos;
        public Vector3 RiftPos => _riftPos;
        public Vector3[] CachedDorimarRoute => _cachedDorimarRoute;
        public Vector3[] CachedJetSkiRoute => _cachedJetSkiRoute;

        private void Awake()
        {
            ResolveMarkers();
        }

        private void Start()
        {
            EnsureBaked();
            RefreshBarricadesAndRoutes(false);
        }

        public void EnsureBaked()
        {
            if (_isBaked) return;
            ResolveMarkers();
            BakeBaseGrid();
        }

        private void ResolveMarkers()
        {
            var dor = GameObject.Find(dorimarSpawnName);
            _dorimarSpawnPos = dor != null ? dor.transform.position : new Vector3(-83.5f, 1.45f, -203.2f);

            var jet = GameObject.Find(jetSkiSpawnName);
            if (jet != null)
            {
                _jetSkiSpawnPos = jet.transform.position;
                _hasJetSkiSpawn = true;
            }
            else
            {
                _jetSkiSpawnPos = new Vector3(-62.5f, 1.56f, -124.2f);
                _hasJetSkiSpawn = true;
            }

            var rift = GameObject.Find(riftMarkerName);
            _riftPos = rift != null ? rift.transform.position : new Vector3(-2.5f, 1.55f, -41.5f);
        }

        private void BakeBaseGrid()
        {
            _width = Mathf.Max(8, Mathf.CeilToInt((maxX - minX) / cellSize));
            _height = Mathf.Max(8, Mathf.CeilToInt((maxZ - minZ) / cellSize));
            int total = _width * _height;

            _baseWalkable = new bool[total];
            _groundY = new float[total];
            _nearEdge = new bool[total];
            _barricadeBlocked = new bool[total];
            _gScore = new float[total];
            _cameFrom = new int[total];
            _closedGen = new int[total];
            _openGen = new int[total];
            _searchGen = 0;

            bool[] rawWalk = new bool[total];

            for (int iz = 0; iz < _height; iz++)
            {
                float wz = minZ + (iz + 0.5f) * cellSize;
                for (int ix = 0; ix < _width; ix++)
                {
                    float wx = minX + (ix + 0.5f) * cellSize;
                    int idx = iz * _width + ix;

                    if (!SampleStaticDryGround(wx, wz, out float gy))
                    {
                        continue;
                    }

                    // Verify standing clearance (ignoring dynamic Traps, Enemies, and Heroes)
                    if (HasStaticObstacle(wx, gy, wz))
                    {
                        continue;
                    }

                    rawWalk[idx] = true;
                    _groundY[idx] = gy;
                }
            }

            // Flood-fill from Rift_Terraza_Nautic so ONLY cells inside the enclosed Port Arena are kept!
            int riftCell = FindNearestWalkableInRaw(WorldToCell(_riftPos), rawWalk, 5);
            if (riftCell >= 0)
            {
                var q = new Queue<int>(4096);
                _baseWalkable[riftCell] = true;
                q.Enqueue(riftCell);

                int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
                int[] dz = { 0, 0, 1, -1, 1, -1, 1, -1 };

                while (q.Count > 0)
                {
                    int cur = q.Dequeue();
                    int cx = cur % _width;
                    int cz = cur / _width;
                    float cy = _groundY[cur];

                    for (int d = 0; d < 8; d++)
                    {
                        int nx = cx + dx[d];
                        int nz = cz + dz[d];
                        if (nx < 0 || nx >= _width || nz < 0 || nz >= _height) continue;
                        int nIdx = nz * _width + nx;
                        if (_baseWalkable[nIdx] || !rawWalk[nIdx]) continue;
                        if (Mathf.Abs(_groundY[nIdx] - cy) > maxStepHeight) continue;

                        // Prevent diagonal corner cutting through walls/water
                        if (d >= 4)
                        {
                            int aIdx = cz * _width + nx;
                            int bIdx = nz * _width + cx;
                            if (!rawWalk[aIdx] || !rawWalk[bIdx]) continue;
                        }

                        _baseWalkable[nIdx] = true;
                        q.Enqueue(nIdx);
                    }
                }
            }

            // Mark edge-adjacent cells (1 cell from water or wall) so A* prefers walking cleanly down the center of quays!
            for (int iz = 1; iz < _height - 1; iz++)
            {
                for (int ix = 1; ix < _width - 1; ix++)
                {
                    int idx = iz * _width + ix;
                    if (!_baseWalkable[idx]) continue;
                    if (!_baseWalkable[idx - 1] || !_baseWalkable[idx + 1] ||
                        !_baseWalkable[idx - _width] || !_baseWalkable[idx + _width])
                    {
                        _nearEdge[idx] = true;
                    }
                }
            }

            _isBaked = true;
        }

        private bool SampleStaticDryGround(float wx, float wz, out float bestY)
        {
            bestY = -999f;
            // Keep the outside marching files clear of the coping too.
            if (Orcos4.Environment.TerrassaPools.Contains(wx,wz,agentRadius+1f)) return false;
            int count = Physics.RaycastNonAlloc(new Vector3(wx, 10f, wz), Vector3.down, _rayBuf, 12f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var h = _rayBuf[i];
                if (h.collider == null) continue;
                if (IsIgnoredDynamicCollider(h.collider)) continue;
                string cn = h.collider.name;
                if (cn.Contains("Terrassa - taules")) return false;
                if (cn.Contains("Water") || cn.Contains("Sea") || cn.Contains("Ocean") ||
                    cn.Contains("Slat_") || cn.Contains("CrossBeam_") || cn.Contains("MainBeam_") ||
                    cn.Contains("Roof") || cn.Contains("Canopy"))
                    continue;

                if (h.point.y >= minGroundY && h.point.y <= maxGroundY && h.normal.y >= 0.72f)
                {
                    if (h.point.y > bestY) bestY = h.point.y;
                }
            }
            return bestY >= minGroundY;
        }

        private bool HasStaticObstacle(float wx, float gy, float wz)
        {
            Vector3 p1 = new Vector3(wx, gy + 0.50f, wz);
            Vector3 p2 = new Vector3(wx, gy + 1.65f, wz);
            int count = Physics.OverlapCapsuleNonAlloc(p1, p2, agentRadius, _overlapBuf, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var col = _overlapBuf[i];
                if (col == null || IsIgnoredDynamicCollider(col)) continue;
                return true;
            }
            return false;
        }

        private static bool IsIgnoredDynamicCollider(Collider col)
        {
            if (col.GetComponentInParent<TrapBase>() != null) return true;
            if (col.GetComponentInParent<IDamageableEnemy>() != null) return true;
            if (col.GetComponentInParent<HeroLocomotionController>() != null) return true;
            if (col.GetComponentInParent<MagicBoltProjectile>() != null) return true;
            return false;
        }

        /// <summary>
        /// Refreshes all active BarricadeTrap cells, recalculates cached spawn->rift routes,
        /// and optionally reroutes every living EnemyAgent in the scene onto the new detour!
        /// </summary>
        public void RefreshBarricadesAndRoutes(bool rerouteLivingEnemies = true, BarricadeTrap ignoreBarricade = null)
        {
            EnsureBaked();
            Array.Clear(_barricadeBlocked, 0, _barricadeBlocked.Length);

            BarricadeTrap[] barricades = FindObjectsByType<BarricadeTrap>();
            for (int i = 0; i < barricades.Length; i++)
            {
                var b = barricades[i];
                if (b == null || b == ignoreBarricade || b.IsDestroyed || !b.gameObject.activeInHierarchy) continue;
                StampBarricadeFootprint(_barricadeBlocked, b.transform.position, b.transform.rotation, true);
            }

            _cachedDorimarRoute = ComputeSmoothedPath(_dorimarSpawnPos, _riftPos, null);
            _cachedJetSkiRoute = _hasJetSkiSpawn ? ComputeSmoothedPath(_jetSkiSpawnPos, _riftPos, null) : null;

            if (rerouteLivingEnemies)
            {
                EnemyAgent[] agents = FindObjectsByType<EnemyAgent>();
                for (int i = 0; i < agents.Length; i++)
                {
                    var ag = agents[i];
                    if (ag == null || ag.IsDead || ag.isRemoteControlled) continue;
                    Vector3[] fresh = ComputeSmoothedPath(ag.transform.position, _riftPos, null);
                    if (fresh != null && fresh.Length >= 2)
                    {
                        ag.UpdateDynamicRoute(fresh);
                    }
                }
            }
        }

        /// <summary>
        /// Orcs Must Die! 3 Anti-Full-Block validation: returns true ONLY if placing a Barricade at (pos, rot)
        /// leaves at least one valid open route from BOTH Barco DORIMAR and Jet Ski Tours Platforms to the Rift!
        /// </summary>
        public bool CanPlaceBarricadeAt(Vector3 pos, Quaternion rot)
        {
            EnsureBaked();

            // Temporarily collect cells that this candidate barricade would block
            var extraBlocked = new HashSet<int>();
            CollectBarricadeCells(pos, rot, extraBlocked);
            if (extraBlocked.Count == 0) return true;

            bool dorimarOk = HasValidPath(_dorimarSpawnPos, _riftPos, extraBlocked);
            if (!dorimarOk) return false;

            if (_hasJetSkiSpawn)
            {
                bool jetSkiOk = HasValidPath(_jetSkiSpawnPos, _riftPos, extraBlocked);
                if (!jetSkiOk) return false;
            }

            return true;
        }

        public Vector3[] ComputeRouteFrom(Vector3 worldStart)
        {
            EnsureBaked();
            return ComputeSmoothedPath(worldStart, _riftPos, null);
        }

        private void StampBarricadeFootprint(bool[] mask, Vector3 pos, Quaternion rot, bool value)
        {
            var cells = new HashSet<int>();
            CollectBarricadeCells(pos, rot, cells);
            foreach (int idx in cells)
            {
                if (idx >= 0 && idx < mask.Length) mask[idx] = value;
            }
        }

        private void CollectBarricadeCells(Vector3 pos, Quaternion rot, HashSet<int> outCells)
        {
            // Barricade is 2.4m wide (local X) x 0.75m deep (local Z); add 0.45m enemy clearance margin
            float halfW = 1.45f;
            float halfD = 0.72f;
            float maxExtent = Mathf.Max(halfW, halfD) + cellSize;

            int minIx = Mathf.Clamp(Mathf.FloorToInt((pos.x - maxExtent - minX) / cellSize), 0, _width - 1);
            int maxIx = Mathf.Clamp(Mathf.FloorToInt((pos.x + maxExtent - minX) / cellSize), 0, _width - 1);
            int minIz = Mathf.Clamp(Mathf.FloorToInt((pos.z - maxExtent - minZ) / cellSize), 0, _height - 1);
            int maxIz = Mathf.Clamp(Mathf.FloorToInt((pos.z + maxExtent - minZ) / cellSize), 0, _height - 1);

            Quaternion invRot = Quaternion.Inverse(rot);
            for (int iz = minIz; iz <= maxIz; iz++)
            {
                float wz = minZ + (iz + 0.5f) * cellSize;
                for (int ix = minIx; ix <= maxIx; ix++)
                {
                    float wx = minX + (ix + 0.5f) * cellSize;
                    Vector3 local = invRot * new Vector3(wx - pos.x, 0f, wz - pos.z);
                    if (Mathf.Abs(local.x) <= halfW && Mathf.Abs(local.z) <= halfD)
                    {
                        outCells.Add(iz * _width + ix);
                    }
                }
            }
        }

        private bool HasValidPath(Vector3 startWorld, Vector3 goalWorld, HashSet<int> extraBlocked)
        {
            int startIdx = FindNearestOpenCell(WorldToCell(startWorld), extraBlocked, 5);
            int goalIdx = FindNearestOpenCell(WorldToCell(goalWorld), extraBlocked, 5);
            if (startIdx < 0 || goalIdx < 0) return false;
            return RunAStar(startIdx, goalIdx, extraBlocked) >= 0;
        }

        private Vector3[] ComputeSmoothedPath(Vector3 startWorld, Vector3 goalWorld, HashSet<int> extraBlocked)
        {
            int startIdx = FindNearestOpenCell(WorldToCell(startWorld), extraBlocked, 6);
            int goalIdx = FindNearestOpenCell(WorldToCell(goalWorld), extraBlocked, 6);
            if (startIdx < 0 || goalIdx < 0) return null;

            int endIdx = RunAStar(startIdx, goalIdx, extraBlocked);
            if (endIdx < 0) return null;

            // Reconstruct cell sequence start -> goal
            var rawCells = new List<int>(128);
            int cur = endIdx;
            int safety = 0;
            while (cur >= 0 && safety++ < 4096)
            {
                rawCells.Add(cur);
                if (cur == startIdx) break;
                cur = _cameFrom[cur];
            }
            rawCells.Reverse();
            if (rawCells.Count < 2) return new[] { startWorld, goalWorld };

            // String-pull smoothing: greedily skip collinear/clear-LOS intermediate cells
            var smooth = new List<Vector3>(32);
            smooth.Add(CellToWorld(rawCells[0]));

            int anchor = 0;
            while (anchor < rawCells.Count - 1)
            {
                int furthest = anchor + 1;
                int maxProbe = Mathf.Min(rawCells.Count - 1, anchor + 18);
                for (int probe = maxProbe; probe > anchor + 1; probe--)
                {
                    if (HasGridLineOfSight(rawCells[anchor], rawCells[probe], extraBlocked))
                    {
                        furthest = probe;
                        break;
                    }
                }
                smooth.Add(CellToWorld(rawCells[furthest]));
                anchor = furthest;
            }

            // Pin final waypoint directly onto the Rift center
            smooth[smooth.Count - 1] = new Vector3(_riftPos.x, _groundY[rawCells[rawCells.Count - 1]], _riftPos.z);
            return smooth.ToArray();
        }

        private bool HasGridLineOfSight(int idxA, int idxB, HashSet<int> extraBlocked)
        {
            int x0 = idxA % _width, z0 = idxA / _width;
            int x1 = idxB % _width, z1 = idxB / _width;
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(z1 - z0)) * 2;
            if (steps <= 1) return true;

            float prevY = _groundY[idxA];
            for (int s = 1; s < steps; s++)
            {
                float t = s / (float)steps;
                int ix = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
                int iz = Mathf.RoundToInt(Mathf.Lerp(z0, z1, t));
                int idx = iz * _width + ix;
                if (!IsCellOpen(idx, extraBlocked)) return false;
                if (Mathf.Abs(_groundY[idx] - prevY) > maxStepHeight) return false;
                // Avoid cutting right next to an obstacle/quay edge during smoothing
                if (_nearEdge[idx] && s > 1 && s < steps - 1) return false;
                prevY = _groundY[idx];
            }
            return true;
        }

        private int RunAStar(int startIdx, int goalIdx, HashSet<int> extraBlocked)
        {
            _searchGen++;
            if (_searchGen >= int.MaxValue - 2)
            {
                Array.Clear(_closedGen, 0, _closedGen.Length);
                Array.Clear(_openGen, 0, _openGen.Length);
                _searchGen = 1;
            }

            _openHeap.Clear();
            _openF.Clear();

            int gx = goalIdx % _width;
            int gz = goalIdx / _width;

            _gScore[startIdx] = 0f;
            _cameFrom[startIdx] = -1;
            _openGen[startIdx] = _searchGen;
            HeapPush(startIdx, Heuristic(startIdx % _width, startIdx / _width, gx, gz));

            int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
            int[] dz = { 0, 0, 1, -1, 1, -1, 1, -1 };
            float[] stepCost = { 1f, 1f, 1f, 1f, 1.4142f, 1.4142f, 1.4142f, 1.4142f };

            int expansions = 0;
            while (_openHeap.Count > 0 && expansions++ < 25000)
            {
                int cur = HeapPop();
                if (cur == goalIdx) return cur;
                if (_closedGen[cur] == _searchGen) continue;
                _closedGen[cur] = _searchGen;

                int cx = cur % _width;
                int cz = cur / _width;
                float cy = _groundY[cur];
                float curG = _gScore[cur];

                for (int d = 0; d < 8; d++)
                {
                    int nx = cx + dx[d];
                    int nz = cz + dz[d];
                    if (nx < 0 || nx >= _width || nz < 0 || nz >= _height) continue;
                    int nIdx = nz * _width + nx;
                    if (_closedGen[nIdx] == _searchGen) continue;
                    if (!IsCellOpen(nIdx, extraBlocked)) continue;
                    if (Mathf.Abs(_groundY[nIdx] - cy) > maxStepHeight) continue;

                    if (d >= 4)
                    {
                        if (!IsCellOpen(cz * _width + nx, extraBlocked) || !IsCellOpen(nz * _width + cx, extraBlocked))
                            continue;
                    }

                    float moveCost = stepCost[d] + (_nearEdge[nIdx] ? edgePenaltyCost : 0f);
                    float tentativeG = curG + moveCost;

                    if (_openGen[nIdx] != _searchGen || tentativeG < _gScore[nIdx])
                    {
                        _cameFrom[nIdx] = cur;
                        _gScore[nIdx] = tentativeG;
                        _openGen[nIdx] = _searchGen;
                        HeapPush(nIdx, tentativeG + Heuristic(nx, nz, gx, gz));
                    }
                }
            }

            return -1;
        }

        private bool IsCellOpen(int idx, HashSet<int> extraBlocked)
        {
            if (idx < 0 || idx >= _baseWalkable.Length) return false;
            if (!_baseWalkable[idx] || _barricadeBlocked[idx]) return false;
            if (extraBlocked != null && extraBlocked.Contains(idx)) return false;
            return true;
        }

        private static float Heuristic(int x0, int z0, int x1, int z1)
        {
            int dx = Mathf.Abs(x1 - x0);
            int dz = Mathf.Abs(z1 - z0);
            return (dx + dz) + (1.4142f - 2f) * Mathf.Min(dx, dz);
        }

        private void HeapPush(int node, float fScore)
        {
            int i = _openHeap.Count;
            _openHeap.Add(node);
            _openF.Add(fScore);
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (_openF[parent] <= fScore) break;
                _openHeap[i] = _openHeap[parent];
                _openF[i] = _openF[parent];
                i = parent;
            }
            _openHeap[i] = node;
            _openF[i] = fScore;
        }

        private int HeapPop()
        {
            int root = _openHeap[0];
            int last = _openHeap.Count - 1;
            int node = _openHeap[last];
            float f = _openF[last];
            _openHeap.RemoveAt(last);
            _openF.RemoveAt(last);

            if (last > 0)
            {
                int i = 0;
                int half = last >> 1;
                while (i < half)
                {
                    int child = (i << 1) + 1;
                    int right = child + 1;
                    if (right < last && _openF[right] < _openF[child]) child = right;
                    if (f <= _openF[child]) break;
                    _openHeap[i] = _openHeap[child];
                    _openF[i] = _openF[child];
                    i = child;
                }
                _openHeap[i] = node;
                _openF[i] = f;
            }
            return root;
        }

        private Vector2Int WorldToCell(Vector3 pos)
        {
            int ix = Mathf.Clamp(Mathf.FloorToInt((pos.x - minX) / cellSize), 0, _width - 1);
            int iz = Mathf.Clamp(Mathf.FloorToInt((pos.z - minZ) / cellSize), 0, _height - 1);
            return new Vector2Int(ix, iz);
        }

        private Vector3 CellToWorld(int idx)
        {
            int ix = idx % _width;
            int iz = idx / _width;
            return new Vector3(minX + (ix + 0.5f) * cellSize, _groundY[idx], minZ + (iz + 0.5f) * cellSize);
        }

        private int FindNearestWalkableInRaw(Vector2Int c, bool[] raw, int maxRadius)
        {
            for (int r = 0; r <= maxRadius; r++)
            {
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Abs(dx) != r && Mathf.Abs(dz) != r) continue;
                    int nx = c.x + dx, nz = c.y + dz;
                    if (nx < 0 || nx >= _width || nz < 0 || nz >= _height) continue;
                    int idx = nz * _width + nx;
                    if (raw[idx]) return idx;
                }
            }
            return -1;
        }

        private int FindNearestOpenCell(Vector2Int c, HashSet<int> extraBlocked, int maxRadius)
        {
            for (int r = 0; r <= maxRadius; r++)
            {
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Abs(dx) != r && Mathf.Abs(dz) != r) continue;
                    int nx = c.x + dx, nz = c.y + dz;
                    if (nx < 0 || nx >= _width || nz < 0 || nz >= _height) continue;
                    int idx = nz * _width + nx;
                    if (IsCellOpen(idx, extraBlocked)) return idx;
                }
            }
            return -1;
        }
    }
}
