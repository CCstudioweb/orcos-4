using System.Collections.Generic;
using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Mihail Yavorov's iconic Signature Weapon: EL CIGARRILLO GIGANTE ("WINSTON SELECTION").
    /// - Continuous live rising smoke curls & tiny glowing ember sparks from the lit TipSocket!
    /// - LMB ("Estocada Fuego"): Snappy forward fire thrust/lunge ("Estocada de Piti") jabbing the glowing ember tip
    ///   straight forward (3.8m range, 52 fire dmg, focused forward fire jet VFX, Burn DOT 12 dmg/s for 4.0s).
    /// - RMB ("Soplar Humo"): Hold-to-channel Orcs Must Die! Mana Smoke/Fire Flamethrower ("Soplido Lanzallamas")!
    ///   Consumes Mana (~26/s) while held to blast a continuous 8.5m cone of billowing smoke & glowing fire embers
    ///   ticking every 0.14s (11 dmg/tick ≈ 78 DPS, light pushback, 45% smoke choke slow, Burn DOT 14 dmg/s for 3.5s).
    /// </summary>
    public class GiantCigaretteWeapon : WeaponBase
    {
        [Header("Primary: Estocada Fuego (Forward Fire Thrust)")]
        public float thrustRange = 3.8f;
        public float thrustHalfAngleDegrees = 32f;
        public float thrustDamage = 52f;
        public float thrustKnockback = 9.5f;
        public float thrustUpwardLift = 3.2f;
        public float thrustBurnDps = 12.0f;
        public float thrustBurnDuration = 4.0f;

        [Header("Secondary: Soplar Humo (Hold-to-Channel Mana Flamethrower)")]
        public float flameConeRange = 8.5f;
        public float flameConeHalfAngleDegrees = 26f;
        public float flameTickInterval = 0.14f;
        public float flameDamagePerTick = 11f;
        public float flamePushback = 3.8f;
        public float flameSlowMultiplier = 0.55f; // 45% smoke choke slow!
        public float flameSlowDuration = 2.2f;
        public float flameBurnDps = 14.0f;
        public float flameBurnDuration = 3.5f;
        public float manaCostPerSecond = 26.0f;
        public float minManaToStartChannel = 6.0f;

        [Header("Lit Ember Tip VFX")]
        public Transform tipSocket;
        public float smokeEmitInterval = 0.18f;
        public float channelVfxInterval = 0.055f;

        private float _smokeEmitTimer;
        private int _smokeTickCount;
        private float _channelDamageTimer;
        private float _channelVfxTimer;
        private bool _isActivelyBlowing;
        private Shader _cachedVfxShader;

        public override bool SupportsSecondaryChannel => true;
        public override bool IsSecondaryChanneling => _isActivelyBlowing;

        private void Awake()
        {
            weaponDisplayName = "Cigarrillo Gigante";
            category = WeaponCategory.Melee;
            primaryAbilityName = "Estocada Fuego";
            secondaryAbilityName = "Soplar Humo (Maná)";
            primaryCooldown = 0.44f;
            secondaryCooldown = 0.25f;

            if (tipSocket == null)
            {
                tipSocket = FindChildByName(transform, "TipSocket");
            }
        }

        private Vector3 GetLitTipPosition()
        {
            if (tipSocket != null) return tipSocket.position;
            return transform.position + transform.up * 1.38f;
        }

        protected override void Update()
        {
            base.Update();

            float dt = Time.deltaTime;
            // Ambient rising smoke & ember sparks from the lit tip when not blasting the flamethrower
            if (!_isActivelyBlowing)
            {
                _smokeEmitTimer -= dt;
                if (_smokeEmitTimer <= 0f)
                {
                    _smokeEmitTimer = Mathf.Max(0.10f, smokeEmitInterval);
                    SpawnLitTipAmbientPuff();
                }
            }
        }

        // =====================================================================
        //  LMB PRIMARY: ESTOCADA DE PITI (SNAPPY FORWARD FIRE THRUST)
        // =====================================================================

        protected override void OnPrimaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;

            StopSecondaryChannel();

            Vector3 origin = owner.position + Vector3.up * 1.15f;
            Vector3 thrustDir = aimPoint - origin;
            thrustDir.y = 0f;
            if (thrustDir.sqrMagnitude < 0.001f) thrustDir = owner.forward;
            thrustDir.Normalize();

            // Crisp two-phase thrust ("estocada"): quick pullback along -Y, then explosive lunge forward along +Y (tip axis!)
            PlayProceduralThrust(
                new Vector3(0f, -0.22f, -0.04f),
                new Vector3(0f, 0.54f, 0.08f),
                new Vector3(12f, 0f, -8f),
                0.30f);

            // Focused forward fire-thrust jet & scorch spark burst right from the lit tip!
            Vector3 tipPos = GetLitTipPosition();
            SpawnFireThrustJetVfx(tipPos, thrustDir);

            int hits = ApplyFireThrustHit(owner, origin, thrustDir);
            if (orbitCam != null)
            {
                orbitCam.AddShake(hits > 0 ? 0.28f : 0.09f);
            }
        }

        // Fallback single burst if ever triggered via non-channel TrySecondaryAttack
        protected override void OnSecondaryAttack(Transform owner, Vector3 aimPoint, ThirdPersonOrbitCamera orbitCam)
        {
            if (owner == null) return;
            Vector3 origin = owner.position + Vector3.up * 1.12f;
            Vector3 forward = aimPoint - origin;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = owner.forward;
            forward.Normalize();

            SpawnFlamethrowerStreamVfx(GetLitTipPosition(), forward);
            ApplyFlamethrowerConeTick(owner, origin, forward);
        }

        // =====================================================================
        //  RMB SECONDARY: SOPLIDO LANZALLAMAS (HOLD-TO-CHANNEL MANA FLAMETHROWER)
        // =====================================================================

        public override bool TrySecondaryChannel(
            Transform owner,
            Vector3 aimPoint,
            ThirdPersonOrbitCamera orbitCam,
            float dt,
            HeroCombatAndLoadout combat)
        {
            if (owner == null || combat == null)
            {
                StopSecondaryChannel();
                return false;
            }

            // Require a small minimum mana threshold to ignite, then drain smoothly while held!
            float requiredThisFrame = manaCostPerSecond * dt;
            if (!_isActivelyBlowing && !combat.HasMana(minManaToStartChannel))
            {
                return false;
            }

            if (!combat.TryConsumeMana(requiredThisFrame))
            {
                StopSecondaryChannel();
                return false;
            }

            if (!_isActivelyBlowing)
            {
                _isActivelyBlowing = true;
                _channelDamageTimer = 0f; // Instant first flame tick on press!
                _channelVfxTimer = 0f;
            }

            // Tilt and hold the Giant Cigarette forward so Mihail blows a scorching stream straight ahead!
            SetChannelPose(true, new Vector3(0f, 0.16f, 0.06f), new Vector3(16f, 0f, -10f));

            Vector3 origin = owner.position + Vector3.up * 1.12f;
            Vector3 blowDir = aimPoint - origin;
            blowDir.y = 0f;
            if (blowDir.sqrMagnitude < 0.001f) blowDir = owner.forward;
            blowDir.Normalize();

            Vector3 tipPos = GetLitTipPosition();

            // Continuous streaming fire + thick billowing smoke puffs every 0.055s!
            _channelVfxTimer -= dt;
            if (_channelVfxTimer <= 0f)
            {
                _channelVfxTimer = channelVfxInterval;
                SpawnFlamethrowerStreamVfx(tipPos, blowDir);
            }

            // Rapid flamethrower damage & burn/choke ticks every 0.14s!
            _channelDamageTimer -= dt;
            if (_channelDamageTimer <= 0f)
            {
                _channelDamageTimer = Mathf.Max(0.06f, flameTickInterval);
                int hits = ApplyFlamethrowerConeTick(owner, origin, blowDir);
                if (orbitCam != null)
                {
                    orbitCam.AddShake(hits > 0 ? 0.09f : 0.03f);
                }
            }

            return true;
        }

        public override void StopSecondaryChannel()
        {
            _isActivelyBlowing = false;
            SetChannelPose(false, Vector3.zero, Vector3.zero);
            base.StopSecondaryChannel();
        }

        private int ApplyFireThrustHit(Transform owner, Vector3 origin, Vector3 forward)
        {
            Vector3 probeCenter = origin + forward * (thrustRange * 0.50f);
            Collider[] cols = Physics.OverlapSphere(probeCenter, thrustRange * 0.62f, ~0, QueryTriggerInteraction.Ignore);
            var hitEnemies = new HashSet<IDamageableEnemy>();
            float minDot = Mathf.Cos(thrustHalfAngleDegrees * Mathf.Deg2Rad);

            for (int i = 0; i < cols.Length; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || !hitEnemies.Add(enemy)) continue;

                Vector3 toEnemy = enemy.EnemyTransform.position - owner.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;
                if (dist > thrustRange + 0.45f) continue;

                if (dist > 0.75f)
                {
                    Vector3 dirToEnemy = toEnemy / dist;
                    if (Vector3.Dot(forward, dirToEnemy) < minDot) continue;
                }

                Vector3 pushDir = dist > 0.1f
                    ? Vector3.Slerp(forward, toEnemy / dist, 0.25f).normalized
                    : forward;
                Vector3 impulse = pushDir * thrustKnockback + Vector3.up * thrustUpwardLift;

                enemy.TakeHit(thrustDamage, impulse);
                enemy.ApplyBurn(thrustBurnDps, thrustBurnDuration);

                Vector3 hitPoint = enemy.EnemyTransform.position + Vector3.up * 1.05f;
                GameplayVfx.SpawnImpactBurst(hitPoint, new Color(1.0f, 0.34f, 0.05f), new Color(1.0f, 0.90f, 0.28f), 12, 8.2f);
            }

            return hitEnemies.Count;
        }

        private int ApplyFlamethrowerConeTick(Transform owner, Vector3 origin, Vector3 forward)
        {
            Vector3 probeCenter = origin + forward * (flameConeRange * 0.52f);
            Collider[] cols = Physics.OverlapSphere(probeCenter, flameConeRange * 0.58f, ~0, QueryTriggerInteraction.Ignore);
            var hitEnemies = new HashSet<IDamageableEnemy>();
            float minDot = Mathf.Cos(flameConeHalfAngleDegrees * Mathf.Deg2Rad);

            for (int i = 0; i < cols.Length; i++)
            {
                var enemy = cols[i].GetComponentInParent<IDamageableEnemy>();
                if (enemy == null || enemy.IsDead || !hitEnemies.Add(enemy)) continue;

                Vector3 toEnemy = enemy.EnemyTransform.position - owner.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;
                if (dist > flameConeRange + 0.5f) continue;

                if (dist > 0.95f)
                {
                    Vector3 dirToEnemy = toEnemy / dist;
                    if (Vector3.Dot(forward, dirToEnemy) < minDot) continue;
                }

                // Gentle pushback keeps enemies bathed in the scorching smoke stream while still nudging pier-edge foes!
                Vector3 pushDir = dist > 0.2f
                    ? Vector3.Slerp(forward, toEnemy / dist, 0.25f).normalized
                    : forward;
                Vector3 impulse = pushDir * flamePushback + Vector3.up * 0.6f;

                enemy.TakeHit(flameDamagePerTick, impulse, flameSlowDuration, flameSlowMultiplier);
                enemy.ApplyBurn(flameBurnDps, flameBurnDuration);

                if (Random.value < 0.55f)
                {
                    GameplayVfx.SpawnImpactBurst(
                        enemy.EnemyTransform.position + Vector3.up * 1.05f,
                        new Color(1.0f, 0.44f, 0.08f),
                        new Color(0.75f, 0.72f, 0.68f),
                        4,
                        4.8f);
                }
            }

            return hitEnemies.Count;
        }

        // =====================================================================
        //  STYLIZED URP VFX (FIRE THRUST JET + STREAMING FLAMETHROWER + LIT TIP)
        // =====================================================================

        private void SpawnFireThrustJetVfx(Vector3 tipPos, Vector3 forward)
        {
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

            // 1. Sharp piercing lance of fire bursts shooting forward along the estocada!
            for (int i = 0; i < 8; i++)
            {
                float frac = i / 7f;
                Vector3 pos = tipPos + forward * (frac * 1.15f) + right * Random.Range(-0.12f, 0.12f) + Vector3.up * Random.Range(-0.08f, 0.12f);
                Color flameCol = Color.Lerp(new Color(1.0f, 0.92f, 0.35f, 1f), new Color(1.0f, 0.30f, 0.04f, 1f), frac);

                float sz = Mathf.Lerp(0.16f, 0.34f, frac);
                SpawnVfxPrimitive(
                    i % 2 == 0 ? PrimitiveType.Sphere : PrimitiveType.Cube,
                    "Vfx_FireThrustCore",
                    pos,
                    forward * Random.Range(9.5f, 15.5f) + right * Random.Range(-0.9f, 0.9f) + Vector3.up * Random.Range(-0.3f, 0.8f),
                    Random.insideUnitSphere * 420f,
                    0.05f,
                    Random.Range(0.18f, 0.30f),
                    new Vector3(sz, sz, sz * 1.9f),
                    Vector3.zero,
                    flameCol,
                    3.6f);
            }

            // 2. Scorch ember flash sparks + tiny ash ring at the tip
            GameplayVfx.SpawnImpactBurst(tipPos + forward * 0.55f, new Color(1.0f, 0.44f, 0.06f), new Color(1.0f, 0.90f, 0.30f), 10, 8.8f);
        }

        private void SpawnFlamethrowerStreamVfx(Vector3 tipPos, Vector3 forward)
        {
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

            // 1. Blazing fire core jetting straight out of the glowing Winston Selection tip!
            for (int i = 0; i < 2; i++)
            {
                Vector3 spread = right * Random.Range(-0.22f, 0.22f) + Vector3.up * Random.Range(-0.15f, 0.22f);
                Vector3 dir = (forward + spread).normalized;
                Color fireCol = (i == 0)
                    ? new Color(1.0f, 0.82f, 0.22f, 1f)
                    : new Color(1.0f, 0.36f, 0.05f, 1f);

                SpawnVfxPrimitive(
                    PrimitiveType.Sphere,
                    "Vfx_CigFlameJet",
                    tipPos + forward * 0.12f + Random.insideUnitSphere * 0.08f,
                    dir * Random.Range(11.5f, 16.5f),
                    Random.insideUnitSphere * 280f,
                    -0.08f,
                    Random.Range(0.36f, 0.54f),
                    Vector3.one * Random.Range(0.14f, 0.22f),
                    Vector3.one * Random.Range(0.55f, 0.88f),
                    fireCol,
                    3.8f);
            }

            // 2. Thick billowing smoke & hot ash clouds surging up to 8.5m!
            for (int i = 0; i < 2; i++)
            {
                Vector3 spread = right * Random.Range(-0.34f, 0.34f) + Vector3.up * Random.Range(-0.14f, 0.30f);
                Vector3 dir = (forward + spread).normalized;
                Color smokeCol = (i == 0)
                    ? new Color(0.72f, 0.72f, 0.75f, 0.92f)
                    : new Color(0.84f, 0.58f, 0.34f, 0.90f);

                SpawnVfxPrimitive(
                    PrimitiveType.Sphere,
                    "Vfx_CigBlowSmoke",
                    tipPos + forward * 0.25f + Random.insideUnitSphere * 0.12f,
                    dir * Random.Range(9.5f, 14.5f) + Vector3.up * 0.85f,
                    Random.insideUnitSphere * 150f,
                    -0.10f,
                    Random.Range(0.52f, 0.78f),
                    Vector3.one * Random.Range(0.22f, 0.34f),
                    Vector3.one * Random.Range(0.95f, 1.55f),
                    smokeCol,
                    0.40f);
            }

            // 3. Hot glowing ember cinders crackling through the cone
            SpawnVfxPrimitive(
                PrimitiveType.Cube,
                "Vfx_CigFlameCinder",
                tipPos + Random.insideUnitSphere * 0.10f,
                (forward + right * Random.Range(-0.32f, 0.32f) + Vector3.up * Random.Range(0.05f, 0.30f)).normalized * Random.Range(13f, 18f),
                Random.insideUnitSphere * 640f,
                0.22f,
                Random.Range(0.32f, 0.52f),
                Vector3.one * Random.Range(0.05f, 0.10f),
                Vector3.zero,
                new Color(1.0f, 0.60f, 0.10f, 1f),
                4.0f);
        }

        private void SpawnLitTipAmbientPuff()
        {
            Vector3 tipPos = GetLitTipPosition();
            _smokeTickCount++;

            Color smokeCol = Color.Lerp(new Color(0.76f, 0.77f, 0.80f, 0.90f), new Color(0.90f, 0.88f, 0.85f, 0.90f), Random.value);
            SpawnVfxPrimitive(
                PrimitiveType.Sphere,
                "Vfx_CigSmokePuff",
                tipPos + Random.insideUnitSphere * 0.035f,
                new Vector3(Random.Range(-0.28f, 0.28f), Random.Range(0.75f, 1.25f), Random.Range(-0.28f, 0.28f)),
                Random.insideUnitSphere * 95f,
                0f,
                Random.Range(0.65f, 0.95f),
                Vector3.one * Random.Range(0.06f, 0.09f),
                Vector3.one * Random.Range(0.22f, 0.30f),
                smokeCol,
                0.20f);

            if (_smokeTickCount % 2 == 0)
            {
                Color emberCol = Random.value > 0.45f
                    ? new Color(1.0f, 0.46f, 0.06f, 1f)
                    : new Color(1.0f, 0.84f, 0.22f, 1f);
                SpawnVfxPrimitive(
                    PrimitiveType.Cube,
                    "Vfx_CigEmberSpark",
                    tipPos + Random.insideUnitSphere * 0.05f,
                    new Vector3(Random.Range(-0.65f, 0.65f), Random.Range(1.1f, 2.0f), Random.Range(-0.65f, 0.65f)),
                    Random.insideUnitSphere * 420f,
                    0.18f,
                    Random.Range(0.32f, 0.55f),
                    Vector3.one * Random.Range(0.025f, 0.045f),
                    Vector3.zero,
                    emberCol,
                    3.2f);
            }
        }

        private void SpawnVfxPrimitive(
            PrimitiveType type,
            string objName,
            Vector3 position,
            Vector3 velocity,
            Vector3 angularVelocity,
            float gravityScale,
            float lifetime,
            Vector3 startScale,
            Vector3 endScale,
            Color color,
            float emissionIntensity)
        {
            if (_cachedVfxShader == null)
            {
                _cachedVfxShader = Shader.Find("Universal Render Pipeline/Unlit")
                                   ?? Shader.Find("Universal Render Pipeline/Lit")
                                   ?? Shader.Find("Sprites/Default");
            }

            var go = GameObject.CreatePrimitive(type);
            go.name = objName;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            go.transform.position = position;
            go.transform.localScale = startScale;

            var mat = new Material(_cachedVfxShader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (emissionIntensity > 0f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emissionIntensity);
            }
            go.GetComponent<Renderer>().sharedMaterial = mat;

            var piece = go.AddComponent<GameplayVfxPiece>();
            piece.ownedMaterial = mat;
            piece.baseColor = color;
            piece.velocity = velocity;
            piece.angularVelocity = angularVelocity;
            piece.gravityScale = gravityScale;
            piece.lifetime = lifetime;
            piece.startScale = startScale;
            piece.endScale = endScale;
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            if (root == null) return null;
            foreach (Transform child in root)
            {
                if (child.name == targetName) return child;
                Transform nested = FindChildByName(child, targetName);
                if (nested != null) return nested;
            }
            return null;
        }
    }
}
