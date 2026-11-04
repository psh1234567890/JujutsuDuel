using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum SpellFlightEndReason { Collision, RangeLimit }

    // A post-commit observation. This never applies damage or decides a collision.
    public readonly struct SpellFlightResolution
    {
        public AttackContext Attack { get; }
        public Vector3 Point { get; }
        public DamageResult Damage { get; }
        public SpellFlightEndReason Reason { get; }

        internal SpellFlightResolution(AttackContext attack, Vector3 point, DamageResult damage, SpellFlightEndReason reason)
        {
            Attack = attack;
            Point = point;
            Damage = damage;
            Reason = reason;
        }
    }
}
