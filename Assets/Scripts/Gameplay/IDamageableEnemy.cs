using UnityEngine;

namespace Orcos4.Gameplay
{
    /// <summary>
    /// Shared combat interface implemented by both Quaternius wave enemies (EnemyAgent)
    /// and static practice targets (PracticeEnemyDummy).
    /// </summary>
    public interface IDamageableEnemy
    {
        Transform EnemyTransform { get; }
        string DisplayName { get; }
        float Health { get; }
        float MaxHealth { get; }
        float HealthNormalized { get; }
        bool IsDead { get; }
        bool IsSlowed { get; }
        bool IsBurning { get; }
        bool IsHeavy { get; }
        bool IsBoss { get; }
        bool IsTarred { get; }
        void TakeHit(float damage, Vector3 knockbackImpulse, float slowDuration = 0f, float slowMultiplier = 0.45f, bool localAttack = false);
        void TakeFireHit(float damage, Vector3 knockbackImpulse, float slowDuration = 0f, float slowFactor = 1f, bool localAttack = false);
        void ApplyContinuousSlow(float slowMultiplier, float duration);
        void ApplyTar(float duration, float slowFactor);
        void ApplyBurn(float damagePerSecond, float duration);
    }
}
