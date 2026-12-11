using System;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Animated Quaternius Humanoid enemy agent marching along Port de Salou's Gasolinera / Barco DORIMAR route
    /// toward La Terrassa del Nautic (Rift_Terraza_Nautic).
    /// Supports barricade funneling & attacking, frost/tar/smoke slows, fiery Burn DOT, strict concrete-only
    /// grounding (never walks on water; falls with real gravity into the sea for instant Splash KOs!),
    /// physics knockback, hit flash, and death cleanup.
    /// </summary>
    [RequireComponent(typeof(CapsuleCollider))]
    [RequireComponent(typeof(Rigidbody))]
    public class EnemyAgent : MonoBehaviour, IDamageableEnemy
    {
        [Header("Enemy Stats")]
        public string displayName = "Orc Warrior";
        public float maxHealth = 155f;
        public float moveSpeed = 3.5f;
        public int goldReward = 55;
        public int riftDamage = 1;
        public float knockbackMultiplier = 1.0f;
        public int waterSplashBonusGold = 15;
        public float waterSurfaceY = 0.0f;

        [Header("Barricade Interaction")]
        public float barricadeAttackDamage = 28f;
        public float barricadeAttackCooldown = 1.15f;

        private const float MinSolidGroundY = 1.0f;
        private const float SeaFallGravity = 18.0f;
        private const float MaxSpawnJitterRadius = 0.8f;

        private Rigidbody _rb;
        private CapsuleCollider _col;
        private Animator _animator;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;

        private Vector3[] _routeWaypoints;
        private int _currentWaypointIndex;
        private SalouWaveManager _waveManager;
        private PlaytestHUD _hud;

        private float _health;
        private bool _isDead;
        private bool _isRagdolled;
        private bool _drowned;
        private float _ragdollTimer;
        private float _stillTimer;
        private float _hitFlashTimer;
        private float _staggerTimer;
        private readonly RaycastHit[] _probeHits = new RaycastHit[16];
        private readonly float[] _detourAngles = { -28f, 28f, -55f, 55f, -85f, 85f };
        private float _laneOffset;

        public float HealthBarHeight => _col != null
            ? _col.bounds.max.y - transform.position.y + 0.19f
            : 2.1f;
        private float _slowTimer;
        private float _slowFactor = 1f;
        private float _burnTimer;
        private float _burnDps;
        private float _burnTickAccum;
        private float _burnVfxAccum;
        private float _verticalFallVelocity;
        private float _barricadeAttackTimer;
        private float _deathCleanupTimer;
        private bool _reportedCompletion;

        // Instance Animator parameter hashes (zero static mutable fields!)
        private int _speedHash;
        private int _triggerHitHash;
        private int _triggerDeathHash;
        private bool _hasSpeedParam;
        private bool _hasHitTrigger;
        private bool _hasDeathTrigger;

        public Transform EnemyTransform => transform;
        public string DisplayName => displayName;
        public float Health => _health;
        public float MaxHealth => maxHealth;
        public float HealthNormalized => maxHealth > 0.001f ? Mathf.Clamp01(_health / maxHealth) : 0f;
        public bool IsDead => _isDead;
        public bool IsSlowed => _slowTimer > 0f;
        public bool IsBurning => _burnTimer > 0f;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _col = GetComponent<CapsuleCollider>();
            _animator = GetComponentInChildren<Animator>();
            _renderers = GetComponentsInChildren<Renderer>();
            _mpb = new MaterialPropertyBlock();

            CacheAnimatorParams();
            ConfigureRigidbodyKinematic();
            _health = maxHealth;
        }

        private void Start()
        {
            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_waveManager == null) _waveManager = FindAnyObjectByType<SalouWaveManager>();
        }

        public void InitializeRoute(Vector3[] waypoints, SalouWaveManager waveManager, float laneOffset = 0f)
        {
            _routeWaypoints = waypoints;
            _laneOffset = Mathf.Clamp(laneOffset, -0.8f, 0.8f);
            _waveManager = waveManager;
            _currentWaypointIndex = (waypoints != null && waypoints.Length > 1) ? 1 : 0;

            if (waypoints != null && waypoints.Length > 0)
            {
                // Clamp spawn jitter to <= 0.8m so enemies never spawn past the narrow Espigon edge!
                Vector3 wp0 = waypoints[0];
                Vector3 flatOffset = new Vector3(transform.position.x - wp0.x, 0f, transform.position.z - wp0.z);
                if (flatOffset.magnitude > MaxSpawnJitterRadius)
                {
                    flatOffset = flatOffset.normalized * MaxSpawnJitterRadius;
                }

                Vector3 clampedSpawn = new Vector3(wp0.x + flatOffset.x, wp0.y, wp0.z + flatOffset.z);
                if (TrySampleSolidGround(clampedSpawn, out float spawnGroundY))
                {
                    clampedSpawn.y = spawnGroundY;
                }
                else if (TrySampleSolidGround(wp0, out float wp0GroundY))
                {
                    clampedSpawn = new Vector3(wp0.x, wp0GroundY, wp0.z);
                }
                else
                {
                    clampedSpawn = wp0;
                }

                transform.position = clampedSpawn;
            }

            if (waypoints != null && waypoints.Length >= 2)
            {
                Vector3 dir = waypoints[1] - waypoints[0];
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                }
            }
        }

        private void CacheAnimatorParams()
        {
            _speedHash = Animator.StringToHash("Speed");
            _triggerHitHash = Animator.StringToHash("TriggerHit");
            _triggerDeathHash = Animator.StringToHash("TriggerDeath");

            _hasSpeedParam = false;
            _hasHitTrigger = false;
            _hasDeathTrigger = false;

            if (_animator == null || _animator.runtimeAnimatorController == null) return;
            _animator.applyRootMotion = false;

            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                var p = parameters[i];
                if (p.nameHash == _speedHash && p.type == AnimatorControllerParameterType.Float) _hasSpeedParam = true;
                else if (p.nameHash == _triggerHitHash && p.type == AnimatorControllerParameterType.Trigger) _hasHitTrigger = true;
                else if (p.nameHash == _triggerDeathHash && p.type == AnimatorControllerParameterType.Trigger) _hasDeathTrigger = true;
            }
        }

        public void ApplyContinuousSlow(float slowMultiplier, float duration)
        {
            if (_isDead) return;
            _slowTimer = Mathf.Max(_slowTimer, duration);
            _slowFactor = Mathf.Min(_slowFactor, Mathf.Clamp(slowMultiplier, 0.2f, 1f));
            UpdateVisualTint();
        }

        public void ApplyBurn(float damagePerSecond, float duration)
        {
            if (_isDead || damagePerSecond <= 0f || duration <= 0f) return;
            _burnTimer = Mathf.Max(_burnTimer, duration);
            _burnDps = Mathf.Max(_burnDps, damagePerSecond);
            UpdateVisualTint();
        }

        public void TakeHit(float damage, Vector3 knockbackImpulse, float slowDuration = 0f, float slowMultiplier = 0.45f)
        {
            if (_isDead) return;

            _health = Mathf.Max(0f, _health - damage);
            _hitFlashTimer = 0.15f;

            if (slowDuration > 0f)
            {
                ApplyContinuousSlow(slowMultiplier, slowDuration);
            }

            if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
            if (_hud != null)
            {
                _hud.NotifyHitMarker(_health <= 0f);
                _hud.SpawnDamagePopup(transform.position + Vector3.up * HealthBarHeight, damage, _health <= 0f, false, this);
            }

            // Crisp hit-impact spark burst & brief stagger flinch so every hit feels super reactive!
            GameplayVfx.SpawnImpactBurst(
                transform.position + Vector3.up * 1.15f,
                new Color(1.0f, 0.85f, 0.25f),
                new Color(1.0f, 0.36f, 0.12f),
                7,
                5.4f);
            // A short flinch must not inherit the entire duration of tar or frost.
            _staggerTimer = 0.20f;

            Vector3 scaledImpulse = knockbackImpulse * knockbackMultiplier;
            bool shouldLaunch = scaledImpulse.magnitude >= 3.2f || scaledImpulse.y >= 3.0f;

            if (_health <= 0f)
            {
                Die(scaledImpulse);
                return;
            }

            if (shouldLaunch)
            {
                EnterRagdoll(scaledImpulse);
            }
            else if (scaledImpulse.sqrMagnitude > 0.25f)
            {
                // Mild stagger nudge even on heavy Orc Brutes
                Vector3 flatNudge = new Vector3(scaledImpulse.x, 0f, scaledImpulse.z) * 0.08f;
                transform.position += flatNudge;
                if (_animator != null && _hasHitTrigger) _animator.SetTrigger(_triggerHitHash);
            }
            else if (_animator != null && _hasHitTrigger)
            {
                _animator.SetTrigger(_triggerHitHash);
            }

            UpdateVisualTint();
        }

        private void Die(Vector3 finalImpulse)
        {
            if (_isDead) return;
            _isDead = true;
            _burnTimer = 0f;
            _deathCleanupTimer = 1.9f;

            if (_animator != null && _hasDeathTrigger)
            {
                _animator.SetTrigger(_triggerDeathHash);
            }

            if (finalImpulse.magnitude >= 4.0f)
            {
                EnterRagdoll(finalImpulse);
            }
            else if (_col != null)
            {
                _col.enabled = false;
            }

            GameplayVfx.SpawnImpactBurst(transform.position + Vector3.up * 1.0f, new Color(1.0f, 0.45f, 0.14f), new Color(1.0f, 0.88f, 0.25f), 12, 7.5f);

            if (!_reportedCompletion)
            {
                _reportedCompletion = true;
                if (_waveManager != null) _waveManager.OnEnemyKilled(this, false, goldReward);
                else if (_hud != null) _hud.RegisterEnemyKO(false);
            }
            UpdateVisualTint();
        }

        private void EnterRagdoll(Vector3 impulse)
        {
            _isRagdolled = true;
            _ragdollTimer = 0f;
            _stillTimer = 0f;
            _verticalFallVelocity = 0f;

            if (_rb != null)
            {
                _rb.isKinematic = false;
                _rb.useGravity = true;
                _rb.constraints = RigidbodyConstraints.None;
                _rb.linearDamping = 0.16f;
                _rb.angularDamping = 0.35f;
                _rb.AddForce(impulse, ForceMode.VelocityChange);
                _rb.AddTorque(UnityEngine.Random.onUnitSphere * Mathf.Clamp(impulse.magnitude * 0.7f, 2.5f, 14f), ForceMode.VelocityChange);
            }
        }

        private void ConfigureRigidbodyKinematic()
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

            _staggerTimer = Mathf.Max(0f, _staggerTimer - dt);
            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);
                if (_hitFlashTimer <= 0f) UpdateVisualTint();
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

            if (_barricadeAttackTimer > 0f)
            {
                _barricadeAttackTimer = Mathf.Max(0f, _barricadeAttackTimer - dt);
            }

            // Mediterranean Sea SPLASH KO Check!
            if (!_drowned && transform.position.y <= waterSurfaceY + 0.35f)
            {
                TriggerHarborSplashKO();
                return;
            }

            if (_isDead)
            {
                _deathCleanupTimer -= dt;
                if (_deathCleanupTimer <= 0f)
                {
                    Destroy(gameObject);
                }
                return;
            }

            // Active Burn DOT ticks (with rising ember motes + full gold credit on lethal burn!)
            if (_burnTimer > 0f)
            {
                UpdateBurnDamageOverTime(dt);
                if (_isDead) return;
            }

            if (_isRagdolled)
            {
                _ragdollTimer += dt;
                float speed = _rb != null ? _rb.linearVelocity.magnitude : 0f;
                if (_ragdollTimer > 0.45f && speed < 0.75f)
                {
                    _stillTimer += dt;
                }
                else
                {
                    _stillTimer = 0f;
                }

                if (_stillTimer >= 0.70f || _ragdollTimer > 3.8f)
                {
                    RecoverToStanding();
                }
                SetAnimSpeed(0f, dt);
                return;
            }

            UpdateMarchAlongLane(dt);
        }

        private void UpdateBurnDamageOverTime(float dt)
        {
            float step = Mathf.Min(dt, _burnTimer);
            _burnTimer = Mathf.Max(0f, _burnTimer - dt);
            _burnTickAccum += step;
            _burnVfxAccum += dt;

            if (_burnVfxAccum >= 0.42f)
            {
                _burnVfxAccum = 0f;
                GameplayVfx.SpawnImpactBurst(
                    transform.position + Vector3.up * 1.15f,
                    new Color(1.0f, 0.40f, 0.06f),
                    new Color(1.0f, 0.84f, 0.24f),
                    2,
                    2.6f);
            }

            if (_burnTickAccum >= 0.45f || _burnTimer <= 0f)
            {
                float dmg = _burnDps * _burnTickAccum;
                _burnTickAccum = 0f;

                if (dmg > 0f)
                {
                    _health = Mathf.Max(0f, _health - dmg);
                    if (_hud != null)
                        _hud.SpawnDamagePopup(transform.position + Vector3.up * HealthBarHeight, dmg, _health <= 0f, true, this);
                    if (_health <= 0f)
                    {
                        if (_hud == null) _hud = FindAnyObjectByType<PlaytestHUD>();
                        if (_hud != null) _hud.NotifyHitMarker(true);
                        Die(Vector3.up * 2.2f);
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

        // Keep separate tracks along the quay, converging only at the rift.
        private Vector3 LaneTarget(int index)
        {
            Vector3 point = _routeWaypoints[index];
            if (index == 0 || index == _routeWaypoints.Length - 1) return point;
            Vector3 tangent = _routeWaypoints[index + 1] - _routeWaypoints[index - 1];
            return point + Vector3.Cross(Vector3.up, tangent).normalized * _laneOffset;
        }

        private void UpdateMarchAlongLane(float dt)
        {
            Vector3 pos = transform.position;

            // 1. Strict solid-concrete check directly underneath!
            // If an orc is ever overhanging the Mediterranean Sea with NO concrete beneath (Y < 1.0m),
            // real downward gravity pulls it straight into the water for an instant SPLASH KO!
            bool hasGroundHere = TrySampleSolidGround(pos, out float curGroundY);
            if (!hasGroundHere)
            {
                _verticalFallVelocity -= SeaFallGravity * dt;
                pos.y += _verticalFallVelocity * dt;
                transform.position = pos;
                SetAnimSpeed(0f, dt);
                return;
            }

            _verticalFallVelocity = 0f;

            if (_routeWaypoints == null || _routeWaypoints.Length == 0)
            {
                pos.y = Mathf.Lerp(pos.y, curGroundY, 1f - Mathf.Exp(-14f * dt));
                transform.position = pos;
                SetAnimSpeed(0f, dt);
                return;
            }

            if (_currentWaypointIndex >= _routeWaypoints.Length)
            {
                ReachRift();
                return;
            }

            Vector3 targetPt = LaneTarget(_currentWaypointIndex);
            Vector3 toTarget = new Vector3(targetPt.x - pos.x, 0f, targetPt.z - pos.z);
            float dist = toTarget.magnitude;

            if (dist < 1.15f)
            {
                _currentWaypointIndex++;
                if (_currentWaypointIndex >= _routeWaypoints.Length)
                {
                    ReachRift();
                    return;
                }
                targetPt = LaneTarget(_currentWaypointIndex);
                toTarget = new Vector3(targetPt.x - pos.x, 0f, targetPt.z - pos.z);
                dist = toTarget.magnitude;
            }

            Vector3 desiredDir = dist > 0.001f ? toTarget / dist : transform.forward;

            // 2. Check for Barricades ahead: steer smoothly ONLY onto concrete, or attack if walled off!
            Vector3 moveDir = ResolveBarricadeSteering(pos, desiredDir, out BarricadeTrap blockingBarricade);
            if (blockingBarricade != null)
            {
                Vector3 toBarricade = blockingBarricade.transform.position - pos;
                toBarricade.y = 0f;
                if (toBarricade.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toBarricade.normalized, Vector3.up), 1f - Mathf.Exp(-10f * dt));
                }

                if (_barricadeAttackTimer <= 0f)
                {
                    _barricadeAttackTimer = barricadeAttackCooldown;
                    blockingBarricade.TakeDamage(barricadeAttackDamage);
                    if (_animator != null && _hasHitTrigger) _animator.SetTrigger(_triggerHitHash);
                }

                pos.y = Mathf.Lerp(pos.y, curGroundY, 1f - Mathf.Exp(-14f * dt));
                transform.position = pos;
                SetAnimSpeed(0f, dt);
                return;
            }

            float speedFactor = _slowTimer > 0f ? _slowFactor : 1f;
            if (_staggerTimer > 0f) speedFactor = Mathf.Min(speedFactor, 0.32f);
            float actualSpeed = moveSpeed * speedFactor;
            float stepDist = actualSpeed * dt;
            Vector3 nextPos = pos + moveDir * stepDist;

            // 3. Verify solid concrete at the next step (and slightly ahead) so curved Espigon corners NEVER walk into water!
            Vector3 probeAheadPos = pos + moveDir * Mathf.Max(stepDist, 0.75f);
            bool hasConcreteNext = TrySampleSolidGround(nextPos, out float nextGroundY) && TrySampleSolidGround(probeAheadPos, out _);

            if (!hasConcreteNext)
            {
                // Probe fan angles along the pier to stay cleanly on solid concrete!
                bool foundSafeAngle = false;
                for (int i = 0; i < _detourAngles.Length; i++)
                {
                    Vector3 altDir = Quaternion.Euler(0f, _detourAngles[i], 0f) * moveDir;
                    Vector3 altNext = pos + altDir * stepDist;
                    Vector3 altProbe = pos + altDir * 0.95f;
                    if (TrySampleSolidGround(altNext, out float altGroundY) && TrySampleSolidGround(altProbe, out _))
                    {
                        moveDir = altDir;
                        nextPos = altNext;
                        nextGroundY = altGroundY;
                        foundSafeAngle = true;
                        break;
                    }
                }

                if (!foundSafeAngle)
                {
                    // Stay safely on current concrete rather than walking over open water!
                    nextPos = pos;
                    nextGroundY = curGroundY;
                }
            }

            nextPos.y = Mathf.Lerp(pos.y, nextGroundY, 1f - Mathf.Exp(-14f * dt));
            transform.position = nextPos;

            if (moveDir.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, 1f - Mathf.Exp(-10f * dt));
            }

            float animSpeedParam = (nextPos - pos).sqrMagnitude > 0.0000001f ? actualSpeed / 3.2f : 0f;
            SetAnimSpeed(animSpeedParam, dt);
        }

        private Vector3 ResolveBarricadeSteering(Vector3 pos, Vector3 desiredDir, out BarricadeTrap blockedBy)
        {
            blockedBy = null;
            Vector3 origin = pos + Vector3.up * 0.85f;
            BarricadeTrap ahead = CheckBarricadeInDirection(origin, desiredDir, 1.55f);
            if (ahead == null) return desiredDir;

            // Probe BOTH left and right detour paths with strict solid-concrete raycasts (>= 1.0m)
            // so enemies NEVER voluntarily steer off the pier into the sea!
            Vector3 leftDir = Quaternion.Euler(0f, -58f, 0f) * desiredDir;
            Vector3 rightDir = Quaternion.Euler(0f, 58f, 0f) * desiredDir;

            bool leftClear = CheckBarricadeInDirection(origin, leftDir, 2.2f) == null
                             && HasWalkablePierAhead(pos + leftDir * 1.25f)
                             && HasWalkablePierAhead(pos + leftDir * 2.25f);
            bool rightClear = CheckBarricadeInDirection(origin, rightDir, 2.2f) == null
                              && HasWalkablePierAhead(pos + rightDir * 1.25f)
                              && HasWalkablePierAhead(pos + rightDir * 2.25f);

            if (leftClear && !rightClear) return leftDir;
            if (rightClear && !leftClear) return rightDir;
            if (leftClear && rightClear)
            {
                Vector3 toBarricade = ahead.transform.position - pos;
                float crossY = Vector3.Cross(desiredDir, toBarricade).y;
                return crossY >= 0f ? leftDir : rightDir;
            }

            // Both sides blocked or drop into sea -> attack the barricade!
            blockedBy = ahead;
            return Vector3.zero;
        }

        private BarricadeTrap CheckBarricadeInDirection(Vector3 origin, Vector3 dir, float dist)
        {
            var hits = _probeHits;
            int count = Physics.SphereCastNonAlloc(origin, 0.35f, dir, hits, dist, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.SphereCastAll(origin, 0.35f, dir, dist, ~0, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            BarricadeTrap nearest = null;
            float best = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                var trap = h.collider.GetComponentInParent<BarricadeTrap>();
                if (trap != null && !trap.IsDestroyed && h.distance < best)
                {
                    nearest = trap;
                    best = h.distance;
                }
            }
            return nearest;
        }

        private bool HasWalkablePierAhead(Vector3 testPos)
        {
            return TrySampleSolidGround(testPos, out _);
        }

        private bool TrySampleSolidGround(Vector3 xzPos, out float groundY)
        {
            groundY = 0f;
            float rayStartY = Mathf.Max(transform.position.y, 1.5f) + 2.5f;
            var origin = new Vector3(xzPos.x, rayStartY, xzPos.z);
            var hits = _probeHits;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 7f, ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(origin, Vector3.down, 7f, ~0, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            float bestY = float.MinValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                if (h.normal.y < 0.55f || h.collider is CharacterController) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<IDamageableEnemy>() != null) continue;
                if (h.collider.GetComponentInParent<BarricadeTrap>() != null) continue;

                string colName = h.collider.gameObject.name;
                if (colName.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0
                    || colName.IndexOf("Sea", StringComparison.OrdinalIgnoreCase) >= 0
                    || colName.IndexOf("Ocean", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                // Require real pier / quay / terrace height (>= 1.0m above sea level!)
                if (h.point.y < MinSolidGroundY) continue;

                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    found = true;
                }
            }

            if (found)
            {
                groundY = bestY;
            }
            return found;
        }

        private void RecoverToStanding()
        {
            _isRagdolled = false;
            Vector3 p = transform.position;
            if (TrySampleSolidGround(p, out float groundY))
            {
                p.y = groundY;
                ConfigureRigidbodyKinematic();
                transform.position = p;
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                _verticalFallVelocity = 0f;
            }
            else
            {
                // Still over the sea or mid-drop -> keep falling into the water!
                ConfigureRigidbodyKinematic();
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                _verticalFallVelocity = -3.5f;
            }
        }

        private void TriggerHarborSplashKO()
        {
            _drowned = true;
            bool wasAlreadyDead = _isDead;
            _isDead = true;
            _burnTimer = 0f;
            _health = 0f;

            Vector3 splashPos = new Vector3(transform.position.x, waterSurfaceY + 0.05f, transform.position.z);
            GameplayVfx.SpawnWaterSplash(splashPos);

            if (!_reportedCompletion)
            {
                _reportedCompletion = true;
                int totalGold = goldReward + waterSplashBonusGold;
                if (_waveManager != null) _waveManager.OnEnemyKilled(this, true, totalGold);
                else if (_hud != null) _hud.RegisterHarborSplash(!wasAlreadyDead);
            }
            else if (_waveManager != null)
            {
                // Already killed mid-air then splashed into the sea -> award splash bonus!
                _waveManager.AwardSplashBonus(waterSplashBonusGold);
            }

            Destroy(gameObject);
        }

        private void ReachRift()
        {
            if (_isDead || _reportedCompletion) return;
            _isDead = true;
            _burnTimer = 0f;
            _reportedCompletion = true;

            GameplayVfx.SpawnAoERing(transform.position, 2.8f, new Color(0.95f, 0.20f, 0.35f), new Color(0.65f, 0.22f, 1.0f), 0.45f);
            if (_waveManager != null)
            {
                _waveManager.OnEnemyReachedRift(this, riftDamage);
            }
            Destroy(gameObject);
        }

        private void SetAnimSpeed(float speedVal, float dt)
        {
            if (_animator != null && _hasSpeedParam)
            {
                _animator.SetFloat(_speedHash, speedVal, 0.10f, dt);
            }
        }

        private void UpdateVisualTint()
        {
            if (_renderers == null || _mpb == null) return;

            bool hasTint = _hitFlashTimer > 0f || _burnTimer > 0f || _slowTimer > 0f;
            Color tint;
            if (_hitFlashTimer > 0f)
            {
                tint = new Color(1.0f, 0.35f, 0.28f, 1f);
            }
            else if (_burnTimer > 0f)
            {
                tint = new Color(1.0f, 0.56f, 0.22f, 1f);
            }
            else
            {
                tint = new Color(0.50f, 0.85f, 1.0f, 1f);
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
