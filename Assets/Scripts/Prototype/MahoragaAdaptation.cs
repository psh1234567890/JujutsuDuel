using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    internal sealed class MahoragaAdaptation
    {
        internal enum Phenomenon { Blue, Red, Purple, Slash, Infinity, UnlimitedVoid }
        internal const int OrbMastery = 3;
        internal const int InfinityBypass = 4;
        internal const int WorldSlash = 5;
        internal const int VoidMastery = 4;
        internal const float StageSeconds = 30f;
        private const float RepeatSeconds = 10f;
        // Stable, explicit order for local and NGO status displays.
        internal static readonly Phenomenon[] DisplayOrder =
        {
            Phenomenon.Blue, Phenomenon.Red, Phenomenon.Purple,
            Phenomenon.Slash, Phenomenon.Infinity, Phenomenon.UnlimitedVoid
        };
        // Six independent 9-bit entries, followed by paused/summoned/wheel flags.
        // Each entry contains: observed(1), stage(3), remaining seconds(5).
        private const int BitsPerEntry = 9;
        private const ulong EntryMask = 0x1ffUL;
        private const ulong PausedFlag = 1UL << 54;
        private const ulong SummonedFlag = 1UL << 55;
        private const ulong WheelFlag = 1UL << 56;

        internal const int MaximumEntries = 6;

        internal static string DisplayName(Phenomenon phenomenon) => phenomenon switch
        {
            Phenomenon.Blue => "아오",
            Phenomenon.Red => "아카",
            Phenomenon.Purple => "무라사키",
            Phenomenon.Slash => "참격",
            Phenomenon.Infinity => "무하한",
            Phenomenon.UnlimitedVoid => "무량공처",
            _ => "-"
        };

        internal static string EnglishName(Phenomenon phenomenon) => phenomenon switch
        {
            Phenomenon.Blue => "BLUE",
            Phenomenon.Red => "RED",
            Phenomenon.Purple => "PURPLE",
            Phenomenon.Slash => "SLASH",
            Phenomenon.Infinity => "INFINITY",
            Phenomenon.UnlimitedVoid => "UNLIMITED VOID",
            _ => "-"
        };

        private sealed class Analysis
        {
            internal int Stage;
            internal float CompleteAt;
        }

        private readonly Dictionary<Phenomenon, Analysis> analysis = new Dictionary<Phenomenon, Analysis>();
        private readonly HashSet<long> blueExposures = new HashSet<long>();
        private float elapsed;
        private Phenomenon latest;

        internal int WheelTurns { get; private set; }
        internal float WheelAngle { get; private set; }

        internal int StageOf(Phenomenon phenomenon) =>
            analysis.TryGetValue(phenomenon, out var entry) ? entry.Stage : 0;

        internal bool HasObserved(Phenomenon phenomenon) => analysis.ContainsKey(phenomenon);
        internal int ObservedCount => analysis.Count;

        internal bool TryProgress(Phenomenon phenomenon, out int stage, out int limit, out float remaining)
        {
            stage = 0;
            limit = StageLimit(phenomenon);
            remaining = 0f;
            if (!analysis.TryGetValue(phenomenon, out var entry)) return false;
            stage = entry.Stage;
            remaining = stage >= limit ? 0f : Mathf.Max(0f, entry.CompleteAt - elapsed);
            return true;
        }

        internal ulong PackSnapshot(bool paused, bool summoned)
        {
            ulong bits = WheelFlag;
            if (paused) bits |= PausedFlag;
            if (summoned) bits |= SummonedFlag;
            for (int i = 0; i < DisplayOrder.Length; i++)
            {
                if (!TryProgress(DisplayOrder[i], out int stage, out int limit, out float seconds))
                    continue;
                ulong observed = 1UL;
                ulong packedStage = (ulong)Mathf.Clamp(stage, 0, limit) << 1;
                ulong packedSeconds = (ulong)Mathf.Clamp(Mathf.CeilToInt(seconds), 0, 31) << 4;
                bits |= (observed | packedStage | packedSeconds) << (i * BitsPerEntry);
            }
            return bits;
        }

        internal static bool SnapshotHasWheel(ulong bits) => (bits & WheelFlag) != 0;
        internal static bool SnapshotPaused(ulong bits) => (bits & PausedFlag) != 0;
        internal static bool SnapshotSummoned(ulong bits) => (bits & SummonedFlag) != 0;

        internal static bool UnpackProgress(ulong bits, Phenomenon phenomenon,
            out int stage, out int limit, out int remaining)
        {
            stage = 0;
            limit = StageLimit(phenomenon);
            remaining = 0;
            int index = (int)phenomenon;
            if (index < 0 || index >= MaximumEntries) return false;
            ulong part = (bits >> (index * BitsPerEntry)) & EntryMask;
            if ((part & 1UL) == 0) return false;
            stage = Mathf.Clamp((int)((part >> 1) & 7UL), 0, limit);
            remaining = stage == limit ? 0 : (int)((part >> 4) & 31UL);
            return true;
        }

        internal static int StageLimit(Phenomenon phenomenon) => phenomenon switch
        {
            Phenomenon.Blue or Phenomenon.Red => OrbMastery,
            Phenomenon.Infinity => WorldSlash,
            Phenomenon.UnlimitedVoid => VoidMastery,
            _ => 2
        };

        internal static int OrbEffectPercent(int stage) => stage switch
        {
            0 => 100,
            1 => 70,
            2 => 30,
            _ => 0
        };

        internal int ObserveBlue(long attackId, bool paused = false) =>
            !paused && blueExposures.Add(attackId) ? Observe(Phenomenon.Blue) : StageOf(Phenomenon.Blue);

        internal int Observe(Phenomenon phenomenon, bool paused = false)
        {
            if (paused) return StageOf(phenomenon);
            latest = phenomenon;
            if (!analysis.TryGetValue(phenomenon, out var entry))
            {
                entry = new Analysis { CompleteAt = elapsed + StageSeconds };
                analysis.Add(phenomenon, entry);
            }
            else if (entry.Stage < StageLimit(phenomenon))
                entry.CompleteAt = Mathf.Max(elapsed, entry.CompleteAt - RepeatSeconds);
            return entry.Stage;
        }

        internal bool Tick(float deltaTime)
        {
            elapsed += deltaTime;
            bool turned = false;
            foreach (var pair in analysis)
            {
                Analysis entry = pair.Value;
                if (entry.Stage >= StageLimit(pair.Key) || elapsed < entry.CompleteAt) continue;
                entry.Stage++;
                entry.CompleteAt = elapsed + StageSeconds;
                latest = pair.Key;
                WheelTurns++;
                turned = true;
            }
            WheelAngle = Mathf.MoveTowards(WheelAngle, WheelTurns * 45f, deltaTime * 150f);
            return turned;
        }

        internal bool TryLatestProgress(out int stage, out int limit, out float remaining)
        {
            stage = limit = 0;
            remaining = 0f;
            return TryProgress(latest, out stage, out limit, out remaining);
        }

        internal string Status(bool paused)
        {
            if (paused) return "적응 일시 정지";
            if (analysis.Count == 0) return "적응 대기";
            string name = latest switch
            {
                Phenomenon.Blue => "아오",
                Phenomenon.Red => "아카",
                Phenomenon.Purple => "무라사키",
                Phenomenon.Slash => "참격",
                Phenomenon.Infinity => "무하한",
                _ => "무량공처"
            };
            int stage = StageOf(latest);
            return $"{name} 적응 {stage}/{StageLimit(latest)}단계";
        }
    }
}
