using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [DisallowMultipleComponent]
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
        private Health caster;
        private Func<bool> networkRound;
        private Func<IEnumerable<Health>> networkTargets;
        private readonly HashSet<Health> lockedTargets = new HashSet<Health>();
        private readonly HashSet<Health> nextLocks = new HashSet<Health>();
        private DomainField field;
        private bool used;
        private float endsAt, nextSlashAt;
        private int displayedSeconds = -1;

        public bool IsActive => field != null;
        public bool HasClosedBarrier { get; private set; }
        public float Radius => HasClosedBarrier ? voidRadius : shrineRadius;
        public string DomainName => HasClosedBarrier ? "무량공처" : "복마어주자";
        internal Vector3 Center => field != null ? field.transform.position : Vector3.zero;
        internal Material LineMaterial => lineMaterial;
        internal event Action<Vector3> SlashLanded;

        private void Awake()
        {
            navigation = GetComponent<LocalDuelNavigation>();
            if (navigation == null) return;
            caster = navigation.player;
            energy = caster.GetComponent<CursedEnergy>();
            opposingSummon = navigation.opponent.GetComponent<MahoragaSummon>();
            HasClosedBarrier = navigation.player.GetComponent<PlayerInputReader>().Character == CombatCharacter.Gojo;
            SetStatus($"G  {DomainName}  ·  주력 {energyCost}");
        }

        internal void ConfigureForNetwork(Health owner, bool closed, Func<bool> roundLive,
            Func<IEnumerable<Health>> targets)
        {
            caster = owner;
            energy = owner.GetComponent<CursedEnergy>();
            HasClosedBarrier = closed;
            networkRound = roundLive;
            networkTargets = targets;
        }

        internal DomainField CreatePresentation(Vector3 center) => DomainField.Create(
            gameObject.scene, center, Radius, HasClosedBarrier, lineMaterial, shrinePrefab, false);

        internal bool TryExpand()
        {
            if (used || !isActiveAndEnabled || !RoundIsLive() || energy == null
                || lineMaterial == null || (!HasClosedBarrier && shrinePrefab == null)
                || PracticeSessionControls.BlocksInput(caster) || !energy.TrySpend(energyCost))
                return false;

            used = true;
            Vector3 center = caster.transform.position;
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
            if (!IsAlive(caster)) return false;
            if (networkRound != null) return networkRound();
            return navigation != null && !navigation.IsLoading && navigation.duel.Outcome == DuelOutcome.Fighting
                && !navigation.duel.IsRestarting && IsAlive(navigation.opponent);
        }

        private IEnumerable<Health> Targets()
        {
            if (networkTargets != null) return networkTargets();
            return LocalTargets();
        }

        private IEnumerable<Health> LocalTargets()
        {
            yield return navigation.opponent;
            if (opposingSummon != null && opposingSummon.Active != null)
                yield return opposingSummon.Active.Health;
        }

        private void TickEffect(float now)
        {
            if (HasClosedBarrier)
            {
                RefreshActionLocks();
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
            foreach (Health target in Targets())
            {
                if (!RoundIsLive()) break;
                Slash(target);
            }
        }

        private void Slash(Health target)
        {
            if (!IsInRange(target)) return;
            bool hasCursedEnergy = target.TryGetComponent<CursedEnergy>(out _) || target.TryGetComponent<MahoragaCombat>(out _);
            var attack = AttackContext.CreateDomainSlash(caster.transform, hasCursedEnergy, slashDamage,
                (target.transform.position - field.transform.position).normalized);
            if (!target.ApplyDamage(attack).Applied) return;
            field.FlashSlash(target.transform.position);
            SlashLanded?.Invoke(target.transform.position);
        }

        private bool IsInRange(Health actor)
        {
            if (!IsAlive(actor)) return false;
            Vector3 point = actor.TryGetComponent(out CharacterController body) && body.enabled
                ? body.bounds.center : actor.transform.position;
            return (point - field.transform.position).sqrMagnitude < Radius * Radius;
        }

        internal bool Threatens(Health actor) => IsActive && actor != caster && IsInRange(actor);

        private static bool IsAlive(Health actor) => actor != null && actor.isActiveAndEnabled
            && !actor.IsDefeated && !actor.IsDamageStopped;

        private void RefreshActionLocks()
        {
            nextLocks.Clear();
            foreach (Health target in Targets())
            {
                if (!IsInRange(target) || (target.TryGetComponent(out SimpleDomain simple) && simple.IsActive))
                    continue;
                if (!nextLocks.Add(target) || lockedTargets.Contains(target)) continue;
                target.SetDomainLock(this, true);
                if (target.TryGetComponent(out PunchAttack punch) && punch.IsAttacking) punch.CancelAttack();
            }
            foreach (Health target in lockedTargets)
                if (target != null && !nextLocks.Contains(target)) target.SetDomainLock(this, false);
            lockedTargets.Clear();
            lockedTargets.UnionWith(nextLocks);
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
            foreach (Health target in lockedTargets)
                if (target != null) target.SetDomainLock(this, false);
            lockedTargets.Clear();
            nextLocks.Clear();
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
