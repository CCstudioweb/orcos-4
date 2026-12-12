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
        private GameObject _ghostBody;
        private GameObject _ghostArrow;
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
        }

        private void HandleRemoteTrapPlaced(CoopTrapEventPayload evt)
        {
            Vector3 pos = new Vector3(evt.x, evt.y, evt.z);
            SpawnNetworkedTrap(evt.slot, pos, evt.yaw, true);
        }

        public GameObject SpawnNetworkedTrap(int slot, Vector3 pos, float yaw, bool spendGoldOnHost = false)
        {
            GameObject prefab = GetTrapPrefab(slot);
            if (prefab == null) return null;
            if (OverlapsExistingTrap(pos, 1.15f)) return null;
            if (slot == 0 && RefreshBarricadeCount() >= MaxBarricadeCount) return null;

            if (spendGoldOnHost && waveManager != null && (_coop == null || _coop.IsHost))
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
            if (_coop != null && _coop.IsLobbyOpen)
            {
                if (_ghostRoot != null && _ghostRoot.activeSelf) _ghostRoot.SetActive(false);
                return;
            }

            _barricadeCountRefreshTimer -= Time.deltaTime;
            if (_barricadeCountRefreshTimer <= 0f)
            {
                RefreshBarricadeCount();
            }

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return;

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
            RaycastHit[] hits = Physics.RaycastAll(ray, maxPlaceRange, ~0, QueryTriggerInteraction.Ignore);

            bool foundGround = false;
            float bestDist = float.MaxValue;
            RaycastHit bestHit = default;

            for (int i = 0; i < hits.Length; i++)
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

            bool flatAndDry = bestHit.normal.y > 0.85f && gy > minGroundY;
            bool clearOfOtherTraps = !OverlapsExistingTrap(_snappedPos, 1.35f);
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

            Color tint = _hasValidPlacement
                ? new Color(0.18f, 0.95f, 0.44f, 0.48f)
                : new Color(0.96f, 0.22f, 0.22f, 0.52f);
            if (_ghostMat != null)
            {
                if (_ghostMat.HasProperty("_BaseColor")) _ghostMat.SetColor("_BaseColor", tint);
                if (_ghostMat.HasProperty("_Color")) _ghostMat.SetColor("_Color", tint);
            }
        }

        private bool OverlapsExistingTrap(Vector3 pos, float minSpacing)
        {
            TrapBase[] existing = FindObjectsByType<TrapBase>();
            for (int i = 0; i < existing.Length; i++)
            {
                var t = existing[i];
                if (t == null) continue;
                Vector3 a = new Vector3(t.transform.position.x, 0f, t.transform.position.z);
                Vector3 b = new Vector3(pos.x, 0f, pos.z);
                if (Vector3.Distance(a, b) < minSpacing) return true;
            }
            return false;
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
                    if (_hud != null) _hud.ShowToast("¡No puedes cerrar todos los caminos a la Grieta!", new Color(0.96f, 0.28f, 0.24f), 2.0f);
                }
                return;
            }

            GameObject prefab = GetTrapPrefab(_selectedSlot);
            if (prefab == null) return;

            int cost = GetTrapCost(_selectedSlot);
            if (waveManager != null && !waveManager.TrySpendGold(cost))
            {
                return;
            }

            GameObject placed = Instantiate(prefab, _snappedPos, Quaternion.Euler(0f, _rotationYaw, 0f));
            placed.name = $"PlayerTrap_{GetTrapName(_selectedSlot)}";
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
            if (_selectedSlot == 0)
            {
                RefreshBarricadeCount();
                _lastPathCheckYaw = -999f;
                if (_pathfinder == null) _pathfinder = FindAnyObjectByType<SalouPortPathfinder>();
                if (_pathfinder != null) _pathfinder.RefreshBarricadesAndRoutes(true);
            }
            if (_coop != null && _coop.IsInRoom)
            {
                _coop.QueueTrapPlacedEvent(_selectedSlot, _snappedPos, _rotationYaw);
            }
        }

        private void UpdateAimedTrapForSell()
        {
            _aimedSellTrap = null;
            Camera cam = Camera.main;
            if (cam == null) return;

            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, maxPlaceRange, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                var trap = h.collider.GetComponentInParent<TrapBase>();
                if (trap != null && h.distance < bestDist)
                {
                    bestDist = h.distance;
                    _aimedSellTrap = trap;
                }
            }
        }

        private void SellAimedTrap()
        {
            if (_aimedSellTrap == null) return;
            string soldName = _aimedSellTrap.trapName;
            var soldBarricade = _aimedSellTrap as BarricadeTrap;
            int refund = _aimedSellTrap.Sell();
            _aimedSellTrap = null;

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
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _ghostMat = new Material(shader);
            // Configure URP Unlit transparency cleanly
            if (_ghostMat.HasProperty("_Surface")) _ghostMat.SetFloat("_Surface", 1f);
            if (_ghostMat.HasProperty("_Blend")) _ghostMat.SetFloat("_Blend", 0f);
            if (_ghostMat.HasProperty("_SrcBlend")) _ghostMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (_ghostMat.HasProperty("_DstBlend")) _ghostMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (_ghostMat.HasProperty("_ZWrite")) _ghostMat.SetFloat("_ZWrite", 0f);
            _ghostMat.renderQueue = 3000;

            _ghostRoot = new GameObject("TrapGhostPreview");
            _ghostBody = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _ghostBody.name = "GhostBody";
            Destroy(_ghostBody.GetComponent<Collider>());
            _ghostBody.transform.SetParent(_ghostRoot.transform, false);
            _ghostBody.GetComponent<Renderer>().sharedMaterial = _ghostMat;

            // Directional forward arrow (shows Spring Flip launch direction / Barricade facing!)
            _ghostArrow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _ghostArrow.name = "GhostDirectionArrow";
            Destroy(_ghostArrow.GetComponent<Collider>());
            _ghostArrow.transform.SetParent(_ghostRoot.transform, false);
            _ghostArrow.transform.localPosition = new Vector3(0f, 0.25f, 1.35f);
            _ghostArrow.transform.localScale = new Vector3(0.45f, 0.14f, 0.85f);
            _ghostArrow.GetComponent<Renderer>().sharedMaterial = _ghostMat;

            UpdateGhostShape();
            _ghostRoot.SetActive(false);
        }

        private void UpdateGhostShape()
        {
            if (_ghostBody == null) return;
            switch (_selectedSlot)
            {
                case 0: // Barricada (2.4m wide, 1.5m tall, 0.75m deep)
                    _ghostBody.transform.localPosition = new Vector3(0f, 0.75f, 0f);
                    _ghostBody.transform.localScale = new Vector3(2.4f, 1.5f, 0.75f);
                    if (_ghostArrow != null) _ghostArrow.SetActive(true);
                    break;
                case 1: // Pinchos (2.4 x 2.4 floor grate)
                    _ghostBody.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                    _ghostBody.transform.localScale = new Vector3(2.4f, 0.14f, 2.4f);
                    if (_ghostArrow != null) _ghostArrow.SetActive(false);
                    break;
                case 2: // Muelle (2.4 x 2.4 spring flip-pad + forward launch arrow!)
                    _ghostBody.transform.localPosition = new Vector3(0f, 0.10f, 0f);
                    _ghostBody.transform.localScale = new Vector3(2.4f, 0.18f, 2.4f);
                    if (_ghostArrow != null) _ghostArrow.SetActive(true);
                    break;
                case 3: // Alquitran (2.6 x 2.6 tar tile)
                    _ghostBody.transform.localPosition = new Vector3(0f, 0.05f, 0f);
                    _ghostBody.transform.localScale = new Vector3(2.6f, 0.08f, 2.6f);
                    if (_ghostArrow != null) _ghostArrow.SetActive(false);
                    break;
            }
        }
    }
}
