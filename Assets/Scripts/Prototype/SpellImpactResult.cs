using UnityEngine;

namespace JujutsuDuel.Prototype
{
    // Post-commit observation, not authority to apply damage or move a target.
    public readonly struct SpellImpactResult
    {
        public DamageResult Damage { get; }
        public Vector3 Point { get; }
        public Vector3 PushDirection { get; }
        public bool KnockbackAccepted { get; }

        internal SpellImpactResult(DamageResult damage, Vector3 point, Vector3 pushDirection, bool knockbackAccepted)
        {
            Damage = damage;
            Point = point;
            PushDirection = pushDirection;
            KnockbackAccepted = knockbackAccepted;
        }
    }
}
