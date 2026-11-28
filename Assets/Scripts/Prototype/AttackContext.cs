using System.Threading;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public enum AttackKind
    {
        Unknown = 0,
        BasicPunch = 1,
        EmpoweredPunch = 2,
        Ao = 3,
        Aka = 4,
        Murasaki = 5,
        RemoteMurasaki = 6,
        Dismantle = 7,
        Cleave = 8,
        BlackFlash = 9,
        MahoragaStrike = 10,
        MahoragaWorldSlash = 11,
        UnlimitedVoid = 12
    }

    public readonly struct AttackContext
    {
        private static long nextAttackId;

        public long AttackId { get; }
        internal long ExposureId { get; }
        public Transform Attacker { get; }
        public AttackKind Kind { get; }
        public int RequestedDamage { get; }
        public Vector3 Direction { get; }
        internal bool IsDomainSureHit { get; }

        private AttackContext(long attackId, Transform attacker, AttackKind kind,
            int requestedDamage, Vector3 direction, bool isDomainSureHit = false, long exposureId = 0)
        {
            AttackId = attackId;
            ExposureId = exposureId == 0 ? attackId : exposureId;
            Attacker = attacker;
            Kind = kind;
            RequestedDamage = requestedDamage;
            Direction = direction;
            IsDomainSureHit = isDomainSureHit;
        }

        // Local runtime identity only; this is not a network/server attack ID.
        public static AttackContext Create(Transform attacker, AttackKind kind,
            int requestedDamage, Vector3 direction)
        {
            return new AttackContext(Interlocked.Increment(ref nextAttackId), attacker,
                kind, requestedDamage, direction);
        }

        internal static AttackContext CreateDomainSlash(Transform caster, bool targetHasCursedEnergy, int damage, Vector3 direction)
        {
            return new AttackContext(Interlocked.Increment(ref nextAttackId), caster,
                targetHasCursedEnergy ? AttackKind.Cleave : AttackKind.Dismantle, damage, direction, isDomainSureHit: true);
        }

        internal AttackContext DamageTick(int damage) =>
            new AttackContext(Interlocked.Increment(ref nextAttackId), Attacker, Kind, damage, Direction,
                IsDomainSureHit, ExposureId);

        internal AttackContext WithDirection(Vector3 direction)
        {
            return new AttackContext(AttackId, Attacker, Kind, RequestedDamage, direction, IsDomainSureHit, ExposureId);
        }

        internal AttackContext WithImpact(AttackKind kind, int requestedDamage)
        {
            // A timed enhancement is the same hit, never a second damage event.
            return new AttackContext(AttackId, Attacker, kind, requestedDamage, Direction, IsDomainSureHit, ExposureId);
        }
    }
}
