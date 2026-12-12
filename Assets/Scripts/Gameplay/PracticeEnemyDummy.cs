using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Stylized cartoon Proto-Orc / Practice Target dummy for Port de Salou sandbox testing.
    /// Supports static pier-edge targets (ready to knock into the harbor water!) and patrolling/assault lane targets
    /// following real Port de Salou routes (Gasolinera / Barco Dorimar / Pantalanes -> Terraza del Nautic),
    /// with hit flash, frost slow, ragdoll physics knockback, harbor splash KO, and automatic respawn.
    /// </summary>
    [RequireComponent(typeof(CapsuleCollider))]
    [RequireComponent(typeof(Rigidbody))]
    public class PracticeEnemyDummy : MonoBehaviour, IDamageableEnemy
    {
        [Header("Enemy Profile")]
        public string enemyName = "Proto-Orc";
        public float maxHealth = 100f;
        public bool isHeavy = false;
        public bool isBoss = false;
        public float waterSurfaceY = 0.0f;
        public float respawnDelay = 3.0f;

        [Header("Patrol / Harbor Assault Lane")]
        public bool enablePatrol = false;
        public bool assaultOneWayLoop = false;
        public Vector3[] patrolWaypoints;
        public int startingWaypointIndex = 0;
        public float patrolSpeed = 3.2f;

        [Header("Optional Dynamic Scene Route Binding")]
        public string waypointsRootName = "06_Waypoints_And_Spawns";
        public string spawnMarkerName;
        public string laneContainerName;
        public string riftMarkerName = "Rift_Terraza_Nautic";

        [Header("Visual Feedback")]
        public Transform visualRoot;

        private Rigidbody _rb;
        private CapsuleCollider _col;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;

        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private int _currentWaypointIndex;

        private float _health;
        private bool _isDead;
        private bool _isRagdolled;
        private bool _drowned;
        private float _ragdollTimer;
        private float _stillTimer;
        private float _respawnTimer;
        private float _hitFlashTimer;
        private float _slowTimer;
        private float _slowFactor = 1f;
        private float _tarTimer;
        private float _burnTimer;
        private float _burnDps;
        private float _burnTickAccum;
        private float _burnVfxAccum;
        private float _walkBobPhase;
        private Vector3 _visualBaseScale = Vector3.one;
        private Vector3 _visualBaseLocalPos = Vector3.zero;
        private float _punchScale;

        private const float TarFireSynergyMultiplier = 1.35f;

        private PlaytestHUD _hud;

        public Transform EnemyTransform => transform;
        public string DisplayName => enemyName;
        public float Health => _health;
        public float MaxHealth => maxHealth;
        public float HealthNormalized => maxHealth > 0.001f ? Mathf.Clamp01(_health / maxHealth) : 0f;
        public bool IsDead => _isDead;
        public bool IsSlowed => _slowTimer > 0f;
        public bool IsBurning => _burnTimer > 0f;
        public bool IsHeavy => isHeavy || isBoss;
        public bool IsBoss => isBoss;
        public bool IsTarred => _tarTimer > 0f;

        public void ApplyContinuousSlow(float slowMultiplier, float duration)
        {
            if (_isDead) return;
            _slowTimer = Mathf.Max(_slowTimer, duration);
            _slowFactor = Mathf.Min(_slowFactor, Mathf.Clamp(slowMultiplier, 0.2f, 1f));
            UpdateVisualTint();
        }

        public void ApplyTar(float duration, float slowFactor)
        {
            if (_isDead || duration <= 0f) return;
            _tarTimer = Mathf.Max(_tarTimer, duration);
            ApplyContinuousSlow(slowFactor, duration);
            UpdateVisualTint();
        }

        public void ApplyBurn(float damagePerSecond, float duration)
        {
            if (_isDead || damagePerSecond <= 0f || duration <= 0f) return;
            _burnTimer = Mathf.Max(_burnTimer, duration);
            _burnDps = Mathf.Max(_burnDps, damagePerSecond);
            UpdateVisualTint();
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _col = GetComponent<CapsuleCollider>();
            _mpb = new MaterialPropertyBlock();

            if (visualRoot == null)
            {
                Transform found = transform.Find("Visual");
                visualRoot = found != null ? found : transform;
            }

            if (visualRoot != transform)
            {
                _visualBaseScale = visualRoot.localScale;
                _visualBaseLocalPos = visualRoot.localPosition;
            }

            _renderers = GetComponentsInChildren<Renderer>();
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;

            ConfigureRigidbodyForStanding();
            _health = maxHealth;

            if (enablePatrol && patrolWaypoints != null && patrolWaypoints.Length >= 2)
            {
                int startIdx = Mathf.Clamp(startingWaypointIndex, 0, patrolWaypoints.Length - 2);
                _currentWaypointIndex = startIdx + 1;
            }
        }

        private void Start()
        {
            _hud = FindAnyObjectByType<PlaytestHUD>();
            TryRefreshWaypointsFromScene();
        }

        private void TryRefreshWaypointsFromScene()
        {
            if (!enablePatrol || string.IsNullOrEmpty(laneContainerName)) return;

            GameObject rootGo = !string.IsNullOrEmpty(waypointsRootName) ? GameObject.Find(waypointsRootName) : null;
            Transform root = rootGo != null ? rootGo.transform : null;

            Transform spawnTf = FindNamedTransform(root, spawnMarkerName);
            Transform laneTf = FindNamedTransform(root, laneContainerName);
            Transform riftTf = FindNamedTransform(root, riftMarkerName);

            if (spawnTf == null && laneTf == null) return;

            var pts = new List<Vector3>();
            if (spawnTf != null)
            {
                pts.Add(spawnTf.position);
            }

            if (laneTf != null)
            {
                if (laneTf.childCount > 0)
                {
                    bool hasExplicitWpChildren = false;
                    for (int i = 0; i < laneTf.childCount; i++)
                    {
                        string cn = laneTf.GetChild(i).name;
                        if (cn.StartsWith("WP") || cn.StartsWith("Waypoint") || cn.StartsWith("Point") || cn.StartsWith("Node"))
                        {
                            hasExplicitWpChildren = true;
                            break;
                        }
                    }

                    for (int i = 0; i < laneTf.childCount; i++)
                    {
                        Transform child = laneTf.GetChild(i);
                        string cn = child.name;
                        if (hasExplicitWpChildren && !(cn.StartsWith("WP") || cn.StartsWith("Waypoint") || cn.StartsWith("Point") || cn.StartsWith("Node")))
                        {
                            continue;
                        }
                        if (!hasExplicitWpChildren && (cn.Contains("Line") || cn.Contains("Label") || cn.Contains("Text")))
                        {
                            continue;
                        }
                        AddDistinctWaypoint(pts, child.position);
                    }
                }
                else
                {
                    AddDistinctWaypoint(pts, laneTf.position);
                }
            }

            if (riftTf != null)
            {
                AddDistinctWaypoint(pts, riftTf.position);
            }

            if (pts.Count >= 2)
            {
                patrolWaypoints = pts.ToArray();
                assaultOneWayLoop = true;

                int startIdx = Mathf.Clamp(startingWaypointIndex, 0, patrolWaypoints.Length - 2);
                _spawnPosition = patrolWaypoints[startIdx];
                _currentWaypointIndex = startIdx + 1;

                Vector3 lookDir = patrolWaypoints[_currentWaypointIndex] - _spawnPosition;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude > 0.001f)
                {
                    _spawnRotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                }

                if (Vector3.Distance(transform.position, _spawnPosition) > 4.0f)
                {
                    transform.position = _spawnPosition;
                    transform.rotation = _spawnRotation;
                }
            }
        }

        private static void AddDistinctWaypoint(List<Vector3> pts, Vector3 pos)
        {
            if (pts.Count == 0 || Vector3.Distance(pts[pts.Count - 1], pos) > 0.5f)
            {
                pts.Add(pos);
            }
        }

        private static Transform FindNamedTransform(Transform root, string targetName)
        {
            if (string.IsNullOrEmpty(targetName)) return null;
            if (root != null)
            {
                Transform found = FindChildRecursive(root, targetName);
                if (found != null) return found;
            }
            GameObject go = GameObject.Find(targetName);
            return go != null ? go.transform : null;
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            foreach (Transform child in parent)
            {
                if (child.name == targetName) return child;
                Transform nested = FindChildRecursive(child, targetName);
                if (nested != null) return nested;
            }
            return null;
        }

        public void ResetToSpawn()
        {
            _isDead = false;
            _drowned = false;
            _isRagdolled = false;
            _health = maxHealth;
            _ragdollTimer = 0f;
            _stillTimer = 0f;
            _respawnTimer = 0f;
            _hitFlashTimer = 0f;
            _slowTimer = 0f;
            _slowFactor = 1f;
            _tarTimer = 0f;
            _burnTimer = 0f;
            _burnDps = 0f;
            _burnTickAccum = 0f;
            _burnVfxAccum = 0f;
            _punchScale = 0f;
            if (assaultOneWayLoop && patrolWaypoints != null && patrolWaypoints.Length >= 2)
            {
                int startIdx = Mathf.Clamp(startingWaypointIndex, 0, patrolWaypoints.Length - 2);
                _currentWaypointIndex = startIdx + 1;
            }
            else
            {
                _currentWaypointIndex = 0;
            }

            ConfigureRigidbodyForStanding();
            transform.position = _spawnPosition;
            transform.rotation = _spawnRotation;
            if (_col != null) _col.enabled = true;
            SetRenderersVisible(true);
            UpdateVisualTint();

            GameplayVfx.SpawnImpactBurst(_spawnPosition + Vector3.up * 0.9f, new Color(0.35f, 0.95f, 0.35f), Color.white, 8, 4.5f);
        }

        public void TakeFireHit(float damage, Vector3 knockbackImpulse, float slowDuration = 0f, float slowFactor = 1f, bool localAttack = false)
        {
            if (_isDead) return;
            float finalDamage = IsTarred ? damage * TarFireSynergyMultiplier : damage;
            if (IsTarred)
            {
                GameplayVfx.SpawnFireImpactBurst(transform.position + Vector3.up * 1.1f, flameCount: 3, sparkCount: 5);
            }
            TakeHit(finalDamage, knockbackImpulse, slowDuration, slowDuration > 0f ? slowFactor : 1f, localAttack);
        }

        public void TakeHit(float damage, Vector3 knockbackImpulse, float slowDuration = 0f, float slowMultiplier = 0.45f, bool localAttack = false)
        {
            if (_isDead) return;

            _health = Mathf.Max(0f, _health - damage);
            _hitFlashTimer = 0.16f;
            _punchScale = .13f;

            if (slowDuration > 0f)
            {
                _slowTimer = Mathf.Max(_slowTimer, slowDuration);
                _slowFactor = Mathf.Min(_slowFactor, slowMultiplier);
            }

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud && localAttack)
            {
                _hud.NotifyHitMarker(_health <= 0f);
                _hud.SpawnDamagePopup(transform.position + Vector3.up * 2.12f, damage, _health <= 0f, false);
            }

            // Switch to dynamic physics tumble on meaningful knockback or KO
            if (knockbackImpulse.y >= 4.7f || knockbackImpulse.sqrMagnitude >= 144f || _health <= 0f)
            {
                EnterRagdoll(knockbackImpulse);
            }

            if (_health <= 0f)
            {
                _isDead = true;
                _respawnTimer = respawnDelay;
                if (_hud != null) _hud.RegisterEnemyKO(false);
                GameplayVfx.SpawnImpactBurst(transform.position + Vector3.up * 0.9f, new Color(1.0f, 0.45f, 0.12f), new Color(1.0f, 0.90f, 0.25f), 14, 8.5f);
            }

            UpdateVisualTint();
        }

        private void EnterRagdoll(Vector3 impulse)
        {
            _isRagdolled = true;
            _ragdollTimer = 0f;
            _stillTimer = 0f;

            if (_rb != null)
            {
                _rb.isKinematic = false;
                _rb.useGravity = true;
                _rb.constraints = RigidbodyConstraints.None;
                _rb.linearDamping = 0.18f;
                _rb.angularDamping = 0.35f;
                _rb.AddForce(impulse, ForceMode.VelocityChange);
                _rb.AddTorque(Random.onUnitSphere * Mathf.Clamp(impulse.magnitude * 0.8f, 3f, 16f), ForceMode.VelocityChange);
            }
        }

        private void ConfigureRigidbodyForStanding()
        {
            if (_rb == null) return;
            _rb.isKinematic = true;
            _rb.useGravity = false;
            _rb.constraints = RigidbodyConstraints.FreezeRotation;
            _rb.linearDamping = 0.2f;
            _rb.angularDamping = 0.4f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);
                UpdateVisualTint();
            }

            if (_slowTimer > 0f)
            {
                _slowTimer = Mathf.Max(0f, _slowTimer - dt);
                if (_slowTimer <= 0f)
                {
                    _slowFactor = 1f;
                    UpdateVisualTint();
                }
            }

            if (_tarTimer > 0f)
            {
                _tarTimer = Mathf.Max(0f, _tarTimer - dt);
                if (_tarTimer <= 0f)
                {
                    UpdateVisualTint();
                }
            }

            // Squash & stretch punch recovery
            if (visualRoot != transform)
            {
                _punchScale = Mathf.Lerp(_punchScale, 0f, 1f - Mathf.Exp(-14f * dt));
                Vector3 punch = new Vector3(1f + _punchScale, 1f - _punchScale * 0.7f, 1f + _punchScale);
                visualRoot.localScale = Vector3.Scale(_visualBaseScale, punch);
            }

            // Handle Harbor Water Splash Detection!
            if (!_drowned && transform.position.y <= waterSurfaceY + 0.30f)
            {
                TriggerHarborWaterSplash();
                return;
            }

            // Handle Respawn Countdown
            if (_isDead || _drowned)
            {
                _respawnTimer -= dt;
                if (_respawnTimer <= 0f)
                {
                    ResetToSpawn();
                }
                return;
            }

            // Active Burn DOT ticks
            if (_burnTimer > 0f)
            {
                float step = Mathf.Min(dt, _burnTimer);
                _burnTimer = Mathf.Max(0f, _burnTimer - dt);
                _burnTickAccum += step;
                _burnVfxAccum += dt;

                if (_burnVfxAccum >= 0.42f)
                {
                    _burnVfxAccum = 0f;
                    GameplayVfx.SpawnImpactBurst(
                        transform.position + Vector3.up * 1.1f,
                        new Color(1.0f, 0.40f, 0.06f),
                        new Color(1.0f, 0.84f, 0.24f),
                        2,
                        2.5f);
                }

                if (_burnTickAccum >= 0.45f || _burnTimer <= 0f)
                {
                    float dmg = _burnDps * _burnTickAccum;
                    if (IsTarred) dmg *= TarFireSynergyMultiplier;
                    _burnTickAccum = 0f;
                    if (dmg > 0f)
                    {
                        _health = Mathf.Max(0f, _health - dmg);
                        if (_health <= 0f)
                        {
                            _isDead = true;
                            _burnTimer = 0f;
                            _respawnTimer = respawnDelay;
                            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                            if (_hud != null)
                            {
                                _hud.RegisterEnemyKO(false);
                            }
                            EnterRagdoll(Vector3.up * 3.0f);
                            GameplayVfx.SpawnImpactBurst(transform.position + Vector3.up * 0.9f, new Color(1.0f, 0.45f, 0.12f), new Color(1.0f, 0.90f, 0.25f), 14, 8.5f);
                            UpdateVisualTint();
                            return;
                        }
                    }
                }

                if (_burnTimer <= 0f)
                {
                    _burnDps = 0f;
                    _burnTickAccum = 0f;
                    UpdateVisualTint();
                }
            }

            // Handle Recovery from Ragdoll Knockback (if still alive on land)
            if (_isRagdolled)
            {
                _ragdollTimer += dt;
                float speed = _rb != null ? _rb.linearVelocity.magnitude : 0f;
                if (_ragdollTimer > 0.45f && speed < 0.7f)
                {
                    _stillTimer += dt;
                }
                else
                {
                    _stillTimer = 0f;
                }

                if (_stillTimer >= 0.75f || _ragdollTimer > 4.2f)
                {
                    RecoverToStanding();
                }
                return;
            }

            // Standing / Patrolling Behavior
            if (enablePatrol && patrolWaypoints != null && patrolWaypoints.Length >= 2)
            {
                UpdatePatrol(dt);
            }
            else if (visualRoot != transform)
            {
                // Subtle idle breathing bob
                _walkBobPhase += dt * 2.4f;
                visualRoot.localPosition = _visualBaseLocalPos + Vector3.up * (Mathf.Sin(_walkBobPhase) * 0.03f);
            }
        }

        private void UpdatePatrol(float dt)
        {
            if (_currentWaypointIndex < 0 || _currentWaypointIndex >= patrolWaypoints.Length)
            {
                _currentWaypointIndex = 0;
            }

            Vector3 targetPt = patrolWaypoints[_currentWaypointIndex];
            Vector3 pos = transform.position;
            Vector3 toTarget = new Vector3(targetPt.x - pos.x, 0f, targetPt.z - pos.z);
            float dist = toTarget.magnitude;

            if (dist < 0.65f)
            {
                if (assaultOneWayLoop && _currentWaypointIndex >= patrolWaypoints.Length - 1)
                {
                    // Reached Rift_Terraza_Nautic! Flash arcane rift pulse and restart march from lane spawn!
                    GameplayVfx.SpawnAoERing(pos, 2.2f, new Color(0.68f, 0.30f, 1.0f), new Color(0.25f, 0.92f, 1.0f), 0.35f);
                    transform.position = patrolWaypoints[0];
                    _currentWaypointIndex = patrolWaypoints.Length > 1 ? 1 : 0;
                    return;
                }

                _currentWaypointIndex = (_currentWaypointIndex + 1) % patrolWaypoints.Length;
                return;
            }

            Vector3 dir = toTarget / dist;
            float speed = patrolSpeed * (_slowTimer > 0f ? _slowFactor : 1f);
            Vector3 nextPos = pos + dir * (speed * dt);

            // Snap smoothly to pier / pontoon / terrace surface (ignoring water plane while peacefully marching)
            bool snappedGround = false;
            RaycastHit[] hits = Physics.RaycastAll(nextPos + Vector3.up * 2.5f, Vector3.down, 5.0f, ~0, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.point.y <= waterSurfaceY + 0.25f) continue;

                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    snappedGround = true;
                }
            }

            if (snappedGround)
            {
                nextPos.y = Mathf.Lerp(pos.y, bestY, 1f - Mathf.Exp(-14f * dt));
            }
            else
            {
                nextPos.y = Mathf.Lerp(pos.y, targetPt.y, 1f - Mathf.Exp(-6f * dt));
            }

            transform.position = nextPos;
            Quaternion look = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, 1f - Mathf.Exp(-8f * dt));

            if (visualRoot != transform)
            {
                _walkBobPhase += dt * (speed * 3.4f);
                visualRoot.localPosition = _visualBaseLocalPos + Vector3.up * (Mathf.Abs(Mathf.Sin(_walkBobPhase)) * 0.10f);
            }
        }

        private void RecoverToStanding()
        {
            _isRagdolled = false;
            Vector3 p = transform.position;
            if (Physics.Raycast(p + Vector3.up * 2.0f, Vector3.down, out RaycastHit hit, 5.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(transform))
                {
                    p.y = hit.point.y;
                }
            }
            ConfigureRigidbodyForStanding();
            transform.position = p;
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        }

        private void TriggerHarborWaterSplash()
        {
            _drowned = true;
            bool wasAlreadyDead = _isDead;
            _isDead = true;
            _health = 0f;
            _respawnTimer = respawnDelay;

            Vector3 splashPos = new Vector3(transform.position.x, waterSurfaceY + 0.05f, transform.position.z);
            GameplayVfx.SpawnWaterSplash(splashPos);

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.RegisterHarborSplash(!wasAlreadyDead);
            }

            if (_rb != null)
            {
                _rb.isKinematic = true;
            }
            if (_col != null) _col.enabled = false;
            SetRenderersVisible(false);
        }

        private void SetRenderersVisible(bool visible)
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null) _renderers[i].enabled = visible;
            }
        }

        private void UpdateVisualTint()
        {
            if (_renderers == null || _mpb == null) return;

            bool hasTint = _hitFlashTimer > 0f || _burnTimer > 0f || _tarTimer > 0f || _slowTimer > 0f;
            Color tint;
            if (_hitFlashTimer > 0f)
            {
                tint = new Color(1.0f, 0.32f, 0.24f, 1f);
            }
            else if (_burnTimer > 0f)
            {
                tint = new Color(1.0f, 0.56f, 0.22f, 1f);
            }
            else if (_tarTimer > 0f)
            {
                tint = new Color(0.20f, 0.18f, 0.24f, 1f);
            }
            else
            {
                tint = new Color(0.45f, 0.88f, 1.0f, 1f);
            }

            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                if (!hasTint)
                {
                    r.SetPropertyBlock(null);
                }
                else
                {
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor("_BaseColor", tint);
                    _mpb.SetColor("_Color", tint);
                    r.SetPropertyBlock(_mpb);
                }
            }
        }
    }
}
