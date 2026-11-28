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
        public const float DefaultVoidRadius = 30f;
        public const float DefaultShrineRadius = 200f;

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

        private const float SlashInterval = 0.125f;
        private const float TerrainSlashInterval = 1f;
        private const float GojoOpeningSeconds = 0.77f;
        internal const float GojoBarrierSeconds = 1.2f;
        private const float ShrineMotionSeconds = 1.6f;
        private const float ShrineExpansionSeconds = 0.4f;
        private const float ShrineAudioLead = .05f;
        internal const double ShrineMusicDelay = 1d;
        private const float CounterCastGrace = 0.3f;
        private const float BarrierMaximum = 240f;
        private const float BarrierDamagePerSecond = 20f;
        private const int ShrineCollapseDamage = 200;
        private static readonly HashSet<DuelDomain> activeDomains = new HashSet<DuelDomain>();
        private static AudioClip gojoVoice, shrineVoice;
        private static AudioClip GojoVoice
        {
            get
            {
                if (gojoVoice == null) gojoVoice = Resources.Load<AudioClip>("DuelCombat/GojoDomainVoice");
                return gojoVoice;
            }
        }
        internal static float GojoChantSeconds => GojoVoice?.length ?? 3.2f;
        private static AudioClip ShrineVoice
        {
            get
            {
                if (shrineVoice == null) shrineVoice = Resources.Load<AudioClip>("DuelCombat/SukunaShrineVoice");
                return shrineVoice;
            }
        }
        private LocalDuelNavigation navigation;
        private Health localTarget;
        private CursedEnergy energy;
        private MahoragaSummon opposingSummon;
        private Health caster;
        private DuelTechniqueRecovery recovery;
        private GojoTwoHitMotion casterMotion;
        private Func<bool> networkRound;
        private Func<IEnumerable<Health>> networkTargets;
        private readonly HashSet<Health> lockedTargets = new HashSet<Health>();
        private readonly HashSet<Health> nextLocks = new HashSet<Health>();
        private DomainField field;
        private DomainField preview;
        private AudioSource castVoice;
        private AudioSource shrineMusic;
        private bool presentingCastVoice;
        private Vector3 castCenter;
        private bool shrineUnderCaster;
        private float completesAt, barrierHealth;
        private int clashDamage;
        private float endsAt, nextSlashAt, nextTerrainSlashAt;
        private CityBreach shrineTerrain;
        private int displayedSeconds = -1;
        private int displayedBoundary;
        private bool displayedClash;
        private int displayedBarrier, displayedDamage;
        private CombatStatusPanel statusPanel;
        internal float ActiveRemaining => IsActive ? Mathf.Max(0f, endsAt - Time.time) : 0f;
        internal float ActiveDuration => HasClosedBarrier ? voidDuration : shrineDuration;
        internal float CastRemaining => IsCasting ? Mathf.Max(0f, completesAt - Time.time) : 0f;
        internal const float BarrierCapacity = BarrierMaximum;
        internal const int ShrineDamageLimit = ShrineCollapseDamage;

        internal bool TryClashValues(out int barrier, out int damage)
        {
            barrier = damage = 0;
            if (!IsActive) return false;
            foreach (var other in activeDomains)
            {
                if (!IsOpposing(other) || HasClosedBarrier == other.HasClosedBarrier
                    || !AreasOverlap(castCenter, Radius, other.castCenter, other.Radius)) continue;
                barrier = HasClosedBarrier ? ClashProgress : other.ClashProgress;
                damage = HasClosedBarrier ? other.ClashProgress : ClashProgress;
                return true;
            }
            return false;
        }
        internal int ClashProgress => HasClosedBarrier ? Mathf.Max(0, Mathf.CeilToInt(barrierHealth)) : clashDamage;
        internal static string ClashLabel(int barrier, int damage, bool korean = true) =>
            korean ? $"고죠 결계 {barrier}/{BarrierMaximum:0}  ·  스쿠나 피해 {damage}/{ShrineCollapseDamage}"
                : $"Gojo barrier {barrier}/{BarrierMaximum:0}  ·  Sukuna damage {damage}/{ShrineCollapseDamage}";

        public bool IsActive => field != null;
        internal bool IsCasting => completesAt > 0f;
        internal float CastSeconds => HasClosedBarrier ? GojoChantSeconds + GojoBarrierSeconds
            : Mathf.Max(ShrineMotionSeconds, (ShrineVoice?.length ?? 0f) + ShrineAudioLead + ShrineExpansionSeconds);
        private float ExpansionSeconds => HasClosedBarrier ? GojoBarrierSeconds : ShrineExpansionSeconds;
        internal float CastProgress => IsCasting ? Mathf.Clamp01(1f - (completesAt - Time.time) / CastSeconds) : 0f;
        internal float BarrierGrowth(float castProgress) =>
            Mathf.Clamp01(1f - (1f - castProgress) * CastSeconds / ExpansionSeconds);
        internal float CastMotionProgress(float castProgress)
        {
            float elapsed = castProgress * CastSeconds;
            if (!HasClosedBarrier) return Mathf.Clamp01(elapsed / ShrineMotionSeconds);
            // Hold the authored hand sign through the chant and lower it as the barrier opens.
            return elapsed < GojoChantSeconds
                ? 0.5f * Mathf.Clamp01(elapsed / GojoOpeningSeconds)
                : Mathf.Lerp(0.5f, 1f, BarrierGrowth(castProgress));
        }
        internal int BurnoutSeconds => recovery != null ? Mathf.CeilToInt(recovery.BurnoutRemaining) : 0;
        public bool HasClosedBarrier { get; private set; }
        public float Radius => HasClosedBarrier ? voidRadius : shrineRadius;
        public string DomainName => HasClosedBarrier ? "무량공처" : "복마어주자";
        internal Vector3 Center => IsActive || IsCasting ? castCenter : Vector3.zero;
        internal Health Caster => caster;
        internal float ShrineYaw { get; private set; }
        internal Vector3 ShrinePosition => field != null ? field.ShrinePosition : Vector3.zero;
        internal Material LineMaterial => lineMaterial;
        internal event Action<Vector3> SlashLanded;

        private void Awake()
        {
            navigation = GetComponent<LocalDuelNavigation>();
            if (navigation == null) return;
            caster = navigation.player;
            energy = caster.GetComponent<CursedEnergy>();
            localTarget = navigation.opponent;
            opposingSummon = localTarget.GetComponent<MahoragaSummon>();
            HasClosedBarrier = navigation.player.GetComponent<PlayerInputReader>().Character == CombatCharacter.Gojo;
            ConfigureRules(true);
            if (navigation.opponent != null) DuelTechniqueRecovery.Configure(navigation.opponent, !HasClosedBarrier);
            RefreshIdleStatus();
        }

        private void Start()
        {
            if (status != null && navigation != null && navigation.player == caster)
                statusPanel = new CombatStatusPanel(status, "Domain Detail HUD",
                    new Vector2(.5f, 1f), new Vector2(0f, -114f), 320f);
            if (navigation == null || navigation.player != caster
                || !localTarget.TryGetComponent(out PracticeOpponent opponent)) return;

            var counter = localTarget.gameObject.AddComponent<DuelDomain>();
            counter.navigation = navigation;
            counter.caster = localTarget;
            counter.energy = localTarget.GetComponent<CursedEnergy>();
            counter.localTarget = caster;
            counter.opposingSummon = caster.GetComponent<MahoragaSummon>();
            counter.HasClosedBarrier = !HasClosedBarrier;
            counter.lineMaterial = lineMaterial;
            counter.shrinePrefab = shrinePrefab;
            counter.voidRadius = voidRadius;
            counter.shrineRadius = shrineRadius;
            counter.ConfigureRules(true);
            caster.GetComponent<SimpleDomain>()?.SetHostileDomain(counter);
            opponent.ConfigureDuel(counter, this);
        }

        internal void StopDuelCast() => End(false);

        internal void ConfigureForNetwork(Health owner, bool closed, Func<bool> roundLive,
            Func<IEnumerable<Health>> targets, bool simulate)
        {
            caster = owner;
            energy = owner.GetComponent<CursedEnergy>();
            HasClosedBarrier = closed;
            networkRound = roundLive;
            networkTargets = targets;
            ConfigureRules(simulate);
        }

        internal DomainField CreatePresentation(Vector3 center, Vector3 shrinePosition, float shrineYaw) => DomainField.Create(
            gameObject.scene, center, Radius, HasClosedBarrier, lineMaterial, shrinePrefab, physical: false,
            shrineYaw: shrineYaw, shrinePosition: shrinePosition);

        internal DomainField CreatePreview(Vector3 center) => DomainField.Create(
            gameObject.scene, center, Radius, HasClosedBarrier, lineMaterial, null, false, true);

        private void ConfigureRules(bool simulate)
        {
            energyCost = HasClosedBarrier ? 50 : 200;
            voidDuration = shrineDuration = 30f;
            slashDamage = 8;
            if (!simulate) return;
            recovery = DuelTechniqueRecovery.Configure(caster, HasClosedBarrier);
            casterMotion = caster.GetComponentInChildren<GojoTwoHitMotion>();
            caster.Damaged += CountClashDamage;
        }

        internal bool TryExpand()
        {
            if (IsCasting || IsActive || !isActiveAndEnabled || !RoundIsLive() || energy == null
                || lineMaterial == null || (!HasClosedBarrier && shrinePrefab == null)
                || PracticeSessionControls.BlocksInput(caster) || energy.CurrentEnergy < energyCost
                || (recovery != null && (recovery.IsBurnedOut || recovery.DomainLocked))
                || (caster.TryGetComponent(out CombatMotion motion) && motion.IsKnockedBack)
                || (caster.TryGetComponent(out PunchAttack punch) && punch.IsAttacking))
                return false;

            castCenter = caster.transform.position;
            castCenter.y = Mathf.Max(0f, castCenter.y);
            if (!HasClosedBarrier)
            {
                ShrineYaw = caster.transform.eulerAngles.y;
                shrineUnderCaster = PlayerMotor.IsAboveSurface(castCenter);
            }
            caster.CastingDomain = true;
            caster.GetComponent<PlayerMotor>()?.CancelDash();
            recovery?.InterruptHealing();
            completesAt = Time.time + CastSeconds;
            casterMotion?.SetDomainCastProgress(0f);
            PlayCastVoice(0f);
            SetStatus($"{DomainName}  ·  전개 중");
            return true;
        }

        private void CompleteCast()
        {
            bool paid = energy.TrySpend(energyCost);
            CancelCast(paid && !HasClosedBarrier);
            if (!paid) return;
            field = DomainField.Create(gameObject.scene, castCenter, Radius, HasClosedBarrier, lineMaterial, shrinePrefab,
                shrineYaw: ShrineYaw, shrineUnderCaster: shrineUnderCaster, caster: caster, fighters: ShrineOccupants());
            if (!HasClosedBarrier && !field.HasShrine) ShrineYaw = DomainField.NoShrineYaw;
            if (field.ShrineLift > 0f) RaiseCasterOntoShrine(field.ShrineLift);
            activeDomains.Add(this);
            barrierHealth = BarrierMaximum;
            clashDamage = 0;
            endsAt = Time.time + (HasClosedBarrier ? voidDuration : shrineDuration);
            nextSlashAt = Time.time;
            shrineTerrain = HasClosedBarrier ? null : CityBreach.ForScene(gameObject.scene);
            nextTerrainSlashAt = nextSlashAt + TerrainSlashInterval;
            displayedSeconds = -1;
            RefreshActiveLocks();
            RefreshActiveStatus();
        }

        private void RaiseCasterOntoShrine(float lift)
        {
            // The new shrine can already overlap the capsule, so move directly to the roof.
            var controller = caster.GetComponent<CharacterController>();
            bool restoreController = controller != null && controller.enabled;
            if (restoreController) controller.enabled = false;
            caster.transform.position = castCenter + Vector3.up * lift;
            if (restoreController) controller.enabled = true;
            Physics.SyncTransforms();
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            float now = Time.time;
            if (IsCasting)
            {
                if (!RoundIsLive() || (caster.DomainEffectLocked && completesAt - now > CounterCastGrace)
                    || (caster.TryGetComponent(out CombatMotion motion) && motion.IsKnockedBack))
                    CancelCast();
                else if (now >= completesAt) CompleteCast();
                else
                {
                    float progress = CastProgress;
                    casterMotion?.SetDomainCastProgress(CastMotionProgress(progress));
                    float growth = BarrierGrowth(progress);
                    if (growth > 0f)
                    {
                        if (preview == null) preview = CreatePreview(castCenter);
                        preview.SetGrowth(growth);
                    }
                }
                return;
            }
            if (!IsActive)
            {
                if (shrineMusic != null && shrineMusic.isPlaying && !RoundIsLive()) StopCastAudio();
                if (status != null && caster != null) RefreshIdleStatus();
                return;
            }
            if (!RoundIsLive()) End(false);
            else if (now >= endsAt) End(true);
            else
            {
                if (HasClosedBarrier) TickBarrier();
                if (IsActive)
                {
                    TickEffect(now);
                    RefreshActiveStatus();
                }
            }
        }

        private void CancelCast(bool keepShrineAudio = false)
        {
            if (!IsCasting) return;
            completesAt = 0f;
            casterMotion?.SetDomainCastProgress(-1f);
            if (!keepShrineAudio) StopCastAudio();
            if (caster != null) caster.CastingDomain = false;
            if (preview != null)
            {
                preview.gameObject.SetActive(false);
                Destroy(preview.gameObject);
                preview = null;
            }
        }

        internal void PresentCastVoice(bool casting, float progress, bool completed)
        {
            if (casting == presentingCastVoice) return;
            presentingCastVoice = casting;
            if (casting) PlayCastVoice(progress);
            else if (HasClosedBarrier || !completed) StopCastAudio();
        }

        internal void StopCastAudio()
        {
            presentingCastVoice = false;
            castVoice?.Stop();
            shrineMusic?.Stop();
        }

        private void PlayCastVoice(float progress)
        {
            if (caster == null) return;
            if (castVoice == null)
            {
                castVoice = CreateCastAudio(HasClosedBarrier ? "Unlimited Void chant" : "Malevolent Shrine chant",
                    HasClosedBarrier ? GojoVoice : ShrineVoice);
                if (castVoice == null) return;
                castVoice.spatialBlend = 1f;
                castVoice.volume = .8f;
                castVoice.dopplerLevel = 0f;
                castVoice.rolloffMode = AudioRolloffMode.Linear;
                castVoice.minDistance = 6f;
                castVoice.maxDistance = 34f;
            }
            float offset = progress * CastSeconds;
            castVoice.transform.position = caster.transform.position + Vector3.up * 1.65f;
            if (!HasClosedBarrier)
            {
                ScheduleShrineAudio(offset);
                return;
            }
            if (offset >= castVoice.clip.length) return;
            castVoice.time = offset;
            castVoice.Play();
        }

        private void ScheduleShrineAudio(float elapsed)
        {
            // Schedule both cues on the same audio clock so the silence lasts exactly one second.
            double start = AudioSettings.dspTime + ShrineAudioLead;
            if (elapsed < castVoice.clip.length)
            {
                castVoice.Stop();
                castVoice.time = elapsed;
                castVoice.PlayScheduled(start);
            }
            if (shrineMusic == null)
            {
                shrineMusic = CreateCastAudio("Malevolent Shrine music", Resources.Load<AudioClip>("DuelCombat/SukunaShrineMusic"));
                if (shrineMusic == null) return;
                shrineMusic.volume = .45f;
            }
            shrineMusic.Stop();
            shrineMusic.PlayScheduled(start + Math.Max(0d, castVoice.clip.length + ShrineMusicDelay - elapsed));
        }

        private AudioSource CreateCastAudio(string objectName, AudioClip clip)
        {
            if (clip == null) return null;
            var audioObject = new GameObject(objectName);
            audioObject.transform.SetParent(transform, false);
            var source = audioObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            return source;
        }

        private static void RefreshActiveLocks()
        {
            foreach (var domain in activeDomains)
                if (domain != null && domain.HasClosedBarrier) domain.RefreshActionLocks();
        }

        private bool IsOpposing(DuelDomain other) => other != this && other.IsActive
            && other.gameObject.scene == gameObject.scene && other.caster != caster;

        internal bool Contains(Vector3 point) => (point - castCenter).sqrMagnitude < Radius * Radius;

        internal bool TryGetShrineExit(Vector3 from, Vector3 towards, out Vector3 waypoint)
        {
            waypoint = towards;
            return !HasClosedBarrier && IsActive && !Contains(towards) &&
                field.TryGetShrineExit(from, towards, out waypoint);
        }

        internal static bool Separates(UnityEngine.SceneManagement.Scene scene, Vector3 from, Vector3 target)
        {
            foreach (DuelDomain domain in activeDomains)
                if (domain.IsActive && domain.HasClosedBarrier && domain.gameObject.scene == scene
                    && domain.Contains(from) != domain.Contains(target)) return true;
            return false;
        }

        internal bool CrossesBarrier(Vector3 lower, Vector3 upper, float capsuleRadius)
        {
            if (!HasClosedBarrier || (!IsCasting && !IsActive)) return false;

            Vector3 height = upper - lower;
            float fraction = height.sqrMagnitude > .0001f
                ? Mathf.Clamp01(Vector3.Dot(castCenter - lower, height) / height.sqrMagnitude) : 0f;
            float nearest = Vector3.Distance(castCenter, lower + fraction * height) - capsuleRadius;
            float farthest = Mathf.Max(Vector3.Distance(castCenter, lower),
                Vector3.Distance(castCenter, upper)) + capsuleRadius;
            const float clearance = .15f;
            return nearest < Radius + clearance && farthest > Radius - clearance;
        }

        internal static bool AreasOverlap(Vector3 first, float firstRadius, Vector3 second, float secondRadius)
        {
            float span = firstRadius + secondRadius;
            return (first - second).sqrMagnitude < span * span;
        }

        private bool IsSuppressed(Vector3 point)
        {
            foreach (var other in activeDomains)
                if (IsOpposing(other) && other.Contains(point)) return true;
            return false;
        }

        private float ExteriorCoverage(DuelDomain shrine)
        {
            float separation = Vector3.Distance(castCenter, shrine.castCenter);
            if (separation < 0.0001f) return shrine.Radius >= Radius ? 1f : 0f;
            float edge = (separation * separation + Radius * Radius - shrine.Radius * shrine.Radius)
                / (2f * separation * Radius);
            return Mathf.Clamp01((1f - edge) * 0.5f);
        }

        private void TickBarrier()
        {
            float damage = 0f;
            foreach (var other in activeDomains)
                if (IsOpposing(other) && !other.HasClosedBarrier) damage += ExteriorCoverage(other);
            barrierHealth -= damage * BarrierDamagePerSecond * Time.deltaTime;
            if (barrierHealth <= 0f) End(true);
        }

        private void CountClashDamage(DamageResult result)
        {
            if (!IsActive || HasClosedBarrier || !result.Applied) return;
            foreach (var other in activeDomains)
            {
                if (!IsOpposing(other) || !other.HasClosedBarrier || result.Attack.Attacker != other.caster.transform
                    || !AreasOverlap(castCenter, Radius, other.castCenter, other.Radius)) continue;
                clashDamage += result.ActualDamage;
                break;
            }
            if (clashDamage >= ShrineCollapseDamage) End(true);
        }

        private bool RoundIsLive()
        {
            if (!IsAlive(caster)) return false;
            if (networkRound != null) return networkRound();
            return navigation != null && !navigation.IsLoading && navigation.duel.Outcome == DuelOutcome.Fighting
                && !navigation.duel.IsRestarting && IsAlive(localTarget);
        }

        private IEnumerable<Health> Targets()
        {
            if (networkTargets != null) return networkTargets();
            return LocalTargets();
        }

        private IEnumerable<Health> ShrineOccupants()
        {
            foreach (Health actor in Targets()) yield return actor;
            if (caster.TryGetComponent(out MahoragaSummon summoner) && summoner.Active != null)
                yield return summoner.Active.Health;
        }

        private IEnumerable<Health> LocalTargets()
        {
            yield return localTarget;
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

            while (nextSlashAt <= now && nextSlashAt < endsAt && IsActive && RoundIsLive())
            {
                if (shrineTerrain != null && nextSlashAt >= nextTerrainSlashAt)
                {
                    nextTerrainSlashAt += TerrainSlashInterval;
                    shrineTerrain.Erode(castCenter, Radius, IsSuppressed);
                }
                nextSlashAt += SlashInterval;
                foreach (Health prop in scenery)
                {
                    if (!IsAlive(prop)) continue;
                    Slash(prop);
                    if (prop.IsDefeated) prop.gameObject.SetActive(false);
                }
                foreach (Health target in Targets())
                {
                    if (!IsActive || !RoundIsLive()) break;
                    Slash(target);
                }
            }
        }

        private void Slash(Health target)
        {
            if (!IsInRange(target)) return;
            bool hasCursedEnergy = target.TryGetComponent<CursedEnergy>(out _) || target.TryGetComponent<MahoragaCombat>(out _);
            var attack = AttackContext.CreateDomainSlash(caster.transform, hasCursedEnergy, slashDamage,
                (target.transform.position - field.transform.position).normalized);
            if (!target.ApplyDamage(attack).Applied || !IsActive) return;
            field.FlashSlash(target.transform.position);
            SlashLanded?.Invoke(target.transform.position);
        }

        private bool IsInRange(Health actor)
        {
            if (!IsAlive(actor)) return false;
            Vector3 point = actor.TryGetComponent(out CharacterController body) && body.enabled
                ? body.bounds.center : actor.transform.position;
            return Contains(point) && !IsSuppressed(point);
        }

        internal static int BoundaryOffset(Vector3 center, float radius, Vector3 bodyCenter) =>
            Mathf.RoundToInt(radius - Vector3.Distance(center, bodyCenter));

        internal static string ShrineBoundaryLabel(int offset) =>
            offset >= 0 ? $"복마어주자 경계까지 {offset}m" : $"복마어주자 범위 밖 {-offset}m";

        internal bool Threatens(Health actor) => IsActive && actor != caster && IsInRange(actor);
        internal bool IsLocking(Health actor) => HasClosedBarrier && IsActive && RoundIsLive()
            && lockedTargets.Contains(actor) && IsInRange(actor);

        internal void BreakForAdaptedSummon(Health actor)
        {
            if (IsLocking(actor)) End(true);
        }

        private static bool IsAlive(Health actor) => actor != null && actor.isActiveAndEnabled
            && !actor.IsDefeated && !actor.IsDamageStopped;

        private void RefreshActionLocks()
        {
            nextLocks.Clear();
            foreach (Health target in Targets())
            {
                if (!IsInRange(target) || (target.TryGetComponent(out SimpleDomain simple) && simple.IsActive))
                    continue;
                target.TryGetComponent(out MahoragaCombat mahoraga);
                if (mahoraga != null && mahoraga.BypassesUnlimitedVoid) continue;
                if (!nextLocks.Add(target)) continue;
                bool newExposure = !lockedTargets.Contains(target);
                mahoraga?.ObserveUnlimitedVoid(newExposure);
                if (target.TryGetComponent(out MahoragaSummon summoner))
                    summoner.ObserveUnlimitedVoid(this, newExposure);
                if (!newExposure) continue;
                target.SetDomainLock(this, true);
                if (target.TryGetComponent(out PunchAttack punch) && punch.IsAttacking) punch.CancelAttack();
            }
            foreach (Health target in lockedTargets)
                if (target != null && !nextLocks.Contains(target)) target.SetDomainLock(this, false);
            lockedTargets.Clear();
            lockedTargets.UnionWith(nextLocks);
        }

        private void LateUpdate()
        {
            if (statusPanel == null) return;
            DuelDomain shown = this;
            if (!IsActive && !IsCasting && localTarget != null
                && localTarget.TryGetComponent(out DuelDomain enemy) && (enemy.IsActive || enemy.IsCasting))
                shown = enemy;
            string prefix = shown == this ? "" : "상대 ";
            Color accent = CombatVitalsStyle.CharacterColor(shown.HasClosedBarrier);
            if (shown.IsCasting)
            {
                statusPanel.Title(prefix + shown.DomainName + " / 전개 중", accent, 1);
                statusPanel.Row(0, $"전개 {shown.CastRemaining:0.0}s", shown.CastProgress, accent);
            }
            else if (shown.IsActive)
            {
                bool clash = shown.TryClashValues(out int barrier, out int damage);
                statusPanel.Title(prefix + shown.DomainName + (clash ? " / 영역 충돌" : " / 활성"), accent, clash ? 3 : 2);
                statusPanel.Row(0, $"유지 {shown.ActiveRemaining:0.0}s / {shown.ActiveDuration:0}s",
                    shown.ActiveRemaining / Mathf.Max(.01f, shown.ActiveDuration), accent);
                if (clash)
                {
                    statusPanel.Row(1, $"고죠 결계 {barrier}/{BarrierMaximum:0}", barrier / BarrierMaximum, CombatVitalsStyle.CharacterColor(true));
                    statusPanel.Row(2, $"스쿠나 누적 피해 {damage}/{ShrineCollapseDamage}",
                        (float)damage / ShrineCollapseDamage, CombatVitalsStyle.CharacterColor(false));
                }
                else
                {
                    string detail = shown.HasClosedBarrier ? $"영역 반경 {shown.Radius:0}m"
                        : ShrineBoundaryLabel(BoundaryOffset(shown.castCenter, shown.Radius, caster.transform.position + Vector3.up));
                    statusPanel.Row(1, detail, -1f, Color.white);
                }
            }
            else if (recovery != null && recovery.IsBurnedOut)
            {
                statusPanel.Title("술식 소진", CombatVitalsStyle.LowHealth, 2);
                statusPanel.Row(0, $"회복 대기 {BurnoutSeconds}s", recovery.BurnoutRemaining / DuelTechniqueRecovery.BurnoutSeconds, CombatVitalsStyle.LowHealth);
                statusPanel.Row(1, recovery.DomainLocked ? "영역전개 불가" : "B 술식 회복", -1f, Color.white);
            }
            else
            {
                bool locked = recovery != null && recovery.DomainLocked;
                bool enough = energy != null && energy.CurrentEnergy >= energyCost;
                statusPanel.Title(locked ? "영역전개 불가" : $"G  {DomainName} / 주력 {energyCost}",
                    locked || !enough ? CombatVitalsStyle.LowHealth : accent, enough || locked ? 0 : 1);
                if (!enough && !locked) statusPanel.Row(0, "주력 부족", -1f, Color.white);
            }
        }

        private void RefreshActiveStatus()
        {
            if (status == null) return;
            int seconds = Mathf.CeilToInt(endsAt - Time.time);
            int barrier = 0, damage = 0;
            bool clashing = false;
            foreach (var other in activeDomains)
            {
                if (!IsOpposing(other) || !AreasOverlap(castCenter, Radius, other.castCenter, other.Radius)) continue;
                if (HasClosedBarrier == other.HasClosedBarrier) continue;
                clashing = true;
                barrier = HasClosedBarrier ? ClashProgress : other.ClashProgress;
                damage = HasClosedBarrier ? other.ClashProgress : ClashProgress;
                break;
            }
            int boundary = HasClosedBarrier ? 0 : BoundaryOffset(castCenter, Radius, caster.transform.position + Vector3.up);
            if (displayedSeconds == seconds && displayedClash == clashing && displayedBoundary == boundary
                && displayedBarrier == barrier && displayedDamage == damage) return;
            displayedBarrier = barrier;
            displayedDamage = damage;
            displayedBoundary = boundary;
            displayedSeconds = seconds;
            displayedClash = clashing;
            string effect = HasClosedBarrier ? "결계" : "범위 참격";
            string marker = HasClosedBarrier ? DomainName : ShrineBoundaryLabel(boundary);
            SetStatus(clashing ? $"상쇄 {seconds}초 · {ClashLabel(barrier, damage)}" : $"{marker}  ·  {effect}  ·  {seconds}초");
        }

        private void SetStatus(string value)
        {
            if (status != null && statusPanel == null && status.text != value) status.text = value;
        }

        private void RefreshIdleStatus()
        {
            bool domainLocked = recovery != null && recovery.DomainLocked;
            SetStatus(BurnoutSeconds > 0
                ? $"술식 소진  ·  {BurnoutSeconds}초  ·  B 뇌 수복{(domainLocked ? "  ·  영역전개 불가" : "")}"
                : domainLocked ? "영역전개 불가"
                : $"G  {DomainName}  ·  주력 {energyCost}");
        }

        private void End(bool burnout)
        {
            CancelCast();
            shrineTerrain = null;
            if (!burnout) StopCastAudio();
            activeDomains.Remove(this);
            foreach (Health target in lockedTargets)
                if (target != null) target.SetDomainLock(this, false);
            lockedTargets.Clear();
            nextLocks.Clear();
            if (field != null)
            {
                field.gameObject.SetActive(false);
                Destroy(field.gameObject);
                field = null;
                if (burnout && IsAlive(caster)) recovery?.BeginBurnout();
                RefreshActiveLocks();
            }
        }

        private void OnDisable() => End(false);

        private void OnDestroy()
        {
            if (caster != null) caster.Damaged -= CountClashDamage;
        }
    }

    internal sealed class CombatStatusPanel
    {
        private readonly RectTransform root;
        private readonly TMP_Text heading;
        private readonly TMP_Text[] labels;
        private readonly RectTransform[] tracks, fills;
        private readonly UnityEngine.UI.Image[] fillImages;
        private readonly float width;

        internal CombatStatusPanel(TMP_Text source, string name, Vector2 anchor, Vector2 position,
            float width, RectTransform existing = null, int capacity = 3)
        {
            this.width = width;
            int rowCapacity = Mathf.Clamp(capacity, 1, 8);
            labels = new TMP_Text[rowCapacity];
            tracks = new RectTransform[rowCapacity];
            fills = new RectTransform[rowCapacity];
            fillImages = new UnityEngine.UI.Image[rowCapacity];
            Transform parent = source.transform.parent;
            int sibling = source.transform.GetSiblingIndex();
            root = existing != null ? existing : Rect(name, parent, anchor, position, new Vector2(width, 34f));
            if (existing == null) root.SetSiblingIndex(sibling);
            var panel = root.GetComponent<UnityEngine.UI.Image>() ?? root.gameObject.AddComponent<UnityEngine.UI.Image>();
            panel.color = CombatVitalsStyle.Panel;
            panel.raycastTarget = false;
            heading = source;
            heading.transform.SetParent(root, false);
            Place(heading.rectTransform, new Vector2(8f, -4f), new Vector2(width - 16f, 24f));
            Style(heading, 16f);
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = UnityEngine.Object.Instantiate(source, root);
                labels[i].name = name + " Row " + i;
                Place(labels[i].rectTransform, new Vector2(8f, -30f - 34f * i), new Vector2(width - 16f, 22f));
                Style(labels[i], 14f);
                tracks[i] = Rect(name + " Track " + i, root, Vector2.up,
                    new Vector2(8f, -53f - 34f * i), new Vector2(width - 16f, 6f));
                var trackImage = tracks[i].gameObject.AddComponent<UnityEngine.UI.Image>();
                trackImage.color = CombatVitalsStyle.Track;
                trackImage.raycastTarget = false;
                fills[i] = Rect(name + " Fill " + i, tracks[i], Vector2.zero, Vector2.zero, Vector2.zero);
                fills[i].anchorMin = Vector2.zero;
                fills[i].anchorMax = Vector2.one;
                fills[i].offsetMin = fills[i].offsetMax = Vector2.zero;
                fillImages[i] = fills[i].gameObject.AddComponent<UnityEngine.UI.Image>();
                fillImages[i].raycastTarget = false;
            }
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = anchor;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        private static void Place(RectTransform r, Vector2 pos, Vector2 size)
        {
            r.anchorMin = r.anchorMax = r.pivot = Vector2.up;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            r.localScale = Vector3.one;
        }

        private static void Style(TMP_Text label, float fontSize)
        {
            label.fontSize = fontSize;
            label.enableAutoSizing = false;
            label.alignment = TextAlignmentOptions.Left;
            label.margin = Vector4.zero;
            label.raycastTarget = false;
        }

        internal void Title(string title, Color color, int rows)
        {
            if (heading.text != title) heading.text = title;
            if (heading.color != color) heading.color = color;
            rows = Mathf.Clamp(rows, 0, labels.Length);
            root.sizeDelta = new Vector2(width, 34f + rows * 34f);
            for (int i = 0; i < labels.Length; i++)
                if (i >= rows)
                {
                    labels[i].gameObject.SetActive(false);
                    tracks[i].gameObject.SetActive(false);
                }
        }

        internal void Row(int i, string text, float ratio, Color color)
        {
            var label = labels[i];
            if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
            if (label.text != text) label.text = text;
            if (label.color != Color.white) label.color = Color.white;
            bool meter = ratio >= 0f;
            if (tracks[i].gameObject.activeSelf != meter) tracks[i].gameObject.SetActive(meter);
            if (!meter) return;
            fills[i].anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
            if (fillImages[i].color != color) fillImages[i].color = color;
        }
    }
}
