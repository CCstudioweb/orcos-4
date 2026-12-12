using Orcos4.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Orcs Must Die! Trap Placement Controller:
    /// - Keys 6-9 (or B) enter/select Trap Placement Mode with a 1.5m grid-snapping green/red translucent ghost preview.
    /// - Key V rotates 90 degrees (aim Spring Trap arrow straight into the Salou sea!).
    /// - LMB places trap (deducts Oro, enforces Barricade cap), RMB or B exits to Combat Mode, X sells aimed trap (100% Prep / 50%xHP Wave)!
    /// </summary>
    public class TrapPlacerController : MonoBehaviour
    {
        [Header("Trap Prefabs (Keys 6 - 9)")]
        public GameObject barricadePrefab;
        public GameObject floorSpikesPrefab;
        public GameObject springFlipPrefab;
        public GameObject tarPrefab;

        [Header("Placement Settings")]
        public float gridSize = 1.5f;
        public float maxPlaceRange = 18f;
        public float minGroundY = 0.65f;

        [Header("References")]
        public SalouWaveManager waveManager;
        public ThirdPersonOrbitCamera orbitCamera;
        public HeroSquadSwitcher squadSwitcher;

        private bool _inPlacementMode;
        private int _selectedSlot = 0; // 0:Barricade, 1:Spikes, 2:Spring, 3:Tar
        private float _rotationYaw;

        private GameObject _ghostRoot;
        private MeshFilter _ghostBody;
        private readonly Mesh[] _previews = new Mesh[4];
        private Material _ghostMat;
        private bool _hasValidPlacement;
        private Vector3 _snappedPos;

        private TrapBase _aimedSellTrap;
        private PlaytestHUD _hud;
        private SalouCoopManager _coop;
        private SalouPortPathfinder _pathfinder;

        private Vector3 _lastPathCheckPos;
        private float _lastPathCheckYaw = -999f;
        private bool _lastPathCheckValid = true;
        private bool _blockedAllPaths;
        private int _activeBarricadeCount;
        private float _barricadeCountRefreshTimer;
        private bool _barricadeCapReached;
        private readonly RaycastHit[] _placementHits = new RaycastHit[48];
        private readonly RaycastHit[] _sellHits = new RaycastHit[32];
        private readonly Collider[] _nearby = new Collider[96];
        private string _placementHint;
        public string PlacementHint => _placementHint;
        public bool ValidPlacement => _hasValidPlacement;
        public bool GhostVisible => _ghostRoot && _ghostRoot.activeSelf;

        public bool IsInPlacementMode => _inPlacementMode;
        public int SelectedSlot => _selectedSlot;
        public TrapBase AimedSellTrap => _aimedSellTrap;
        public int ActiveBarricadeCount => _activeBarricadeCount;
        public int MaxBarricadeCount => waveManager != null ? waveManager.MaxBarricadesAllowed : 6;

        public int RefreshBarricadeCount()
        {
            BarricadeTrap[] barricades = FindObjectsByType<BarricadeTrap>();
            int count = 0;
            for (int i = 0; i < barricades.Length; i++)
            {
                BarricadeTrap b = barricades[i];
                if (b != null && !b.IsDestroyed && !b.isSampleTrap)
                {
                    count++;
                }
            }
            _activeBarricadeCount = count;
            _barricadeCountRefreshTimer = 0.25f;
            return count;
        }

        private static int GetDefaultTrapCost(int slot)
        {
            switch (slot)
            {
                case 0: return 100; // Barricada
                case 1: return 150; // Pinchos
                case 2: return 325; // Muelle
                case 3: return 125; // Alquitrán
                default: return 100;
            }
        }

        public GameObject GetTrapPrefab(int slot)
        {
            switch (slot)
            {
                case 0: return barricadePrefab;
                case 1: return floorSpikesPrefab;
                case 2: return springFlipPrefab;
                case 3: return tarPrefab;
                default: return null;
            }
        }

        public int GetTrapCost(int slot)
        {
            int defaultCost = GetDefaultTrapCost(slot);
            GameObject pf = GetTrapPrefab(slot);
            var trap = pf != null ? pf.GetComponent<TrapBase>() : null;
            if (trap != null)
            {
                // Upgrade legacy serialized SpringFlip prefab cost (200 -> 325) without touching .prefab YAML
                if (slot == 2 && trap.goldCost == 200) return defaultCost;
                if (trap.goldCost > 0) return trap.goldCost;
            }
            return defaultCost;
        }

        public string GetTrapName(int slot)
        {
            switch (slot)
            {
                case 0: return "Barricada";
                case 1: return "Pinchos";
                case 2: return "Muelle";
                case 3: return "Alquitrán";
                default: return "Trampa";
            }
        }

        private void Awake()
        {
            CreateGhostVisual();
        }

        private void Start()
        {
            if (waveManager == null) waveManager = FindAnyObjectByType<SalouWaveManager>();
            if (orbitCamera == null && Camera.main != null) orbitCamera = Camera.main.GetComponent<ThirdPersonOrbitCamera>();
            if (squadSwitcher == null) squadSwitcher = FindAnyObjectByType<HeroSquadSwitcher>();
            _hud = FindAnyObjectByType<PlaytestHUD>();
            _pathfinder = FindAnyObjectByType<SalouPortPathfinder>();
            _coop = FindAnyObjectByType<SalouCoopManager>();
            if (_coop != null)
            {
                _coop.OnRemoteTrapPlaceReceived += HandleRemoteTrapPlaced;
            }
            RefreshBarricadeCount();
        }

        private void OnDestroy()
        {
            if (_coop != null)
            {
                _coop.OnRemoteTrapPlaceReceived -= HandleRemoteTrapPlaced;
            }
            if (_ghostRoot != null) Destroy(_ghostRoot);
            if (_ghostMat != null) Destroy(_ghostMat);
            foreach (var shape in _previews) if (shape) Destroy(shape);
        }

        private void HandleRemoteTrapPlaced(CoopTrapEventPayload evt)
        {
            if (!_coop || !_coop.IsHost || !waveManager ||
                waveManager.State == MatchState.Defeat || waveManager.State == MatchState.Victory) return;
            if (evt.sellId > 0)
            {
                var trap = waveManager.FindPlacedTrap(evt.sellId);
                if (trap) SellPlacedTrap(trap);
                return;
            }
            Vector3 pos = new Vector3(evt.x, evt.y, evt.z);
            if (!float.IsFinite(pos.x) || !float.IsFinite(pos.y) || !float.IsFinite(pos.z) ||
                !float.IsFinite(evt.yaw) || pos.y < minGroundY) return;
            if (!Physics.Raycast(pos + Vector3.up * .32f, Vector3.down, out var surface, .61f,
                ~0, QueryTriggerInteraction.Ignore) || surface.normal.y < .85f) return;
            if (evt.slot == 0 && _pathfinder && !_pathfinder.CanPlaceBarricadeAt(pos, Quaternion.Euler(0,evt.yaw,0))) return;
            SpawnNetworkedTrap(evt.slot, pos, evt.yaw, true);
        }

        public GameObject SpawnNetworkedTrap(int slot, Vector3 pos, float yaw, bool spendGoldOnHost = false)
        {
            GameObject prefab = GetTrapPrefab(slot);
            if (prefab == null) return null;
            yaw = Mathf.Round(yaw/90f)*90f;
            if (OverlapsExistingTrap(pos,slot,yaw) || !Supported(pos,slot,yaw)) return null;
            if (slot == 0 && RefreshBarricadeCount() >= MaxBarricadeCount) return null;

            if (spendGoldOnHost && waveManager != null && (_coop == null || !_coop.IsRemoteClient))
            {
                int cost = GetTrapCost(slot);
                if (!waveManager.TrySpendGold(cost)) return null;
            }

            GameObject placed = Instantiate(prefab, pos, Quaternion.Euler(0f, yaw, 0f));
            placed.name = $"PlayerTrap_{GetTrapName(slot)}";
            var trap = placed.GetComponent<TrapBase>();
            if (trap != null)
            {
                trap.isSampleTrap = false;
                trap.OnPlaced();
            }
            if (waveManager != null)
            {
                waveManager.RegisterPlayerPlacedTrap(placed);
            }
            if (slot == 0)
            {
                RefreshBarricadeCount();
                if (_pathfinder == null) _pathfinder = FindAnyObjectByType<SalouPortPathfinder>();
                if (_pathfinder != null) _pathfinder.RefreshBarricadesAndRoutes(true);
            }
            return placed;
        }

        public void ExitPlacementMode()
        {
            _inPlacementMode = false;
            _hasValidPlacement = false;
            _placementHint = string.Empty;
            if (_ghostRoot != null) _ghostRoot.SetActive(false);
        }

        public void SelectTrapSlot(int slot)
        {
            slot = Mathf.Clamp(slot, 0, 3);
            if (_inPlacementMode && _selectedSlot == slot)
            {
                ExitPlacementMode();
                return;
            }

            _selectedSlot = slot;
            _inPlacementMode = true;
            if (slot == 0) RefreshBarricadeCount();
            UpdateGhostShape();
        }

        public void TryPlaceFromExternalInput()
        {
            if (!_inPlacementMode) return;
            UpdateGhostPlacement();
            TryPlaceSelectedTrap();
        }

        public void RotateFromExternalInput()
        {
            if (!_inPlacementMode) return;
            _rotationYaw = (_rotationYaw + 90f) % 360f;
        }

        private void Update()
        {
            if (_coop == null)
            {
                _coop = FindAnyObjectByType<SalouCoopManager>();
                if (_coop != null) _coop.OnRemoteTrapPlaceReceived += HandleRemoteTrapPlaced;
            }
            if (_coop != null && _coop.GameplayInputBlocked)
            {
                if (_ghostRoot != null && _ghostRoot.activeSelf) _ghostRoot.SetActive(false);
                return;
            }

            _barricadeCountRefreshTimer -= Time.deltaTime;
            if (_inPlacementMode && _selectedSlot==0 && _barricadeCountRefreshTimer <= 0f)
            {
                RefreshBarricadeCount();
            }

            var kb = Keyboard.current;
            var mouse = orbitCamera && !orbitCamera.IsCursorLocked ? null : Mouse.current;
            // The virtual buttons also need an updated preview on keyboard-free devices.
            if (kb == null)
            {
                UpdateAimedTrapForSell();
                if (_inPlacementMode) UpdateGhostPlacement();
                return;
            }

            // Keys 6-9 enter/switch Trap Placement Mode
            if (kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame) SelectTrapSlot(0);
            else if (kb.digit7Key.wasPressedThisFrame || kb.numpad7Key.wasPressedThisFrame) SelectTrapSlot(1);
            else if (kb.digit8Key.wasPressedThisFrame || kb.numpad8Key.wasPressedThisFrame) SelectTrapSlot(2);
            else if (kb.digit9Key.wasPressedThisFrame || kb.numpad9Key.wasPressedThisFrame) SelectTrapSlot(3);
            else if (kb.bKey.wasPressedThisFrame)
            {
                if (_inPlacementMode) ExitPlacementMode();
                else SelectTrapSlot(_selectedSlot);
            }

            // Detect aimed placed trap for [X] Sell
            UpdateAimedTrapForSell();
            if (kb.xKey.wasPressedThisFrame && _aimedSellTrap != null)
            {
                SellAimedTrap();
            }

            if (!_inPlacementMode)
            {
                if (_ghostRoot != null && _ghostRoot.activeSelf) _ghostRoot.SetActive(false);
                return;
            }

            // Rotate 90 degrees with V
            if (kb.vKey.wasPressedThisFrame)
            {
                _rotationYaw = (_rotationYaw + 90f) % 360f;
            }

            // RMB cancels placement mode
            if (mouse != null && mouse.rightButton.wasPressedThisFrame)
            {
                ExitPlacementMode();
                return;
            }

            UpdateGhostPlacement();

            // LMB places selected trap
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                TryPlaceSelectedTrap();
            }
        }

        private void UpdateGhostPlacement()
        {
            Camera cam = Camera.main;
            if (cam == null || _ghostRoot == null) return;

            Transform heroTf = squadSwitcher != null && squadSwitcher.ActiveHeroObject != null
                ? squadSwitcher.ActiveHeroObject.transform
                : null;

            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            var hits = _placementHits;
            int hitCount = Physics.RaycastNonAlloc(ray, hits, maxPlaceRange, ~0, QueryTriggerInteraction.Ignore);

            bool foundGround = false;
            float bestDist = float.MaxValue;
            RaycastHit bestHit = default;

            for (int i = 0; i < hitCount; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                if (heroTf != null && h.collider.transform.IsChildOf(heroTf)) continue;
                if (h.collider.GetComponentInParent<IDamageableEnemy>() != null) continue;
                if (h.collider.GetComponentInParent<TrapBase>() != null) continue;
                if (h.collider.GetComponentInParent<MagicBoltProjectile>() != null) continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestHit = h;
                    foundGround = true;
                }
            }

            if (!foundGround)
            {
                _placementHint = "Apunta al suelo dentro del alcance";
                _hasValidPlacement = false;
                _ghostRoot.SetActive(false);
                return;
            }

            // Snap cleanly to 1.5m world grid
            float gx = Mathf.Round(bestHit.point.x / gridSize) * gridSize;
            float gz = Mathf.Round(bestHit.point.z / gridSize) * gridSize;
            float gy = bestHit.point.y;

            // Verify exact ground height at snapped center
            if (Physics.Raycast(new Vector3(gx, gy + 1.5f, gz), Vector3.down, out RaycastHit snapHit, 3.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (snapHit.collider.GetComponentInParent<TrapBase>() == null && snapHit.collider.GetComponentInParent<IDamageableEnemy>() == null)
                {
                    gy = snapHit.point.y;
                }
            }

            _snappedPos = new Vector3(gx, gy + 0.02f, gz);
            Quaternion rot = Quaternion.Euler(0f, _rotationYaw, 0f);

            _ghostRoot.SetActive(true);
            _ghostRoot.transform.position = _snappedPos;
            _ghostRoot.transform.rotation = rot;

            bool flatAndDry = bestHit.normal.y > .85f && gy > minGroundY && snapHit.collider != null &&
                snapHit.normal.y > .85f && Mathf.Abs(gy - bestHit.point.y) < .42f && Supported(_snappedPos,_selectedSlot,_rotationYaw);
            bool clearOfOtherTraps = !OverlapsExistingTrap(_snappedPos,_selectedSlot,_rotationYaw);
            bool clearOfHero = heroTf == null || Vector3.Distance(new Vector3(heroTf.position.x, 0f, heroTf.position.z), new Vector3(gx, 0f, gz)) > (_selectedSlot == 0 ? 1.45f : 0.4f);
            int cost = GetTrapCost(_selectedSlot);
            bool canAfford = waveManager == null || waveManager.Gold >= cost;

            // Classic Orcs Must Die! Barricade Path Check + Barricade Cap Check
            _blockedAllPaths = false;
            _barricadeCapReached = _selectedSlot == 0 && _activeBarricadeCount >= MaxBarricadeCount;
            bool underBarricadeCap = !_barricadeCapReached;
            bool pathStaysOpen = true;
            if (_selectedSlot == 0 && flatAndDry && clearOfOtherTraps && underBarricadeCap)
            {
                if (_pathfinder == null) _pathfinder = FindAnyObjectByType<SalouPortPathfinder>();
                if (_pathfinder != null)
                {
                    if ((_snappedPos - _lastPathCheckPos).sqrMagnitude > 0.01f || Mathf.Abs(_rotationYaw - _lastPathCheckYaw) > 0.5f)
                    {
                        _lastPathCheckPos = _snappedPos;
                        _lastPathCheckYaw = _rotationYaw;
                        _lastPathCheckValid = _pathfinder.CanPlaceBarricadeAt(_snappedPos, rot);
                    }
                    pathStaysOpen = _lastPathCheckValid;
                    _blockedAllPaths = !pathStaysOpen;
                }
            }

            _hasValidPlacement = flatAndDry && clearOfOtherTraps && clearOfHero && canAfford && pathStaysOpen && underBarricadeCap;

            _placementHint = !flatAndDry ? "Busca terreno llano y seco" :
                !clearOfHero ? "Aléjate un paso" :
                !clearOfOtherTraps ? "Casilla ocupada" :
                !underBarricadeCap ? "Límite de barricadas" :
                !pathStaysOpen ? "Deja paso hacia la fisura" :
                !canAfford ? $"Faltan {cost - waveManager.Gold} de oro" : GetTrapName(_selectedSlot);

            Color tint = _hasValidPlacement
                ? new Color(0.06f, 0.91f, 0.78f, 0.48f)
                : new Color(0.96f, 0.22f, 0.22f, 0.52f);
            if (_ghostMat != null)
            {
                if (_ghostMat.HasProperty("_BaseColor")) _ghostMat.SetColor("_BaseColor", tint);
                if (_ghostMat.HasProperty("_Color")) _ghostMat.SetColor("_Color", tint);
            }
        }

        // All rotations are snapped to quarter turns. Use the same footprint during
        // preview and host validation, including the narrow side of barricades.
        private static Vector2 HalfSize(int slot, float yaw)
        {
            if (slot != 0) return Vector2.one * (slot==3 ? 1.30f : 1.20f);
            return (Mathf.RoundToInt(yaw / 90f) & 1)==0 ? new Vector2(1.20f,.38f) : new Vector2(.38f,1.20f);
        }

        private bool Supported(Vector3 pos, int slot, float yaw)
        {
            if (Orcos4.Environment.TerrassaPools.Contains(pos.x,pos.z,.25f) || pos.y>2.25f) return false;
            Vector2 size=HalfSize(slot,yaw)*.96f;
            for (int i=0; i<4; ++i)
            {
                Vector3 p=pos+new Vector3((i&1)==0?size.x:-size.x,.34f,(i&2)==0?size.y:-size.y);
                if (Orcos4.Environment.TerrassaPools.Contains(p.x,p.z,.21f) ||
                    !Physics.Raycast(p,Vector3.down,out var hit,.59f,~0,QueryTriggerInteraction.Ignore) ||
                    hit.normal.y<.85f || hit.point.y<minGroundY || Mathf.Abs(hit.point.y-pos.y)>.24f) return false;
            }
            return true;
        }

        private bool OverlapsExistingTrap(Vector3 pos, int slot, float yaw)
        {
            Vector2 half=HalfSize(slot,yaw);
            int count = Physics.OverlapBoxNonAlloc(pos+Vector3.up*.42f, new Vector3(half.x+.16f,.74f,half.y+.16f),
                _nearby, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
            for (int i=0; i<count; ++i)
            {
                var t = _nearby[i].GetComponentInParent<TrapBase>();
                if (!t || !t.isActiveAndEnabled) continue;
                var delta = t.transform.position - pos;
                Vector2 limit = half + HalfSize((int)t.trapKind,t.transform.eulerAngles.y);
                if (Mathf.Abs(delta.x)<limit.x-.025f && Mathf.Abs(delta.z)<limit.y-.025f) return true;
            }
            return count == _nearby.Length;
        }

        private void TryPlaceSelectedTrap()
        {
            if (_selectedSlot == 0)
            {
                RefreshBarricadeCount();
                if (_activeBarricadeCount >= MaxBarricadeCount)
                {
                    if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                    if (_hud != null)
                    {
                        _hud.ShowToast(
                            $"Límite de Barricadas alcanzado ({ActiveBarricadeCount}/{MaxBarricadeCount})",
                            new Color(0.96f, 0.28f, 0.24f),
                            2.2f);
                    }
                    return;
                }
            }

            if (!_hasValidPlacement)
            {
                if (_blockedAllPaths)
                {
                    if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                    if (_hud != null) _hud.ShowToast("¡Deja un camino hasta la fisura!", new Color(0.96f, 0.28f, 0.24f), 2.0f);
                }
                return;
            }

            if (_coop && _coop.IsRemoteClient)
            {
                _coop.QueueTrapPlacedEvent(_selectedSlot, _snappedPos, _rotationYaw);
            }
            else
            {
                SpawnNetworkedTrap(_selectedSlot, _snappedPos, _rotationYaw, true);
            }
            _lastPathCheckYaw = -999f;
        }

        private void UpdateAimedTrapForSell()
        {
            _aimedSellTrap = null;
            Camera cam = Camera.main;
            if (cam == null) return;

            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            var hits = _sellHits;
            int hitCount = Physics.RaycastNonAlloc(ray, hits, maxPlaceRange, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                var trap = h.collider.GetComponentInParent<TrapBase>();
                if (trap != null && !trap.isSampleTrap && h.distance < bestDist)
                {
                    bestDist = h.distance;
                    _aimedSellTrap = trap;
                }
            }
        }

        public void SellAimedTrap()
        {
            if (!_aimedSellTrap) return;
            var trap = _aimedSellTrap;
            _aimedSellTrap = null;
            if (_coop && _coop.IsRemoteClient)
            {
                _coop.RequestTrapSale(trap.NetworkId);
                return;
            }
            SellPlacedTrap(trap);
        }

        private void SellPlacedTrap(TrapBase trap)
        {
            if (!trap || trap.isSampleTrap || !trap.isActiveAndEnabled) return;
            string soldName = trap.trapName;
            var soldBarricade = trap as BarricadeTrap;
            int refund = trap.Sell();
            if (soldBarricade != null)
            {
                RefreshBarricadeCount();
                _lastPathCheckYaw = -999f;
                if (_pathfinder == null) _pathfinder = FindAnyObjectByType<SalouPortPathfinder>();
                if (_pathfinder != null) _pathfinder.RefreshBarricadesAndRoutes(true, soldBarricade);
            }

            if (waveManager != null)
            {
                waveManager.AddGold(refund);
            }
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.ShowToast($"Vendida {soldName}: +{refund} Oro", new Color(1.0f, 0.84f, 0.24f));
            }
        }

        private void CreateGhostVisual()
        {
            // Build from the real render meshes only. Previewing a trap must not run
            // any placement effects, add colliders or register it in the game.
            _ghostMat = new Material(Resources.Load<Shader>("VFX/TrapPreview"));
            _ghostRoot = new GameObject("Vista previa de trampa");
            _ghostRoot.SetActive(false);
            _ghostBody = _ghostRoot.AddComponent<MeshFilter>();
            var renderer = _ghostRoot.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _ghostMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void UpdateGhostShape()
        {
            if (!_ghostBody) return;
            var pf = GetTrapPrefab(_selectedSlot);
            if (!pf) { _ghostBody.sharedMesh=null; return; }
            if (!_previews[_selectedSlot])
            {
                var parts=pf.GetComponentsInChildren<MeshFilter>(true);
                var geometry=new System.Collections.Generic.List<CombineInstance>(parts.Length+1);
                var basis=pf.transform.worldToLocalMatrix;
                foreach (var part in parts)
                {
                    if (!part.sharedMesh || !part.sharedMesh.isReadable) continue;
                    for (int sub=0; sub<part.sharedMesh.subMeshCount; ++sub)
                        geometry.Add(new CombineInstance
                        {
                            mesh=part.sharedMesh, subMeshIndex=sub,
                            transform=basis * part.transform.localToWorldMatrix
                        });
                }
                Mesh arrow=null;
                if (_selectedSlot==0 || _selectedSlot==2)
                {
                    arrow = new Mesh();
                    float z = _selectedSlot==0 ? .78f : 1.65f;
                    arrow.vertices=new[] {
                        new Vector3(-.41f,.08f,z-.17f), new Vector3(0,.08f,z+.22f), new Vector3(.41f,.08f,z-.17f),
                        new Vector3(.41f,.08f,z-.34f), new Vector3(0,.08f,z+.02f), new Vector3(-.41f,.08f,z-.34f)
                    };
                    arrow.triangles=new[] { 0,1,4,0,4,5,1,2,3,1,3,4 };
                    arrow.RecalculateNormals();
                    geometry.Add(new CombineInstance { mesh=arrow,transform=Matrix4x4.identity });
                }
                var shape=new Mesh { name="Plano de "+GetTrapName(_selectedSlot) };
                shape.CombineMeshes(geometry.ToArray(),true,true);
                _previews[_selectedSlot]=shape;
                if (arrow) Destroy(arrow);
            }
            _ghostBody.sharedMesh=_previews[_selectedSlot];
        }
    }
}
