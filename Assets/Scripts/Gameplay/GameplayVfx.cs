using UnityEngine;
using UnityEngine.Rendering;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Self-cleaning animated procedural VFX piece (zero static mutable fields, URP-ready).
    /// </summary>
    public class GameplayVfxPiece : MonoBehaviour
    {
        public Vector3 velocity;
        public Vector3 angularVelocity;
        public float gravityScale = 0f;
        public float lifetime = 0.35f;
        public Vector3 startScale = Vector3.one;
        public Vector3 endScale = Vector3.zero;
        public Color baseColor = Color.cyan;
        public Material ownedMaterial;

        private float _age;

        private void Update()
        {
            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= lifetime)
            {
                Destroy(gameObject);
                return;
            }

            float t = Mathf.Clamp01(_age / lifetime);
            velocity.y -= 18f * gravityScale * dt;
            transform.position += velocity * dt;
            transform.Rotate(angularVelocity * dt, Space.Self);
            transform.localScale = Vector3.Lerp(startScale, endScale, t);

            if (ownedMaterial != null)
            {
                Color c = baseColor;
                c.a = Mathf.Clamp01(1f - t);
                if (ownedMaterial.HasProperty("_BaseColor")) ownedMaterial.SetColor("_BaseColor", c);
                if (ownedMaterial.HasProperty("_Color")) ownedMaterial.SetColor("_Color", c);
                if (ownedMaterial.HasProperty("_EmissionColor")) ownedMaterial.SetColor("_EmissionColor", c * (2.2f * (1f - t)));
            }
        }

        private void OnDestroy()
        {
            if (ownedMaterial != null)
            {
                Destroy(ownedMaterial);
            }
        }
    }

    /// <summary>
    /// Persistent torso-mounted looping Fire, Smoke, Ember & flickering PointLight rig attached to burning enemies.
    /// Zero static mutable fields; cleanly stops emission on extinguish/death or clears immediately on water splash.
    /// </summary>
    public class BurningFireVfxRig : MonoBehaviour
    {
        public ParticleSystem flameAlphaPs;
        public ParticleSystem flameAdditivePs;
        public ParticleSystem smokePs;
        public ParticleSystem emberPs;
        public Light flickerLight;
        public float baseLightIntensity = 2.6f;

        private bool _isBurning;
        private float _flickerPhase;
        private float _lightBlend;

        public bool IsBurning => _isBurning;

        public void SetBurning(bool active)
        {
            if (_isBurning == active) return;
            _isBurning = active;

            SetParticlePlaying(flameAlphaPs, active);
            SetParticlePlaying(flameAdditivePs, active);
            SetParticlePlaying(smokePs, active);
            SetParticlePlaying(emberPs, active);
        }

        public void ExtinguishImmediate()
        {
            _isBurning = false;
            _lightBlend = 0f;

            StopAndClear(flameAlphaPs);
            StopAndClear(flameAdditivePs);
            StopAndClear(smokePs);
            StopAndClear(emberPs);

            if (flickerLight != null)
            {
                flickerLight.intensity = 0f;
                flickerLight.enabled = false;
            }
        }

        private void Update()
        {
            if (flickerLight == null) return;

            float dt = Time.deltaTime;
            float target = _isBurning ? 1f : 0f;
            _lightBlend = Mathf.MoveTowards(_lightBlend, target, dt * (_isBurning ? 7.5f : 3.2f));

            if (_lightBlend <= 0.005f)
            {
                if (flickerLight.enabled)
                {
                    flickerLight.intensity = 0f;
                    flickerLight.enabled = false;
                }
                return;
            }

            if (!flickerLight.enabled) flickerLight.enabled = true;
            _flickerPhase += dt * 19f;
            float flicker = 0.80f
                + Mathf.Sin(_flickerPhase) * 0.14f
                + Mathf.Sin(_flickerPhase * 2.3f + 1.1f) * 0.10f;
            flickerLight.intensity = baseLightIntensity * _lightBlend * flicker;
        }

        private static void SetParticlePlaying(ParticleSystem ps, bool active)
        {
            if (ps == null) return;
            if (active)
            {
                if (!ps.isPlaying) ps.Play(false);
            }
            else
            {
                if (ps.isPlaying) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static void StopAndClear(ParticleSystem ps)
        {
            if (ps == null) return;
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }

    /// <summary>
    /// Stylized URP VFX spawner for real ParticleSystem fire/flames/smoke/embers, melee slashes,
    /// magic impacts, AoE rings, and Salou harbor splashes.
    /// Loads pre-built Particle materials from Assets/Resources/VFX/ so WebGL never strips URP particle shaders.
    /// Zero mutable static fields.
    /// </summary>
    public static class GameplayVfx
    {
        private const string FireAdditiveMatResource = "VFX/M_VFX_FireFlame_Additive";
        private const string FireAlphaMatResource = "VFX/M_VFX_FireFlame_Alpha";
        private const string SmokeAlphaMatResource = "VFX/M_VFX_SmokePlume_Alpha";
        private const string EmberAdditiveMatResource = "VFX/M_VFX_EmberSpark_Additive";

        private const string FireTexResource = "VFX/T_VFX_FireFlame";
        private const string SmokeTexResource = "VFX/T_VFX_SmokePlume";
        private const string EmberTexResource = "VFX/T_VFX_EmberSpark";

        // =====================================================================
        //  WEBGL-SAFE URP PARTICLE MATERIAL LOADERS (RESOURCES/VFX + FALLBACK)
        // =====================================================================

        public static Material LoadFireFlameAdditiveMaterial()
        {
            Material mat = Resources.Load<Material>(FireAdditiveMatResource);
            return mat != null ? mat : CreateRuntimeParticleFallback(FireTexResource, additive: true);
        }

        public static Material LoadFireFlameAlphaMaterial()
        {
            Material mat = Resources.Load<Material>(FireAlphaMatResource);
            return mat != null ? mat : CreateRuntimeParticleFallback(FireTexResource, additive: false);
        }

        public static Material LoadSmokePlumeAlphaMaterial()
        {
            Material mat = Resources.Load<Material>(SmokeAlphaMatResource);
            return mat != null ? mat : CreateRuntimeParticleFallback(SmokeTexResource, additive: false);
        }

        public static Material LoadEmberSparkAdditiveMaterial()
        {
            Material mat = Resources.Load<Material>(EmberAdditiveMatResource);
            return mat != null ? mat : CreateRuntimeParticleFallback(EmberTexResource, additive: true);
        }

        private static Material CreateRuntimeParticleFallback(string textureResourcePath, bool additive)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                            ?? Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            Texture2D tex = Resources.Load<Texture2D>(textureResourcePath);
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Off);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive) mat.EnableKeyword("_BLENDMODE_ADD");
            return mat;
        }

        private static void ConfigureRenderer(ParticleSystemRenderer psr, Material mat, bool stretched = false, float velocityScale = 0.05f, float lengthScale = 1.6f)
        {
            if (psr == null) return;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.alignment = ParticleSystemRenderSpace.View;
            if (stretched)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = velocityScale;
                psr.lengthScale = lengthScale;
            }
            else
            {
                psr.renderMode = ParticleSystemRenderMode.Billboard;
            }
        }

        private static Gradient MakeFlameAlphaGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.86f, 0.22f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.44f, 0.04f), 0.35f),
                    new GradientColorKey(new Color(0.86f, 0.14f, 0.02f), 0.75f),
                    new GradientColorKey(new Color(0.32f, 0.05f, 0.02f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(0.92f, 0.14f),
                    new GradientAlphaKey(0.78f, 0.62f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            return g;
        }

        private static Gradient MakeFlameAdditiveGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.96f, 0.65f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.72f, 0.14f), 0.32f),
                    new GradientColorKey(new Color(1.00f, 0.28f, 0.02f), 0.75f),
                    new GradientColorKey(new Color(0.45f, 0.06f, 0.00f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(0.95f, 0.12f),
                    new GradientAlphaKey(0.60f, 0.60f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            return g;
        }

        private static Gradient MakeSmokeGradient(Color startTint, Color midTint, float peakAlpha = 0.64f)
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(startTint, 0.00f),
                    new GradientColorKey(midTint, 0.45f),
                    new GradientColorKey(new Color(0.16f, 0.16f, 0.18f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(0.00f, 0.00f),
                    new GradientAlphaKey(peakAlpha, 0.18f),
                    new GradientAlphaKey(peakAlpha * 0.65f, 0.65f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            return g;
        }

        private static Gradient MakeEmberGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.00f, 0.98f, 0.72f), 0.00f),
                    new GradientColorKey(new Color(1.00f, 0.62f, 0.10f), 0.45f),
                    new GradientColorKey(new Color(0.95f, 0.20f, 0.02f), 1.00f)
                },
                new[]
                {
                    new GradientAlphaKey(1.00f, 0.00f),
                    new GradientAlphaKey(0.95f, 0.60f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            return g;
        }

        // =====================================================================
        //  REAL PARTICLE FIRE VFX (SLASH ARC, THRUST LANCE, IMPACT, BURNING ORC)
        // =====================================================================

        /// <summary>
        /// Spawns a vivid fiery horizontal sweep arc made of real layered URP Flame & Ember ParticleSystems.
        /// </summary>
        public static void SpawnFireSlashArc(Vector3 origin, Vector3 forward, float radius, float arcDegrees, bool reverseSweep = false)
        {
            Vector3 flatFwd = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            var root = new GameObject("Vfx_FireSlashArc");
            root.transform.position = origin;
            root.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);

            // 1. Saturated outer alpha flame ribbon along the sweep arc
            var alphaPs = CreateBurstParticleChild(root.transform, "PS_ArcFlameAlpha", LoadFireFlameAlphaMaterial(), stretched: false);
            var aMain = alphaPs.main;
            aMain.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.40f);
            aMain.startSize = new ParticleSystem.MinMaxCurve(0.42f, 0.76f);
            aMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            aMain.gravityModifier = -0.18f;
            var aCol = alphaPs.colorOverLifetime;
            aCol.enabled = true;
            aCol.color = new ParticleSystem.MinMaxGradient(MakeFlameAlphaGradient());
            var aSize = alphaPs.sizeOverLifetime;
            aSize.enabled = true;
            aSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.55f),
                new Keyframe(0.28f, 1.15f),
                new Keyframe(1f, 0.25f)));

            // 2. Blazing golden-yellow additive core along the sweep arc
            var addPs = CreateBurstParticleChild(root.transform, "PS_ArcFlameCore", LoadFireFlameAdditiveMaterial(), stretched: false);
            var cMain = addPs.main;
            cMain.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.30f);
            cMain.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.58f);
            cMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            cMain.gravityModifier = -0.12f;
            var cCol = addPs.colorOverLifetime;
            cCol.enabled = true;
            cCol.color = new ParticleSystem.MinMaxGradient(MakeFlameAdditiveGradient());
            var cSize = addPs.sizeOverLifetime;
            cSize.enabled = true;
            cSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.6f),
                new Keyframe(0.25f, 1.0f),
                new Keyframe(1f, 0.1f)));

            // 3. Sizzling stretched ember sparks flying outward along the slash tangent
            var sparkPs = CreateBurstParticleChild(root.transform, "PS_ArcEmbers", LoadEmberSparkAdditiveMaterial(), stretched: true, velocityScale: 0.055f, lengthScale: 1.8f);
            var sMain = sparkPs.main;
            sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.26f, 0.52f);
            sMain.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            sMain.gravityModifier = 0.35f;
            var sCol = sparkPs.colorOverLifetime;
            sCol.enabled = true;
            sCol.color = new ParticleSystem.MinMaxGradient(MakeEmberGradient());

            // Emit tightly spaced flame tongues + sparks along the curved horizontal sweep!
            int steps = 16;
            float startAngle = -arcDegrees * 0.5f;
            float angleStep = arcDegrees / Mathf.Max(1, steps - 1);

            for (int i = 0; i < steps; i++)
            {
                float frac = i / (float)Mathf.Max(1, steps - 1);
                float angle = startAngle + angleStep * (reverseSweep ? (steps - 1 - i) : i);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * flatFwd;
                Vector3 tangent = Vector3.Cross(Vector3.up, dir) * (reverseSweep ? -1f : 1f);

                float ringRadius = radius * Mathf.Lerp(0.56f, 0.88f, Mathf.Sin(frac * Mathf.PI) * 0.7f + 0.3f);
                Vector3 pos = origin + dir * ringRadius + Vector3.up * Random.Range(-0.14f, 0.16f);
                Vector3 vel = dir * Random.Range(2.4f, 4.4f) + tangent * Random.Range(2.0f, 4.2f) + Vector3.up * Random.Range(0.4f, 1.3f);

                var emitA = new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = vel,
                    startSize = Random.Range(0.46f, 0.78f) * (0.75f + Mathf.Sin(frac * Mathf.PI) * 0.45f),
                    startLifetime = Random.Range(0.24f, 0.38f)
                };
                alphaPs.Emit(emitA, 1);

                var emitC = new ParticleSystem.EmitParams
                {
                    position = pos + dir * 0.08f,
                    velocity = vel * 1.15f,
                    startSize = Random.Range(0.32f, 0.56f),
                    startLifetime = Random.Range(0.18f, 0.28f)
                };
                addPs.Emit(emitC, 1);

                if (i % 2 == 0)
                {
                    for (int sIdx = 0; sIdx < 2; sIdx++)
                    {
                        var emitS = new ParticleSystem.EmitParams
                        {
                            position = pos + Random.insideUnitSphere * 0.12f,
                            velocity = dir * Random.Range(6.5f, 12.0f) + tangent * Random.Range(2.2f, 5.8f) + Vector3.up * Random.Range(0.8f, 3.0f),
                            startSize = Random.Range(0.08f, 0.16f),
                            startLifetime = Random.Range(0.28f, 0.52f)
                        };
                        sparkPs.Emit(emitS, 1);
                    }
                }
            }

            Object.Destroy(root, 0.85f);
        }

        /// <summary>
        /// Spawns a snappy focused forward fire-poke lance shooting straight out from the glowing cigarette tip!
        /// </summary>
        public static void SpawnFireThrustBurst(Vector3 tipPos, Vector3 forward, float range = 4.0f)
        {
            Vector3 flatFwd = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, flatFwd).normalized;

            var root = new GameObject("Vfx_FireThrustLance");
            root.transform.position = tipPos;
            root.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);

            // 1. Saturated flame spear body
            var alphaPs = CreateBurstParticleChild(root.transform, "PS_ThrustFlameAlpha", LoadFireFlameAlphaMaterial(), stretched: false);
            var aMain = alphaPs.main;
            aMain.gravityModifier = -0.14f;
            aMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var aCol = alphaPs.colorOverLifetime;
            aCol.enabled = true;
            aCol.color = new ParticleSystem.MinMaxGradient(MakeFlameAlphaGradient());
            var aSize = alphaPs.sizeOverLifetime;
            aSize.enabled = true;
            aSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.30f, 1.20f),
                new Keyframe(1f, 0.35f)));

            // 2. White-gold molten flame core
            var addPs = CreateBurstParticleChild(root.transform, "PS_ThrustFlameCore", LoadFireFlameAdditiveMaterial(), stretched: false);
            var cMain = addPs.main;
            cMain.gravityModifier = -0.08f;
            cMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var cCol = addPs.colorOverLifetime;
            cCol.enabled = true;
            cCol.color = new ParticleSystem.MinMaxGradient(MakeFlameAdditiveGradient());

            // 3. Hot cigarette ash smoke puff
            var smokePs = CreateBurstParticleChild(root.transform, "PS_ThrustSmoke", LoadSmokePlumeAlphaMaterial(), stretched: false);
            var smMain = smokePs.main;
            smMain.gravityModifier = -0.22f;
            smMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var smCol = smokePs.colorOverLifetime;
            smCol.enabled = true;
            smCol.color = new ParticleSystem.MinMaxGradient(MakeSmokeGradient(
                new Color(0.84f, 0.74f, 0.62f),
                new Color(0.46f, 0.44f, 0.44f),
                0.52f));

            // 4. High-speed stretched ember sparks
            var sparkPs = CreateBurstParticleChild(root.transform, "PS_ThrustEmbers", LoadEmberSparkAdditiveMaterial(), stretched: true, velocityScale: 0.065f, lengthScale: 2.1f);
            var sMain = sparkPs.main;
            sMain.gravityModifier = 0.25f;
            var sCol = sparkPs.colorOverLifetime;
            sCol.enabled = true;
            sCol.color = new ParticleSystem.MinMaxGradient(MakeEmberGradient());

            float jetReach = Mathf.Clamp(range * 0.45f, 1.1f, 2.2f);
            for (int i = 0; i < 12; i++)
            {
                float frac = i / 11f;
                Vector3 jitter = right * Random.Range(-0.14f, 0.14f) + Vector3.up * Random.Range(-0.10f, 0.14f);
                Vector3 pos = tipPos + flatFwd * (frac * jetReach) + jitter;
                Vector3 vel = flatFwd * Random.Range(9.5f, 15.5f) + jitter * 4.5f + Vector3.up * Random.Range(0.1f, 0.9f);

                alphaPs.Emit(new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = vel,
                    startSize = Mathf.Lerp(0.36f, 0.72f, frac),
                    startLifetime = Random.Range(0.20f, 0.34f)
                }, 1);

                addPs.Emit(new ParticleSystem.EmitParams
                {
                    position = pos,
                    velocity = vel * 1.12f,
                    startSize = Mathf.Lerp(0.26f, 0.52f, frac),
                    startLifetime = Random.Range(0.16f, 0.26f)
                }, 1);

                if (i % 3 == 0)
                {
                    smokePs.Emit(new ParticleSystem.EmitParams
                    {
                        position = pos + flatFwd * 0.2f,
                        velocity = flatFwd * Random.Range(6.5f, 10.5f) + Vector3.up * Random.Range(0.6f, 1.6f),
                        startSize = Random.Range(0.45f, 0.78f),
                        startLifetime = Random.Range(0.38f, 0.62f)
                    }, 1);
                }
            }

            for (int i = 0; i < 16; i++)
            {
                Vector3 spread = right * Random.Range(-0.28f, 0.28f) + Vector3.up * Random.Range(-0.14f, 0.28f);
                Vector3 dir = (flatFwd + spread).normalized;
                sparkPs.Emit(new ParticleSystem.EmitParams
                {
                    position = tipPos + flatFwd * Random.Range(0.05f, 0.65f),
                    velocity = dir * Random.Range(11.5f, 19.0f),
                    startSize = Random.Range(0.07f, 0.15f),
                    startLifetime = Random.Range(0.24f, 0.46f)
                }, 1);
            }

            Object.Destroy(root, 0.85f);
        }

        /// <summary>
        /// Spawns a vivid fire & ember hit burst when an enemy is struck by fire weapons or flamethrower ticks.
        /// </summary>
        public static void SpawnFireImpactBurst(Vector3 position, int flameCount = 7, int sparkCount = 12)
        {
            var root = new GameObject("Vfx_FireImpactBurst");
            root.transform.position = position;

            var alphaPs = CreateBurstParticleChild(root.transform, "PS_HitFlameAlpha", LoadFireFlameAlphaMaterial(), stretched: false);
            var aMain = alphaPs.main;
            aMain.gravityModifier = -0.22f;
            aMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var aCol = alphaPs.colorOverLifetime;
            aCol.enabled = true;
            aCol.color = new ParticleSystem.MinMaxGradient(MakeFlameAlphaGradient());

            var addPs = CreateBurstParticleChild(root.transform, "PS_HitFlameAdd", LoadFireFlameAdditiveMaterial(), stretched: false);
            var cMain = addPs.main;
            cMain.gravityModifier = -0.15f;
            cMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var cCol = addPs.colorOverLifetime;
            cCol.enabled = true;
            cCol.color = new ParticleSystem.MinMaxGradient(MakeFlameAdditiveGradient());

            var sparkPs = CreateBurstParticleChild(root.transform, "PS_HitEmbers", LoadEmberSparkAdditiveMaterial(), stretched: true, velocityScale: 0.055f, lengthScale: 1.7f);
            var sMain = sparkPs.main;
            sMain.gravityModifier = 0.55f;
            var sCol = sparkPs.colorOverLifetime;
            sCol.enabled = true;
            sCol.color = new ParticleSystem.MinMaxGradient(MakeEmberGradient());

            for (int i = 0; i < flameCount; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.7f + 0.35f;
                dir.Normalize();

                alphaPs.Emit(new ParticleSystem.EmitParams
                {
                    position = position + Random.insideUnitSphere * 0.18f,
                    velocity = dir * Random.Range(1.5f, 3.8f),
                    startSize = Random.Range(0.38f, 0.72f),
                    startLifetime = Random.Range(0.22f, 0.38f)
                }, 1);

                if (i % 2 == 0)
                {
                    addPs.Emit(new ParticleSystem.EmitParams
                    {
                        position = position + Random.insideUnitSphere * 0.14f,
                        velocity = dir * Random.Range(1.8f, 4.4f),
                        startSize = Random.Range(0.28f, 0.52f),
                        startLifetime = Random.Range(0.18f, 0.30f)
                    }, 1);
                }
            }

            for (int i = 0; i < sparkCount; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.65f + 0.35f;
                dir.Normalize();

                sparkPs.Emit(new ParticleSystem.EmitParams
                {
                    position = position + Random.insideUnitSphere * 0.14f,
                    velocity = dir * Random.Range(4.8f, 9.5f),
                    startSize = Random.Range(0.07f, 0.15f),
                    startLifetime = Random.Range(0.24f, 0.48f)
                }, 1);
            }

            Object.Destroy(root, 0.75f);
        }

        /// <summary>
        /// Creates a persistent torso-attached looping Fire, Smoke, Ember & flickering PointLight rig for burning enemies.
        /// Uses World simulation space so flames and dark smoke trail organically behind moving/ragdolling orcs!
        /// </summary>
        public static BurningFireVfxRig CreateBurningCharacterRig(Transform parent, Vector3 localOffset, float scale = 1.0f)
        {
            var root = new GameObject("Vfx_BurningOrcFire");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localOffset;
            root.transform.localRotation = Quaternion.identity;

            float s = Mathf.Clamp(scale, 0.65f, 1.8f);
            var rig = root.AddComponent<BurningFireVfxRig>();

            // 1. Saturated Alpha Flame Tongues licking upward off the orc's torso
            var flameAlphaGo = new GameObject("PS_BurnFlamesAlpha");
            flameAlphaGo.transform.SetParent(root.transform, false);
            var flameAlpha = flameAlphaGo.AddComponent<ParticleSystem>();
            flameAlpha.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = flameAlpha.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.40f, 0.68f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.85f * s, 1.95f * s);
                m.startSize = new ParticleSystem.MinMaxCurve(0.42f * s, 0.78f * s);
                m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                m.gravityModifier = -0.35f;
                m.maxParticles = 64;

                var em = flameAlpha.emission;
                em.enabled = true;
                em.rateOverTime = 26f;

                var sh = flameAlpha.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 16f;
                sh.radius = 0.28f * s;
                sh.rotation = new Vector3(-90f, 0f, 0f); // Emit straight upward (+Y)

                var col = flameAlpha.colorOverLifetime;
                col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(MakeFlameAlphaGradient());

                var size = flameAlpha.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0.0f, 0.50f),
                    new Keyframe(0.28f, 1.15f),
                    new Keyframe(1.0f, 0.18f)));

                var noise = flameAlpha.noise;
                noise.enabled = true;
                noise.strength = 0.55f * s;
                noise.frequency = 2.4f;
                noise.scrollSpeed = 1.6f;

                ConfigureRenderer(flameAlpha.GetComponent<ParticleSystemRenderer>(), LoadFireFlameAlphaMaterial(), stretched: false);
            }
            rig.flameAlphaPs = flameAlpha;

            // 2. Bright Golden-Yellow Additive Inner Fire Core
            var flameAddGo = new GameObject("PS_BurnFlamesCore");
            flameAddGo.transform.SetParent(root.transform, false);
            var flameAdd = flameAddGo.AddComponent<ParticleSystem>();
            flameAdd.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = flameAdd.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.26f, 0.48f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.75f * s, 1.75f * s);
                m.startSize = new ParticleSystem.MinMaxCurve(0.30f * s, 0.58f * s);
                m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                m.gravityModifier = -0.28f;
                m.maxParticles = 48;

                var em = flameAdd.emission;
                em.enabled = true;
                em.rateOverTime = 20f;

                var sh = flameAdd.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Sphere;
                sh.radius = 0.24f * s;

                var col = flameAdd.colorOverLifetime;
                col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(MakeFlameAdditiveGradient());

                var size = flameAdd.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0.0f, 0.65f),
                    new Keyframe(0.30f, 1.05f),
                    new Keyframe(1.0f, 0.10f)));

                ConfigureRenderer(flameAdd.GetComponent<ParticleSystemRenderer>(), LoadFireFlameAdditiveMaterial(), stretched: false);
            }
            rig.flameAdditivePs = flameAdd;

            // 3. Rising Dark Smoke Plume off the Burning Orc
            var smokeGo = new GameObject("PS_BurnSmoke");
            smokeGo.transform.SetParent(root.transform, false);
            smokeGo.transform.localPosition = new Vector3(0f, 0.35f * s, 0f);
            var smoke = smokeGo.AddComponent<ParticleSystem>();
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = smoke.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(0.9f * s, 1.8f * s);
                m.startSize = new ParticleSystem.MinMaxCurve(0.38f * s, 0.65f * s);
                m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                m.gravityModifier = -0.22f;
                m.maxParticles = 36;

                var em = smoke.emission;
                em.enabled = true;
                em.rateOverTime = 12f;

                var sh = smoke.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 20f;
                sh.radius = 0.22f * s;
                sh.rotation = new Vector3(-90f, 0f, 0f);

                var col = smoke.colorOverLifetime;
                col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(MakeSmokeGradient(
                    new Color(0.38f, 0.24f, 0.16f),
                    new Color(0.20f, 0.19f, 0.20f),
                    0.58f));

                var size = smoke.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0.0f, 0.65f),
                    new Keyframe(0.5f, 1.35f),
                    new Keyframe(1.0f, 2.05f)));

                var noise = smoke.noise;
                noise.enabled = true;
                noise.strength = 0.45f;
                noise.frequency = 1.4f;
                noise.scrollSpeed = 0.8f;

                ConfigureRenderer(smoke.GetComponent<ParticleSystemRenderer>(), LoadSmokePlumeAlphaMaterial(), stretched: false);
            }
            rig.smokePs = smoke;

            // 4. Crackling Rising Ember Sparks
            var emberGo = new GameObject("PS_BurnEmbers");
            emberGo.transform.SetParent(root.transform, false);
            var ember = emberGo.AddComponent<ParticleSystem>();
            ember.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            {
                var m = ember.main;
                m.loop = true;
                m.playOnAwake = false;
                m.simulationSpace = ParticleSystemSimulationSpace.World;
                m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
                m.startSpeed = new ParticleSystem.MinMaxCurve(1.8f * s, 3.6f * s);
                m.startSize = new ParticleSystem.MinMaxCurve(0.06f * s, 0.12f * s);
                m.gravityModifier = -0.15f;
                m.maxParticles = 32;

                var em = ember.emission;
                em.enabled = true;
                em.rateOverTime = 12f;

                var sh = ember.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Cone;
                sh.angle = 32f;
                sh.radius = 0.28f * s;
                sh.rotation = new Vector3(-90f, 0f, 0f);

                var col = ember.colorOverLifetime;
                col.enabled = true;
                col.color = new ParticleSystem.MinMaxGradient(MakeEmberGradient());

                var noise = ember.noise;
                noise.enabled = true;
                noise.strength = 0.8f;
                noise.frequency = 3.2f;

                ConfigureRenderer(ember.GetComponent<ParticleSystemRenderer>(), LoadEmberSparkAdditiveMaterial(), stretched: true, velocityScale: 0.045f, lengthScale: 1.5f);
            }
            rig.emberPs = ember;

            // 5. Warm Flickering Fire PointLight (no shadows -> WebGL fast!)
            var lightGo = new GameObject("Light_BurnGlow");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.25f * s, 0f);
            var ptLight = lightGo.AddComponent<Light>();
            ptLight.type = LightType.Point;
            ptLight.color = new Color(1.0f, 0.46f, 0.08f);
            ptLight.range = 4.2f * s;
            ptLight.intensity = 0f;
            ptLight.shadows = LightShadows.None;
            ptLight.enabled = false;
            rig.flickerLight = ptLight;
            rig.baseLightIntensity = 2.6f * s;

            return rig;
        }

        private static ParticleSystem CreateBurstParticleChild(
            Transform parent,
            string childName,
            Material mat,
            bool stretched,
            float velocityScale = 0.05f,
            float lengthScale = 1.6f)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            var em = ps.emission;
            em.enabled = false;

            var sh = ps.shape;
            sh.enabled = false;

            ConfigureRenderer(ps.GetComponent<ParticleSystemRenderer>(), mat, stretched, velocityScale, lengthScale);
            return ps;
        }

        // =====================================================================
        //  EXISTING STYLIZED VFX HELPERS (PRESERVED FOR FULL COMPATIBILITY)
        // =====================================================================

        private static Material CreateUnlitVfxMaterial(Color color, float emissionIntensity = 2.0f)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Universal Render Pipeline/Lit")
                            ?? Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emissionIntensity);
            }
            return mat;
        }

        public static void SpawnImpactBurst(Vector3 position, Color primaryColor, Color secondaryColor, int count = 10, float speed = 6.5f)
        {
            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(i % 2 == 0 ? PrimitiveType.Cube : PrimitiveType.Sphere);
                go.name = "Vfx_Spark";
                var col = go.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);

                go.transform.position = position;
                Color c = (i % 3 == 0) ? secondaryColor : primaryColor;
                var mat = CreateUnlitVfxMaterial(c, 2.5f);
                go.GetComponent<Renderer>().sharedMaterial = mat;

                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.7f + 0.25f;
                dir.Normalize();

                var piece = go.AddComponent<GameplayVfxPiece>();
                piece.ownedMaterial = mat;
                piece.baseColor = c;
                piece.velocity = dir * Random.Range(speed * 0.55f, speed * 1.25f);
                piece.angularVelocity = Random.insideUnitSphere * 540f;
                piece.gravityScale = 0.65f;
                piece.lifetime = Random.Range(0.22f, 0.42f);
                float sz = Random.Range(0.10f, 0.22f);
                piece.startScale = new Vector3(sz, sz * 1.4f, sz);
                piece.endScale = Vector3.zero;
            }
        }

        public static void SpawnSlashArc(Vector3 origin, Vector3 forward, float radius, float arcDegrees, Color color, bool reverseSweep = false)
        {
            int segments = arcDegrees >= 300f ? 14 : 7;
            Vector3 flatFwd = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            float startAngle = -arcDegrees * 0.5f;
            float step = arcDegrees / Mathf.Max(1, segments - 1);

            for (int i = 0; i < segments; i++)
            {
                float frac = i / (float)Mathf.Max(1, segments - 1);
                float angle = startAngle + step * (reverseSweep ? (segments - 1 - i) : i);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * flatFwd;
                Vector3 pos = origin + dir * (radius * 0.72f);

                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Vfx_SlashSegment";
                var col = go.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);

                go.transform.position = pos;
                go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

                Color segCol = Color.Lerp(color, Color.white, Mathf.Sin(frac * Mathf.PI) * 0.5f);
                var mat = CreateUnlitVfxMaterial(segCol, 2.8f);
                go.GetComponent<Renderer>().sharedMaterial = mat;

                var piece = go.AddComponent<GameplayVfxPiece>();
                piece.ownedMaterial = mat;
                piece.baseColor = segCol;
                piece.velocity = dir * (radius * 1.8f);
                piece.angularVelocity = Vector3.zero;
                piece.gravityScale = 0f;
                piece.lifetime = 0.16f + frac * 0.06f;
                float thickness = Mathf.Lerp(0.10f, 0.26f, Mathf.Sin(frac * Mathf.PI));
                piece.startScale = new Vector3(radius * 0.36f, 0.08f, thickness);
                piece.endScale = new Vector3(radius * 0.52f, 0.01f, 0.02f);
            }
        }

        public static void SpawnAoERing(Vector3 center, float radius, Color ringColor, Color sparkColor, float duration = 0.42f)
        {
            int ringSegments = 16;
            for (int i = 0; i < ringSegments; i++)
            {
                float angle = i * (360f / ringSegments);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;

                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Vfx_AoERing";
                var col = go.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);

                go.transform.position = center + dir * (radius * 0.18f) + Vector3.up * 0.15f;
                go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

                var mat = CreateUnlitVfxMaterial(ringColor, 3.0f);
                go.GetComponent<Renderer>().sharedMaterial = mat;

                var piece = go.AddComponent<GameplayVfxPiece>();
                piece.ownedMaterial = mat;
                piece.baseColor = ringColor;
                piece.velocity = dir * (radius / Mathf.Max(0.1f, duration) * 0.85f);
                piece.gravityScale = 0f;
                piece.lifetime = duration;
                piece.startScale = new Vector3(radius * 0.22f, 0.28f, 0.18f);
                piece.endScale = new Vector3(radius * 0.44f, 0.02f, 0.04f);
            }

            SpawnImpactBurst(center + Vector3.up * 0.4f, ringColor, sparkColor, 14, 9.5f);
        }

        public static void SpawnWaterSplash(Vector3 waterPosition)
        {
            Color foam = new Color(0.90f, 0.98f, 1.0f, 1f);
            Color sea = new Color(0.16f, 0.78f, 0.94f, 1f);

            // Expanding foam ring on Mediterranean Sea surface
            SpawnAoERing(waterPosition + Vector3.up * 0.08f, 3.4f, foam, sea, 0.55f);

            // High cartoon water plume droplets
            for (int i = 0; i < 16; i++)
            {
                var drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                drop.name = "Vfx_WaterDrop";
                var col = drop.GetComponent<Collider>();
                if (col != null) Object.Destroy(col);

                drop.transform.position = waterPosition + Vector3.up * 0.2f;
                Color c = (i % 2 == 0) ? foam : sea;
                var mat = CreateUnlitVfxMaterial(c, 1.4f);
                drop.GetComponent<Renderer>().sharedMaterial = mat;

                Vector3 outDir = new Vector3(Random.Range(-1f, 1f), Random.Range(1.4f, 2.6f), Random.Range(-1f, 1f)).normalized;
                var piece = drop.AddComponent<GameplayVfxPiece>();
                piece.ownedMaterial = mat;
                piece.baseColor = c;
                piece.velocity = outDir * Random.Range(6.5f, 11.5f);
                piece.gravityScale = 1.15f;
                piece.lifetime = Random.Range(0.55f, 0.85f);
                float sz = Random.Range(0.24f, 0.48f);
                piece.startScale = Vector3.one * sz;
                piece.endScale = Vector3.zero;
            }
        }
    }
}
