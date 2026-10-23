namespace JujutsuDuel.Prototype
{
    public readonly struct DamageResult
    {
        public AttackContext Attack { get; }
        public Health Target { get; }
        public int BeforeHealth { get; }
        public int AfterHealth { get; }
        public int ActualDamage => BeforeHealth - AfterHealth;
        public bool Applied => ActualDamage > 0;

        internal DamageResult(AttackContext attack, Health target, int beforeHealth, int afterHealth)
        {
            Attack = attack;
            Target = target;
            BeforeHealth = beforeHealth;
            AfterHealth = afterHealth;
        }
    }
}
