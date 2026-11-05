using TMPro;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(LocalDuelNavigation))]
    [DefaultExecutionOrder(-150)]
    public sealed class DuelDomain : MonoBehaviour
    {
        public const float DefaultVoidRadius = 10f;
        public const float DefaultShrineRadius = 32f;

        [SerializeField] private TMP_Text status;
        [SerializeField] private Material lineMaterial;
        [SerializeField] private GameObject shrinePrefab;
        [SerializeField] private Health[] scenery = System.Array.Empty<Health>();
        [SerializeField, Min(1)] private int energyCost = 300;
        [SerializeField, Min(2f)] private float voidRadius = DefaultVoidRadius;
        [SerializeField, Min(2f)] private float shrineRadius = DefaultShrineRadius;
        [SerializeField, Min(0.5f)] private float voidDuration = 5f;
        [SerializeField, Min(0.5f)] private float shrineDuration = 6f;
        [SerializeField, Min(1)] private int slashDamage = 6;

        private const float SlashInterval = 0.5f;
        private LocalDuelNavigation navigation;
        private CursedEnergy energy;
        private MahoragaSummon opposingSummon;
        private Health lockedOpponent, lockedSummon;
        private DomainField field;
        private bool used;
        private float endsAt, nextSlashAt;
        private int displayedSeconds = -1;

        public bool IsActive => field != null;
        public bool HasClosedBarrier { get; private set; }
        public float Radius => HasClosedBarrier ? voidRadius : shrineRadius;
        public string DomainName => HasClosedBarrier ? "무량공처" : "복마어주자";

        private void Awake()
        {
            navigation = GetComponent<LocalDuelNavigation>();
            energy = navigation.player.GetComponent<CursedEnergy>();
            opposingSummon = navigation.opponent.GetComponent<MahoragaSummon>();
            HasClosedBarrier = navigation.player.GetComponent<PlayerInputReader>().Character == CombatCharacter.Gojo;
            SetStatus($"G  {DomainName}  ·  주력 {energyCost}");
        }

        internal bool TryExpand()
        {
            if (used || !isActiveAndEnabled || !RoundIsLive() || energy == null
                || (!HasClosedBarrier && shrinePrefab == null)
                || PracticeSessionControls.BlocksInput(navigation.player) || !energy.TrySpend(energyCost))
                return false;

            used = true;
            Vector3 center = navigation.player.transform.position;
            center.y = Mathf.Max(0f, center.y);
            field = DomainField.Create(gameObject.scene, center, Radius, HasClosedBarrier, lineMaterial, shrinePrefab);
            endsAt = Time.time + (HasClosedBarrier ? voidDuration : shrineDuration);
            nextSlashAt = Time.time;
            TickEffect(Time.time);
            RefreshActiveStatus();
            return true;
        }

        private void Update()
        {
            if (!IsActive) return;
            if (!RoundIsLive() || Time.time >= endsAt)
            {
                End();
                return;
            }

            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            TickEffect(Time.time);
            if (IsActive) RefreshActiveStatus();
        }

        private bool RoundIsLive()
        {
            return !navigation.IsLoading && navigation.duel.Outcome == DuelOutcome.Fighting
                && !navigation.duel.IsRestarting && IsAlive(navigation.player) && IsAlive(navigation.opponent);
        }

        private void TickEffect(float now)
        {
            Health summon = opposingSummon != null && opposingSummon.Active != null
                ? opposingSummon.Active.Health : null;
            if (HasClosedBarrier)
            {
                SetActionLock(ref lockedOpponent, SureHitTarget(navigation.opponent));
                SetActionLock(ref lockedSummon, SureHitTarget(summon));
                return;
            }

            if (now < nextSlashAt) return;
            nextSlashAt += SlashInterval;
            foreach (Health prop in scenery)
            {
                if (!IsAlive(prop)) continue;
                Slash(prop);
                if (prop.IsDefeated) prop.gameObject.SetActive(false);
            }
            Slash(navigation.opponent);
            if (RoundIsLive()) Slash(summon);
        }

        private void Slash(Health target)
        {
            if (!IsInRange(target)) return;
            Transform caster = navigation.player.transform;
            bool hasCursedEnergy = target.TryGetComponent<CursedEnergy>(out _) || target.TryGetComponent<MahoragaCombat>(out _);
            var attack = AttackContext.CreateDomainSlash(caster, hasCursedEnergy, slashDamage,
                (target.transform.position - field.transform.position).normalized);
            if (target.ApplyDamage(attack).Applied) field.FlashSlash(target.transform.position);
        }

        private bool IsInRange(Health actor)
        {
            if (!IsAlive(actor)) return false;
            Vector3 point = actor.TryGetComponent(out CharacterController body) && body.enabled
                ? body.bounds.center : actor.transform.position;
            return (point - field.transform.position).sqrMagnitude < Radius * Radius;
        }

        internal bool Threatens(Health actor) => IsActive && actor != navigation.player && IsInRange(actor);

        private Health SureHitTarget(Health actor) => IsInRange(actor)
            && (!actor.TryGetComponent(out SimpleDomain simple) || !simple.IsActive) ? actor : null;

        private static bool IsAlive(Health actor) => actor != null && actor.isActiveAndEnabled
            && !actor.IsDefeated && !actor.IsDamageStopped;

        private static void SetActionLock(ref Health locked, Health next)
        {
            if (locked == next) return;
            if (locked != null) locked.ActionsLocked = false;
            locked = next;
            if (locked == null) return;
            locked.ActionsLocked = true;
            if (locked.TryGetComponent(out PunchAttack punch) && punch.IsAttacking) punch.CancelAttack();
        }

        private void RefreshActiveStatus()
        {
            int seconds = Mathf.CeilToInt(endsAt - Time.time);
            if (displayedSeconds == seconds) return;
            displayedSeconds = seconds;
            SetStatus(HasClosedBarrier
                ? $"{DomainName}  ·  결계  ·  {seconds}초"
                : $"{DomainName}  ·  범위 참격  ·  {seconds}초");
        }

        private void SetStatus(string value)
        {
            if (status != null) status.text = value;
        }

        private void End()
        {
            SetActionLock(ref lockedOpponent, null);
            SetActionLock(ref lockedSummon, null);
            if (field != null)
            {
                field.gameObject.SetActive(false);
                Destroy(field.gameObject);
                field = null;
            }
            if (used) SetStatus($"{DomainName}  ·  사용 완료");
        }

        private void OnDisable() => End();
    }
}
